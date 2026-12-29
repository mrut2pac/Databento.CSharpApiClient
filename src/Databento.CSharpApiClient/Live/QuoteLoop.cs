using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

using Databento.CSharpApiClient.DataModel;
using Databento.CSharpApiClient.DataModel.Dbn;
using Databento.CSharpApiClient.Exceptions;

namespace Databento.CSharpApiClient.Live
{
    /// <summary>
    /// The background loop of a quote feed. It reads the main session and owns everything the feed knows: the session, the symbols, their contracts and the totals. The callers' requests, the
    /// gateway's records and the finished replays are taken one after another, so none of it needs a lock.
    /// </summary>
    internal sealed class QuoteLoop
    {
        private readonly string ownerName;
        private readonly DatabentoLiveOptions options;
        private readonly QuoteOptions quoteOptions;
        private readonly bool waitForTotals;
        private readonly TimeSpan? quoteHeartbeatInterval;
        private readonly IQuoteReceiver receiver;
        private readonly Func<string, int, CancellationToken, Task<Stream>> openConnection;
        private readonly string[] contractSchemas;

        private readonly Channel<QuoteRequest> requests = Channel.CreateUnbounded<QuoteRequest>(new UnboundedChannelOptions { SingleReader = true });
        private readonly CancellationTokenSource disposeCancellation = new CancellationTokenSource();
        private readonly TaskCompletionSource disposeSignal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        // read by any thread, set by the loop
        private volatile bool isConnected;
        private volatile bool isReconnecting;
        private volatile bool isDisposed;
        private volatile string dataset;

        // the loop's own from here on
        private readonly Dictionary<string, QuoteSymbol> symbols = new Dictionary<string, QuoteSymbol>(StringComparer.Ordinal);
        private readonly Dictionary<uint, QuoteContract> contracts = new Dictionary<uint, QuoteContract>();
        private QuoteFeedSession session;
        private Task requestWait;
        private PendingSubscription pendingSubscription;

        // a subscription the lost session did not answer, which goes to the next one first
        private QuoteRequest interruptedRequest;

        // a symbol whose caller stopped waiting just as it was subscribed
        private QuoteSymbol canceledSymbol;
        private ResetSchedule priceSchedule;
        private ResetSchedule volumeSchedule;
        private TotalsReplay replay;
        private long? replayDueAt;
        private int reconnectAttempts;
        private DateTimeOffset? lastHeardAt;

        /// <summary>
        /// Starts a loop, which waits for its first request.
        /// </summary>
        /// <param name="ownerName">Name of the feed's class, for the exceptions</param>
        /// <param name="options">Options of the sessions, which the loop does not change</param>
        /// <param name="quoteOptions">What the quotes are to have</param>
        /// <param name="waitForTotals">Whether a symbol's quotes are held back while its totals are pending</param>
        /// <param name="quoteHeartbeatInterval">How long a symbol goes without a quote before a heartbeat, or <see langword="null"/> for none</param>
        /// <param name="receiver">Takes the quotes</param>
        /// <param name="openConnection">Opens a session's connection, or <see langword="null"/> for the gateway's</param>
        public QuoteLoop(
            string ownerName,
            DatabentoLiveOptions options,
            QuoteOptions quoteOptions,
            bool waitForTotals,
            TimeSpan? quoteHeartbeatInterval,
            IQuoteReceiver receiver,
            Func<string, int, CancellationToken, Task<Stream>> openConnection)
        {
            this.ownerName = ownerName;
            this.options = options;
            this.quoteOptions = quoteOptions;
            this.waitForTotals = waitForTotals;
            this.quoteHeartbeatInterval = quoteHeartbeatInterval;
            this.receiver = receiver;
            this.openConnection = openConnection;

            // the quotes' is last, so that none of its records is read before the contract is known
            string quoteSchema = quoteOptions.Granularity switch
            {
                QuoteGranularity.EveryTrade => Schema.Tbbo,
                QuoteGranularity.EveryChange => Schema.Mbp1,
                _ => Schema.Bbo1Sec,
            };
            this.contractSchemas = quoteOptions.IncludeTotals && quoteOptions.Granularity == QuoteGranularity.OneSecond ? new[] { Schema.Ohlcv1Sec, quoteSchema } : new[] { quoteSchema };
            _ = Task.Run(this.TakeUntilDisposedAsync);
        }

        /// <summary>
        /// Gets or sets what is told of a connection lost or made, on the loop; it must not throw.
        /// </summary>
        public Action<LiveConnectionStatusChangedEventArgs> OnStatusChanged { get; set; }

        /// <summary>
        /// Gets or sets what is told of a symbol's fault, on the loop; it must not throw.
        /// </summary>
        public Action<QuoteSubscriptionFaultedEventArgs> OnFaulted { get; set; }

        /// <summary>
        /// Gets whether there is a session.
        /// </summary>
        public bool IsConnected => this.isConnected;

        /// <summary>
        /// Gets whether a lost session is being replaced.
        /// </summary>
        public bool IsReconnecting => this.isReconnecting;

        /// <summary>
        /// Gets whether the feed was disposed.
        /// </summary>
        public bool IsDisposed => this.isDisposed;

        /// <summary>
        /// Gets the dataset, or <see langword="null"/> before the first connection.
        /// </summary>
        public string Dataset => this.dataset;

        /// <summary>
        /// Gets or sets the clock of the sessions, which the tests replace.
        /// </summary>
        internal Func<DateTimeOffset> GetUtcNow { get; set; } = () => DateTimeOffset.UtcNow;

        /// <summary>
        /// Gets or sets how long the gateway's answers to a subscription are waited for, which the tests shorten. They normally come at once.
        /// </summary>
        internal TimeSpan AnswerTimeout { get; set; } = TimeSpan.FromSeconds(10);

        /// <summary>
        /// Gets or sets how long after the first contract that needs one a replay starts, so that symbols subscribed one after another share it.
        /// </summary>
        internal TimeSpan ReplayWait { get; set; } = TimeSpan.FromSeconds(1);

        /// <summary>
        /// Gets or sets the wait before an attempt to connect again, which the tests replace.
        /// </summary>
        internal Func<TimeSpan, CancellationToken, Task> DelayAsync { get; set; } = Task.Delay;

        /// <summary>
        /// Hands a request to the loop, and waits for its outcome.
        /// </summary>
        /// <exception cref="ObjectDisposedException">The feed was disposed.</exception>
        public Task ExecuteAsync(QuoteRequest request)
        {
            return this.requests.Writer.TryWrite(request) ? request.Completion.Task : Task.FromException(new ObjectDisposedException(this.ownerName));
        }

        /// <summary>
        /// Ends the loop, which closes the sessions and fails the requests that wait. It does not wait for the loop, and so may be called on it.
        /// </summary>
        public void Dispose()
        {
            this.isDisposed = true;
            this.isConnected = false;
            this.requests.Writer.TryComplete();
            this.disposeSignal.TrySetResult();
            this.disposeCancellation.Cancel();
        }

        // =====================================================================
        // The loop
        // =====================================================================

        private async Task TakeUntilDisposedAsync()
        {
            while(!this.isDisposed)
            {
                try
                {
                    await this.TakeNextAsync().ConfigureAwait(false);
                }
                catch(Exception ex) when(!this.isDisposed)
                {
                    // the session failed, or what came on it could not be taken, as when the caller's resets have none left; either way the session's totals are half done
                    await this.RecoverAsync(ex).ConfigureAwait(false);
                }
                catch(Exception)
                {
                    // the sessions were closed for good
                }
            }

            ObjectDisposedException disposedFailure = new ObjectDisposedException(this.ownerName);
            this.interruptedRequest?.Completion.TrySetException(disposedFailure);
            this.pendingSubscription?.Request?.Completion.TrySetException(disposedFailure);
            while(this.requests.Reader.TryRead(out QuoteRequest request))
            {
                request.Completion.TrySetException(disposedFailure);
            }

            this.CloseSession();
            this.receiver.End(disposedFailure);
        }

        /// <summary>
        /// Takes one thing: a request, a finished replay or a record. If there is none, it waits for the first.
        /// </summary>
        private async Task TakeNextAsync()
        {
            if(this.canceledSymbol != null)
            {
                QuoteSymbol unwantedSymbol = this.canceledSymbol;
                this.canceledSymbol = null;
                await this.RemoveSymbolAsync(unwantedSymbol).ConfigureAwait(false);
                return;
            }

            // one subscription at a time, or an error over a symbol could be about any of them
            if(this.pendingSubscription == null && this.TryTakeRequest(out QuoteRequest request))
            {
                await this.CarryOutAsync(request).ConfigureAwait(false);
                return;
            }

            if(this.session == null)
            {
                await this.WaitForAnyAsync(waitLimit: null, this.WaitForRequest()).ConfigureAwait(false);
                return;
            }

            this.TakeFinishedReplay();
            this.StartReplayIfDue();
            if(this.session.TryReadRecord(out IRecord record))
            {
                this.TakeRecord(record);
                return;
            }

            // only once everything that has arrived was read, or an answer could be among it
            if(this.pendingSubscription != null && this.pendingSubscription.Waited >= this.AnswerTimeout)
            {
                if(this.pendingSubscription.Request == null && this.pendingSubscription.SymbolErrors.Count == 0)
                {
                    // the gateway is slow or stuck, which says nothing about the contracts
                    throw new DatabentoLiveException(LiveFailureReason.ConnectionClosed, "The gateway did not answer the subscriptions sent on reconnecting.");
                }

                this.EndPendingSubscription();
                return;
            }

            await this.WaitForAnyAsync(
                this.NextWaitLimit(),
                this.session.WaitForRecord(),
                this.pendingSubscription == null ? this.WaitForRequest() : null,
                this.replay?.Completion).ConfigureAwait(false);
        }

        private bool TryTakeRequest(out QuoteRequest request)
        {
            request = this.interruptedRequest;
            this.interruptedRequest = null;
            return request != null || this.requests.Reader.TryRead(out request);
        }

        /// <summary>
        /// The wait for the next request, one task for as long as none comes.
        /// </summary>
        private Task WaitForRequest()
        {
            if(this.requestWait == null || this.requestWait.IsCompleted)
            {
                this.requestWait = this.requests.Reader.WaitToReadAsync().AsTask();
            }

            return this.requestWait;
        }

        /// <summary>
        /// How long to wait at most: until a replay is due, or a subscription is given up.
        /// </summary>
        private TimeSpan? NextWaitLimit()
        {
            TimeSpan? waitLimit = null;
            if(this.replay == null && this.replayDueAt.HasValue)
            {
                waitLimit = TimeSpan.FromMilliseconds(this.replayDueAt.Value - Environment.TickCount64);
            }

            if(this.pendingSubscription != null)
            {
                TimeSpan answerLimit = this.AnswerTimeout - this.pendingSubscription.Waited;
                waitLimit = answerLimit > waitLimit ? waitLimit : answerLimit;
            }

            // a wait may end a little early, and one of less than a millisecond would not wait at all
            return waitLimit < TimeSpan.FromMilliseconds(1) ? TimeSpan.FromMilliseconds(1) : waitLimit;
        }

        /// <summary>
        /// Waits until one of the tasks has ended, however it did, the limit is over or the loop is disposed.
        /// </summary>
        private async Task WaitForAnyAsync(TimeSpan? waitLimit, params Task[] tasks)
        {
            List<Task> awaitedTasks = new List<Task>(tasks.Length + 2) { this.disposeSignal.Task };
            awaitedTasks.AddRange(tasks.Where(task => task != null));
            if(waitLimit == null)
            {
                await Task.WhenAny(awaitedTasks).ConfigureAwait(false);
                return;
            }

            using(CancellationTokenSource limitCancellation = new CancellationTokenSource())
            {
                awaitedTasks.Add(Task.Delay(waitLimit.Value, limitCancellation.Token));
                await Task.WhenAny(awaitedTasks).ConfigureAwait(false);

                // frees the timer
                limitCancellation.Cancel();
            }
        }

        // =====================================================================
        // Requests
        // =====================================================================

        private async Task CarryOutAsync(QuoteRequest request)
        {
            if(request.Completion.Task.IsCompleted)
            {
                // the caller waits no longer
                return;
            }

            try
            {
                switch(request.RequestType)
                {
                    case QuoteRequestType.Connect:
                        await this.ConnectAsync(request).ConfigureAwait(false);
                        break;

                    case QuoteRequestType.Reconnect:
                        await this.ReconnectAsync(request).ConfigureAwait(false);
                        break;

                    case QuoteRequestType.Subscribe:
                        // completed once the gateway has answered
                        await this.SubscribeAsync(request).ConfigureAwait(false);
                        return;

                    default:
                        if(!this.symbols.TryGetValue(request.Symbol.SentSymbol, out QuoteSymbol existingSymbol))
                        {
                            throw new InvalidOperationException(request.Symbol.RequestedSymbol + " is not subscribed.");
                        }

                        await this.RemoveSymbolAsync(existingSymbol).ConfigureAwait(false);
                        break;
                }

                request.Completion.TrySetResult();
            }
            catch(Exception ex)
            {
                request.Completion.TrySetException(this.isDisposed ? new ObjectDisposedException(this.ownerName) : ex);
            }
        }

        private async Task ConnectAsync(QuoteRequest request)
        {
            if(this.dataset != null)
            {
                throw new InvalidOperationException("The feed has connected already; ReconnectAsync opens a new session.");
            }

            if(this.quoteOptions.IncludeTotals)
            {
                ITotalsResets totalsResets = this.quoteOptions.TotalsResets ?? TotalsResets.DefaultFor(request.Dataset);
                this.priceSchedule = new ResetSchedule(totalsResets.TimeZone, totalsResets.GetPriceResets);
                this.volumeSchedule = new ResetSchedule(totalsResets.TimeZone, totalsResets.GetVolumeResets);

                // throws if there is no last reset
                this.CreateTotals(this.GetUtcNow().UtcDateTime);
            }

            await this.OpenSessionAsync(request.Dataset, request.CancellationToken).ConfigureAwait(false);
            this.dataset = request.Dataset;
            this.TellConnected();
        }

        private async Task ReconnectAsync(QuoteRequest request)
        {
            if(this.dataset == null)
            {
                throw new InvalidOperationException("Connect the feed before reconnecting it.");
            }

            if(this.session != null)
            {
                throw new InvalidOperationException("The feed is connected.");
            }

            this.reconnectAttempts = 0;
            await this.OpenSessionAsync(this.dataset, request.CancellationToken).ConfigureAwait(false);
            this.TellConnected();
        }

        private async Task SubscribeAsync(QuoteRequest request)
        {
            QuoteSymbol symbol = request.Symbol;
            if(this.session == null)
            {
                throw new InvalidOperationException(this.dataset == null ? "Connect the feed first." : "The feed has lost its connection; ReconnectAsync opens a new session.");
            }

            if(this.symbols.ContainsKey(symbol.SentSymbol))
            {
                throw new InvalidOperationException(symbol.RequestedSymbol + " is subscribed already.");
            }

            string[] names = { symbol.SentSymbol };
            this.pendingSubscription = new PendingSubscription(names, this.contractSchemas.Length, request);
            try
            {
                // an earlier subscription may still hold at the gateway, for another symbol of the same contract
                await this.session.Client.ForgetSymbolAsync(symbol.STypeIn, symbol.SentSymbol, this.disposeCancellation.Token).ConfigureAwait(false);
                await this.SendSubscriptionAsync(this.session.Client, names, symbol.STypeIn, this.disposeCancellation.Token).ConfigureAwait(false);
            }
            catch
            {
                this.pendingSubscription = null;
                throw;
            }
        }

        /// <summary>
        /// Ends a symbol's quotes, and takes its contract off at the gateway if no other symbol has it.
        /// </summary>
        private async Task RemoveSymbolAsync(QuoteSymbol symbol)
        {
            QuoteContract contract = symbol.Contract;
            this.symbols.Remove(symbol.SentSymbol);
            this.receiver.Remove(symbol.SentSymbol);
            contract.Subscribers.Remove(symbol);
            if(contract.Subscribers.Count > 0)
            {
                return;
            }

            this.contracts.Remove(contract.InstrumentId);
            if(this.replay != null && !this.replay.Contracts.Any(this.IsCurrent))
            {
                this.replay.Cancel();
            }

            if(this.session == null)
            {
                return;
            }

            try
            {
                string[] instrumentIds = { contract.InstrumentId.ToString(CultureInfo.InvariantCulture) };
                foreach(string schema in this.contractSchemas)
                {
                    await this.session.Client.UnsubscribeAsync(schema, SymbolTypes.InstrumentId, instrumentIds, this.disposeCancellation.Token).ConfigureAwait(false);
                }
            }
            catch(Exception ex) when(ex is DatabentoLiveException || ex is InvalidOperationException)
            {
                // the connection was lost, which the next read finds, or the client no longer lists the contract, since its symbol was subscribed again and is another one now;
                // records that still come for it are left out
            }
        }

        // =====================================================================
        // Sessions
        // =====================================================================

        /// <summary>
        /// Makes a client for one session: the loop reconnects by itself, with a new client, so it can subscribe the contracts its symbols were.
        /// </summary>
        private DatabentoLiveClient CreateClient()
        {
            DatabentoLiveOptions sessionOptions = this.options.Clone();
            sessionOptions.AutoReconnect = false;
            sessionOptions.ReconnectReplay = ReconnectReplay.None;
            sessionOptions.DeliverHeartbeats = false;

            // a record the gateway skipped would be missing in the volume, or its contract taken for unchanged
            if(this.quoteOptions.Granularity == QuoteGranularity.EveryChange || this.quoteHeartbeatInterval.HasValue)
            {
                sessionOptions.SlowReaderBehavior = SlowReaderBehavior.Warn;
            }

            DatabentoLiveClient client = this.openConnection == null ? new DatabentoLiveClient(sessionOptions) : new DatabentoLiveClient(sessionOptions, this.openConnection);
            client.GetUtcNow = () => this.GetUtcNow();
            return client;
        }

        /// <summary>
        /// Connects and starts a session, and subscribes the contracts the feed has.
        /// </summary>
        private async Task OpenSessionAsync(string sessionDataset, CancellationToken cancellationToken)
        {
            QuoteFeedSession newSession = new QuoteFeedSession(this.CreateClient());
            PendingSubscription contractsSubscription = null;
            try
            {
                using(CancellationTokenSource linkedCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, this.disposeCancellation.Token))
                {
                    await newSession.Client.ConnectAsync(sessionDataset, linkedCancellation.Token).ConfigureAwait(false);
                    await newSession.Client.StartAsync(linkedCancellation.Token).ConfigureAwait(false);
                    newSession.BeginReading();
                    if(this.contracts.Count > 0)
                    {
                        string[] instrumentIds = this.contracts.Keys.Select(instrumentId => instrumentId.ToString(CultureInfo.InvariantCulture)).ToArray();
                        contractsSubscription = new PendingSubscription(instrumentIds, this.contractSchemas.Length, request: null);
                        await this.SendSubscriptionAsync(newSession.Client, instrumentIds, SymbolTypes.InstrumentId, linkedCancellation.Token).ConfigureAwait(false);
                    }
                }
            }
            catch
            {
                newSession.Close();
                throw;
            }

            this.session = newSession;
            this.pendingSubscription = contractsSubscription;
            this.isConnected = !this.isDisposed;
            this.receiver.Begin();
        }

        private async Task SendSubscriptionAsync(DatabentoLiveClient client, string[] names, string stypeIn, CancellationToken cancellationToken)
        {
            try
            {
                foreach(string schema in this.contractSchemas)
                {
                    await client.SubscribeAsync(schema, stypeIn, names, start: null, cancellationToken).ConfigureAwait(false);
                }
            }
            catch(Exception ex) when(ex is not OperationCanceledException && client.LastSession.ClosedAt.HasValue)
            {
                // the connection was lost, which the next read finds: it knows why, and what becomes of the subscription
            }
        }

        /// <summary>
        /// Closes the session and its replay, and forgets what came on them. The feed keeps its symbols, and which contracts they are.
        /// </summary>
        private void CloseSession()
        {
            this.isConnected = false;
            this.session?.Close();
            this.session = null;
            this.pendingSubscription = null;
            this.replay?.Cancel();
            this.replay = null;
            this.replayDueAt = null;
            foreach(QuoteContract contract in this.contracts.Values)
            {
                contract.BeginSession(this.quoteOptions.IncludeTotals);
            }
        }

        /// <summary>
        /// Tells of a failed session, and opens another if the options say so.
        /// </summary>
        private async Task RecoverAsync(Exception failure)
        {
            if(this.session == null)
            {
                this.receiver.End(failure);
                return;
            }

            DatabentoLiveClient failedClient = this.session.Client;
            this.lastHeardAt = failedClient.LastSession.LastHeardAt;
            this.isReconnecting = this.options.AutoReconnect && LiveRetryPolicy.IsConnectionLoss(failedClient.LastSession, failure);

            // one from an earlier loss may still wait for its turn
            this.interruptedRequest ??= this.pendingSubscription?.Request;
            this.CloseSession();
            this.OnStatusChanged(new LiveConnectionStatusChangedEventArgs(LiveConnectionStatus.Disconnected, failure, this.lastHeardAt, this.isReconnecting));
            if(!this.isReconnecting)
            {
                this.GiveUpSession(failure);
                return;
            }

            if(LiveRetryPolicy.HasHeld(failedClient.LastSession, failure, failedClient.SilenceTimeout, this.options))
            {
                this.reconnectAttempts = 0;
            }

            try
            {
                await this.OpenSessionWithRetriesAsync(failure).ConfigureAwait(false);
            }
            catch(Exception ex)
            {
                this.isReconnecting = false;
                if(!this.isDisposed)
                {
                    this.OnStatusChanged(new LiveConnectionStatusChangedEventArgs(LiveConnectionStatus.Disconnected, ex, this.lastHeardAt, isReconnecting: false));
                    this.GiveUpSession(ex);
                }

                return;
            }

            this.isReconnecting = false;
            this.TellConnected();
        }

        private async Task OpenSessionWithRetriesAsync(Exception failure)
        {
            while(true)
            {
                if(this.reconnectAttempts >= this.options.MaxReconnectAttempts)
                {
                    ExceptionDispatchInfo.Capture(failure).Throw();
                }

                ++this.reconnectAttempts;
                await this.DelayAsync(LiveRetryPolicy.DelayBeforeAttempt(this.options, this.reconnectAttempts), this.disposeCancellation.Token).ConfigureAwait(false);
                try
                {
                    await this.OpenSessionAsync(this.dataset, CancellationToken.None).ConfigureAwait(false);
                    return;
                }
                catch(Exception ex) when(LiveRetryPolicy.IsRetriable(ex))
                {
                    failure = ex;
                }
            }
        }

        private void GiveUpSession(Exception failure)
        {
            this.interruptedRequest?.Completion.TrySetException(failure);
            this.interruptedRequest = null;
            this.receiver.End(failure);
        }

        private void TellConnected()
        {
            if(this.isDisposed)
            {
                return;
            }

            this.OnStatusChanged(new LiveConnectionStatusChangedEventArgs(LiveConnectionStatus.Connected, failure: null, this.lastHeardAt, isReconnecting: false));
        }

        // =====================================================================
        // Records
        // =====================================================================

        private void TakeRecord(IRecord record)
        {
            switch(record)
            {
                case BboRecordDbn bbo:
                    if(this.contracts.TryGetValue(bbo.InstrumentId, out QuoteContract bboContract))
                    {
                        bboContract.SetLast(bbo.Price, bbo.Size);
                        bboContract.SetBook(bbo.TsReceivedUtc, bbo.Level.BidPrice, bbo.Level.BidSize, bbo.Level.AskPrice, bbo.Level.AskSize);
                        this.PublishQuotes(bboContract);
                    }

                    break;

                // no quote of its own: the next one-second quote has the totals
                case OhlcvRecordDbn bar:
                    if(this.contracts.TryGetValue(bar.InstrumentId, out QuoteContract barContract)
                        && barContract.AddToTotals(bar.TsEventUtc, bar.Open, bar.High, bar.Low, (long)bar.Volume))
                    {
                        foreach(QuoteSymbol subscriber in barContract.Subscribers)
                        {
                            this.receiver.Refresh(subscriber.SentSymbol, barContract.ToQuote(subscriber));
                        }
                    }

                    break;

                case TbboRecordDbn tbbo:
                    if(this.contracts.TryGetValue(tbbo.InstrumentId, out QuoteContract tbboContract))
                    {
                        AddTrade(tbboContract, tbbo.TsReceivedUtc, tbbo.Price, tbbo.Size);
                        tbboContract.SetBook(tbbo.TsReceivedUtc, tbbo.Level.BidPrice, tbbo.Level.BidSize, tbbo.Level.AskPrice, tbbo.Level.AskSize);
                        this.PublishQuotes(tbboContract);
                    }

                    break;

                case Mbp1RecordDbn mbp1:
                    if(this.contracts.TryGetValue(mbp1.InstrumentId, out QuoteContract mbp1Contract))
                    {
                        if(mbp1.Action == OrderBookAction.Trade)
                        {
                            AddTrade(mbp1Contract, mbp1.TsReceivedUtc, mbp1.Price, mbp1.Size);
                        }

                        mbp1Contract.SetBook(mbp1.TsReceivedUtc, mbp1.BidPrice, mbp1.BidSize, mbp1.AskPrice, mbp1.AskSize);
                        this.PublishQuotes(mbp1Contract);
                    }

                    break;

                case SymbolMappingRecordDbn mapping:
                    if(this.pendingSubscription != null)
                    {
                        // the contract is known only once all its requests were mapped, so that none of an earlier subscription is taken for one of a later
                        if(this.pendingSubscription.TakeMapping(mapping))
                        {
                            this.BeginQuotes(mapping);
                        }

                        this.EndPendingSubscriptionIfAnswered();
                    }

                    break;

                // each schema has its own, and the quotes of its second may still be on their way after another's, but those of the second before have come
                case SystemRecordDbn system when this.quoteHeartbeatInterval.HasValue && system.Code == LiveSystemCode.EndOfInterval:
                    this.PublishDueHeartbeats(system.TsEventUtc.AddSeconds(-1));
                    break;

                case ErrorRecordDbn error when error.Code == LiveErrorCode.SymbolResolutionFailed:
                    if(this.pendingSubscription != null)
                    {
                        this.pendingSubscription.TakeSymbolError(error.Message);
                        this.EndPendingSubscriptionIfAnswered();
                    }

                    break;
            }
        }

        private static void AddTrade(QuoteContract contract, DateTime receivedAt, double price, uint size)
        {
            contract.SetLast(price, size);
            contract.AddToTotals(receivedAt, price, price, price, size);
        }

        /// <summary>
        /// Begins the quotes of a contract the gateway has mapped, on subscribing a symbol or after a reconnect, with one that comes at once. A symbol that joins a contract already mapped needs no
        /// replay of its own.
        /// </summary>
        private void BeginQuotes(SymbolMappingRecordDbn mapping)
        {
            QuoteRequest request = this.pendingSubscription.Request;
            if(!this.contracts.TryGetValue(mapping.InstrumentId, out QuoteContract contract))
            {
                contract = new QuoteContract(mapping.InstrumentId, mapping.STypeOutSymbol ?? mapping.STypeInSymbol, this.quoteOptions.IncludeTotals);
            }

            if(!contract.MappedAt.HasValue)
            {
                contract.BeginRecords(mapping.TsEventUtc, this.CreateTotals);
                this.contracts[contract.InstrumentId] = contract;
                if(contract.NeedsReplay)
                {
                    this.replayDueAt ??= Environment.TickCount64 + (long)this.ReplayWait.TotalMilliseconds;
                }
            }

            if(request == null)
            {
                this.PublishQuotes(contract);
                return;
            }

            QuoteSymbol symbol = request.Symbol;
            symbol.Contract = contract;
            contract.Subscribers.Add(symbol);
            this.symbols.Add(symbol.SentSymbol, symbol);
            if(!request.Completion.Task.IsCompleted)
            {
                // before the call returns, so its caller finds the quote
                this.PublishQuote(contract, symbol);
            }

            if(!request.Completion.TrySetResult())
            {
                this.canceledSymbol = symbol;
            }
        }

        private void EndPendingSubscriptionIfAnswered()
        {
            if(this.pendingSubscription.IsAnswered)
            {
                this.EndPendingSubscription();
            }
        }

        /// <summary>
        /// Gives up the names of the pending subscription that were not mapped: the symbol just subscribed, or contracts that are gone after a reconnect, as when they expired meanwhile.
        /// </summary>
        private void EndPendingSubscription()
        {
            PendingSubscription endedSubscription = this.pendingSubscription;
            this.pendingSubscription = null;
            foreach(string name in endedSubscription.UnmappedNames)
            {
                string message = PendingSubscription.ErrorMessage(name, endedSubscription.SymbolErrors);
                if(endedSubscription.Request != null)
                {
                    endedSubscription.Request.Completion.TrySetException(new DatabentoLiveException(LiveFailureReason.SymbolNotResolved, message));
                    continue;
                }

                this.contracts.Remove(uint.Parse(name, CultureInfo.InvariantCulture), out QuoteContract goneContract);
                foreach(QuoteSymbol subscriber in goneContract.Subscribers)
                {
                    this.symbols.Remove(subscriber.SentSymbol);
                    this.receiver.Remove(subscriber.SentSymbol);
                    this.OnFaulted(new QuoteSubscriptionFaultedEventArgs(subscriber.RequestedSymbol, QuoteSubscriptionFault.SymbolNotResolved, message, failure: null));
                }
            }
        }

        private bool IsCurrent(QuoteContract contract)
        {
            return this.contracts.TryGetValue(contract.InstrumentId, out QuoteContract currentContract) && ReferenceEquals(currentContract, contract);
        }

        // =====================================================================
        // Totals and quotes
        // =====================================================================

        private QuoteTotals CreateTotals(DateTime utcTime)
        {
            return new QuoteTotals(this.priceSchedule, this.volumeSchedule, utcTime);
        }

        /// <summary>
        /// Starts a replay for the contracts that wait for one, a little after the first of them. One runs at a time, and those that come meanwhile share the next.
        /// </summary>
        private void StartReplayIfDue()
        {
            if(this.replay != null || !this.replayDueAt.HasValue || Environment.TickCount64 < this.replayDueAt.Value)
            {
                return;
            }

            this.replayDueAt = null;
            QuoteContract[] waitingContracts = this.contracts.Values.Where(contract => contract.NeedsReplay).ToArray();
            if(waitingContracts.Length == 0)
            {
                return;
            }

            foreach(QuoteContract contract in waitingContracts)
            {
                contract.NeedsReplay = false;
            }

            this.replay = new TotalsReplay(waitingContracts, this.dataset, this.options, this.CreateClient, (delay, cancellationToken) => this.DelayAsync(delay, cancellationToken), this.CreateTotals);
            this.replay.Start();
        }

        /// <summary>
        /// Takes the totals of a replay that is done, or marks them as unavailable.
        /// </summary>
        private void TakeFinishedReplay()
        {
            if(this.replay == null || !this.replay.Completion.IsCompleted)
            {
                return;
            }

            TotalsReplay finishedReplay = this.replay;
            this.replay = null;
            foreach(QuoteContract contract in finishedReplay.Contracts.Where(this.IsCurrent))
            {
                QuoteTotals totals = finishedReplay.TotalsOf(contract);
                contract.EndReplay(totals);
                if(totals == null)
                {
                    string message = finishedReplay.ErrorOf(contract) ?? finishedReplay.Failure.Message;
                    foreach(QuoteSymbol subscriber in contract.Subscribers)
                    {
                        this.OnFaulted(new QuoteSubscriptionFaultedEventArgs(subscriber.RequestedSymbol, QuoteSubscriptionFault.TotalsUnavailable, message, finishedReplay.Failure));
                    }
                }

                this.PublishQuotes(contract);
            }
        }

        /// <summary>
        /// Gives a heartbeat of every contract without a quote for the interval, as of the end of a second whose quotes have all come.
        /// </summary>
        private void PublishDueHeartbeats(DateTime secondEnd)
        {
            foreach(QuoteContract contract in this.contracts.Values)
            {
                if(contract.TryBeginHeartbeat(secondEnd, this.quoteHeartbeatInterval.Value))
                {
                    this.PublishQuotes(contract, isHeartbeat: true);
                }
            }
        }

        private void PublishQuotes(QuoteContract contract, bool isHeartbeat = false)
        {
            foreach(QuoteSymbol subscriber in contract.Subscribers)
            {
                this.PublishQuote(contract, subscriber, isHeartbeat);
            }
        }

        private void PublishQuote(QuoteContract contract, QuoteSymbol subscriber, bool isHeartbeat = false)
        {
            if(!this.waitForTotals || contract.TotalsStatus != QuoteTotalsStatus.Pending)
            {
                this.receiver.Publish(subscriber.SentSymbol, contract.ToQuote(subscriber, isHeartbeat));
            }
        }
    }
}
