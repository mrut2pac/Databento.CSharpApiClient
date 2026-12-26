using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

using Databento.CSharpApiClient.DataModel;
using Databento.CSharpApiClient.DataModel.Dbn;
using Databento.CSharpApiClient.Exceptions;
using Databento.CSharpApiClient.Live;

namespace Databento.CSharpApiClient
{
    public sealed partial class DatabentoLiveQuoteFeed
    {
        /// <summary>After how many records without a pause the combined quotes are given all the same, so a long burst does not hold them back.</summary>
        internal const int RecordsBetweenQuotes = 1000;

        private readonly Queue<(QuoteSymbol Subscriber, Quote Quote)> waitingQuotes = new Queue<(QuoteSymbol Subscriber, Quote Quote)>();
        private readonly Queue<QuoteSubscriptionFaultedEventArgs> waitingFaults = new Queue<QuoteSubscriptionFaultedEventArgs>();
        private readonly List<QuoteContract> changedContracts = new List<QuoteContract>();
        private TotalsReplay replay;
        private int recordsSincePause;
        private int reconnectAttempts;

        // set when a contract lost its last symbol, or came without one, until the gateway was told
        private bool hasIdleContract;

        private string QuoteSchema => this.quoteOptions.Granularity switch
        {
            QuoteGranularity.EveryTrade => Schema.Tbbo,
            QuoteGranularity.EveryChange => Schema.Mbp1,
            _ => Schema.Bbo1Sec,
        };

        /// <summary>
        /// The schemas a contract is subscribed to: the quotes' and, unless its trades make the totals, the bars'. The quotes' is last, so that none of its records is read before the contract is
        /// known.
        /// </summary>
        private string[] ContractSchemas => this.quoteOptions.IncludeTotals && this.quoteOptions.Granularity == QuoteGranularity.OneSecond
            ? new[] { Schema.Ohlcv1Sec, this.QuoteSchema }
            : new[] { this.QuoteSchema };

        private static QuoteSymbol ToQuoteSymbol(string symbol)
        {
            DatabentoLiveClient.CheckControlValue(symbol, nameof(symbol));
            if(symbol.Contains(',', StringComparison.Ordinal)
                || string.Equals(symbol, DatabentoConstants.AllSymbols, StringComparison.Ordinal)
                || symbol.EndsWith(DatabentoConstants.FutureParentSuffix, StringComparison.Ordinal)
                || symbol.EndsWith(DatabentoConstants.OptionParentSuffix, StringComparison.Ordinal)
                || symbol.EndsWith(DatabentoConstants.SpotParentSuffix, StringComparison.Ordinal))
            {
                throw new ArgumentException("A quote is of one contract, by its own symbol such as ESH7 or a continuous one such as ES.v.0, and \"" + symbol + "\" is not one.", nameof(symbol));
            }

            Match continuous = Regex.Match(symbol, @"^(?<root>.+)\.(?<rule>[cnv])\.(?<rank>[0-9]+)\z", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
            return new QuoteSymbol
            {
                RequestedSymbol = symbol,
                SentSymbol = continuous.Success ? continuous.Groups["root"].Value + "." + continuous.Groups["rule"].Value.ToLowerInvariant() + "." + continuous.Groups["rank"].Value : symbol,
                STypeIn = continuous.Success ? SymbolTypes.Continuous : SymbolTypes.RawSymbol,
            };
        }

        private QuoteTotals CreateTotals(DateTime utcTime)
        {
            return new QuoteTotals(this.priceSchedule, this.volumeSchedule, utcTime, isComplete: true);
        }

        /// <summary>Makes a client for one session: the feed reconnects by itself, with a new client, so it can subscribe the contracts its symbols were.</summary>
        private DatabentoLiveClient CreateClient()
        {
            DatabentoLiveOptions sessionOptions = this.options.Clone();
            sessionOptions.AutoReconnect = false;
            sessionOptions.ReconnectReplay = ReconnectReplay.None;
            sessionOptions.DeliverHeartbeats = false;
            if(this.quoteOptions.Granularity == QuoteGranularity.EveryChange)
            {
                sessionOptions.SlowReaderBehavior = SlowReaderBehavior.Warn;
            }

            DatabentoLiveClient client = this.openConnection == null ? new DatabentoLiveClient(sessionOptions) : new DatabentoLiveClient(sessionOptions, this.openConnection);
            client.GetUtcNow = () => this.GetUtcNow();
            return client;
        }

        // =====================================================================
        // Sessions, under the control lock
        // =====================================================================

        /// <summary>Connects and starts a session, and subscribes what the feed has: its contracts, and the symbols whose contract is not known yet.</summary>
        private async Task OpenSessionAsync(CancellationToken cancellationToken)
        {
            QuoteFeedSession newSession = new QuoteFeedSession(this.CreateClient());
            QuoteSymbol[] unresolvedSymbols;
            QuoteContract[] knownContracts;
            try
            {
                using(CancellationTokenSource linkedCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, this.disposeCancellation.Token))
                {
                    await newSession.Client.ConnectAsync(this.Dataset, linkedCancellation.Token).ConfigureAwait(false);
                    await newSession.Client.StartAsync(linkedCancellation.Token).ConfigureAwait(false);
                    lock(this.stateLock)
                    {
                        unresolvedSymbols = this.symbols.Values.Where(symbol => symbol.Contract == null).ToArray();
                        knownContracts = this.contracts.Values.ToArray();
                    }

                    if(knownContracts.Length > 0)
                    {
                        Dictionary<string, PendingMapping> contractMappings = knownContracts.ToDictionary(
                            contract => contract.InstrumentId.ToString(CultureInfo.InvariantCulture),
                            contract => new PendingMapping { Contract = contract });
                        await this.SendSubscriptionAsync(newSession, contractMappings, SymbolTypes.InstrumentId, linkedCancellation.Token).ConfigureAwait(false);
                    }

                    foreach(IGrouping<string, QuoteSymbol> group in unresolvedSymbols.GroupBy(symbol => symbol.STypeIn))
                    {
                        Dictionary<string, PendingMapping> symbolMappings = group.ToDictionary(symbol => symbol.SentSymbol, symbol => new PendingMapping { Symbol = symbol });
                        await this.SendSubscriptionAsync(newSession, symbolMappings, group.Key, linkedCancellation.Token).ConfigureAwait(false);
                    }
                }
            }
            catch(OperationCanceledException) when(this.isDisposed && !cancellationToken.IsCancellationRequested)
            {
                newSession.Close();
                throw new ObjectDisposedException(nameof(DatabentoLiveQuoteFeed));
            }
            catch
            {
                newSession.Close();
                throw;
            }

            lock(this.stateLock)
            {
                if(this.isDisposed)
                {
                    newSession.Close();
                    throw new ObjectDisposedException(nameof(DatabentoLiveQuoteFeed));
                }

                this.session = newSession;
                this.isConnected = true;
            }
        }

        /// <summary>Closes the session and its replay, and forgets what came on them. The feed keeps its symbols, and which contracts they are.</summary>
        private void CloseSession()
        {
            lock(this.stateLock)
            {
                this.isConnected = false;
                this.session.Close();
                this.replay?.Cancel();
                this.replay = null;
                this.recordsSincePause = 0;
                this.waitingQuotes.Clear();
                this.changedContracts.Clear();

                // nothing of these is left at the gateway to take off
                foreach(QuoteSymbol unwantedSymbol in this.symbols.Values.Where(symbol => !symbol.IsWanted).ToArray())
                {
                    this.symbols.Remove(unwantedSymbol.SentSymbol);
                }

                foreach(QuoteContract contract in this.contracts.Values.ToArray())
                {
                    contract.BeginSession(this.quoteOptions.IncludeTotals);
                    contract.IsListed = false;
                    if(contract.Subscribers.Count == 0)
                    {
                        this.contracts.Remove(contract.InstrumentId);
                    }
                }

                this.hasIdleContract = false;
            }
        }

        /// <summary>Sends a subscription, one request for each schema, whose mapping records may be read before this returns.</summary>
        private async Task SendSubscriptionAsync(QuoteFeedSession targetSession, Dictionary<string, PendingMapping> pendingMappings, string stypeIn, CancellationToken cancellationToken)
        {
            string[] schemas = this.ContractSchemas;
            string[] names = pendingMappings.Keys.ToArray();
            lock(this.stateLock)
            {
                foreach((string name, PendingMapping pendingMapping) in pendingMappings)
                {
                    pendingMapping.RemainingCount = schemas.Length;
                    targetSession.PendingMappings.Add(name, pendingMapping);
                }
            }

            for(int i = 0; i < schemas.Length; ++i)
            {
                try
                {
                    // once one was sent the others are too, or the contract would be without its totals
                    await targetSession.Client.SubscribeAsync(schemas[i], stypeIn, names, start: null, i == 0 ? cancellationToken : CancellationToken.None).ConfigureAwait(false);
                }
                catch
                {
                    // nothing was sent, or the session is closed
                    lock(this.stateLock)
                    {
                        foreach(string name in names)
                        {
                            RemovePending(targetSession, name);
                        }
                    }

                    throw;
                }
            }
        }

        /// <summary>
        /// Takes the contracts without a symbol off at the gateway. It waits while the contract of any symbol is not known yet, since that may be one of them, whose records would end with it.
        /// </summary>
        private async Task UnsubscribeIdleContractsAsync()
        {
            QuoteFeedSession currentSession;
            string[] instrumentIds;
            lock(this.stateLock)
            {
                this.hasIdleContract = this.contracts.Values.Any(contract => contract.Subscribers.Count == 0);
                if(!this.isConnected || !this.CanUnsubscribeIdleContracts())
                {
                    return;
                }

                currentSession = this.session;
                QuoteContract[] idleContracts = this.contracts.Values.Where(contract => contract.Subscribers.Count == 0).ToArray();
                instrumentIds = idleContracts.Select(contract => contract.InstrumentId.ToString(CultureInfo.InvariantCulture)).ToArray();
                foreach(QuoteContract contract in idleContracts)
                {
                    this.contracts.Remove(contract.InstrumentId);
                    this.changedContracts.Remove(contract);
                }

                this.hasIdleContract = false;
                if(this.replay != null && !this.replay.Contracts.Any(this.IsCurrent))
                {
                    this.replay.Cancel();
                }
            }

            foreach(string instrumentId in instrumentIds)
            {
                try
                {
                    foreach(string schema in this.ContractSchemas)
                    {
                        await currentSession.Client.UnsubscribeAsync(schema, SymbolTypes.InstrumentId, new[] { instrumentId }).ConfigureAwait(false);
                    }
                }
                catch(Exception ex) when(ex is DatabentoLiveException || ex is InvalidOperationException)
                {
                    // the session is closing, which the read tells of, or the client no longer lists the contract, since its symbol was subscribed again and is another one now;
                    // records that still come for it are left out
                }
            }
        }

        private bool CanUnsubscribeIdleContracts()
        {
            return this.hasIdleContract && this.symbols.Values.All(symbol => symbol.Contract != null);
        }

        private bool IsCurrent(QuoteContract contract)
        {
            return this.contracts.TryGetValue(contract.InstrumentId, out QuoteContract currentContract) && ReferenceEquals(currentContract, contract);
        }

        // =====================================================================
        // Reading, by one reader at a time
        // =====================================================================

        private bool TryTakeQuote(out Quote quote)
        {
            lock(this.stateLock)
            {
                while(this.waitingQuotes.TryDequeue(out (QuoteSymbol Subscriber, Quote Quote) next))
                {
                    if(next.Subscriber.IsWanted)
                    {
                        quote = next.Quote;
                        return true;
                    }
                }
            }

            quote = null;
            return false;
        }

        /// <summary>Reads records until there is a quote to give, reconnecting on the way if the options say so.</summary>
        private async Task ReadUntilQuoteAsync(CancellationToken cancellationToken)
        {
            while(true)
            {
                if(cancellationToken.IsCancellationRequested)
                {
                    this.CloseCanceledSession();
                    cancellationToken.ThrowIfCancellationRequested();
                }

                Exception failure;
                Task nextEvent = null;
                TimeSpan waitLimit = TimeSpan.Zero;
                bool hasQuote;
                bool shouldUnsubscribe;
                QuoteFeedSession currentSession = this.session;
                lock(this.stateLock)
                {
                    ObjectDisposedException.ThrowIf(this.isDisposed, this);
                    bool hasRecord = false;
                    if(currentSession.Failure == null)
                    {
                        // a failure in taking what was read, as when the caller's resets have none left, ends the session like one of the connection, rather than leaving totals half done
                        try
                        {
                            this.TakeFinishedReplay();
                            hasRecord = currentSession.TryReadRecord(out IRecord record);
                            if(hasRecord)
                            {
                                ++this.recordsSincePause;
                                this.TakeRecord(currentSession, record);
                            }
                        }
                        catch(Exception ex)
                        {
                            currentSession.Failure = ex;
                        }
                    }

                    failure = currentSession.Failure;

                    if(!hasRecord || failure != null || this.recordsSincePause >= RecordsBetweenQuotes)
                    {
                        this.recordsSincePause = 0;
                        if(this.quoteOptions.Granularity == QuoteGranularity.EveryChange || failure != null)
                        {
                            this.GiveChangedQuotes();
                        }

                        if(failure == null)
                        {
                            if(!hasRecord)
                            {
                                this.GiveUpMappings(currentSession);
                            }

                            this.StartReplayIfNeeded();
                        }
                    }

                    if(!hasRecord && failure == null)
                    {
                        waitLimit = this.NextMappingLimit(currentSession);
                        nextEvent = this.replay == null ? currentSession.WaitForRecord() : Task.WhenAny(currentSession.WaitForRecord(), this.replay.Completion);
                    }

                    hasQuote = this.waitingQuotes.Count > 0;
                    shouldUnsubscribe = this.hasIdleContract && failure == null && this.CanUnsubscribeIdleContracts();
                }

                this.RaiseFaults();
                if(shouldUnsubscribe)
                {
                    await this.UnsubscribeIdleContractsFromReaderAsync(cancellationToken).ConfigureAwait(false);
                }

                // what was read before a failure is given before the failure is told of
                if(hasQuote)
                {
                    return;
                }

                if(failure != null)
                {
                    await this.RecoverAsync(currentSession, failure, cancellationToken).ConfigureAwait(false);
                    return;
                }

                if(nextEvent != null)
                {
                    long waitStart = Stopwatch.GetTimestamp();
                    await WaitAsync(nextEvent, waitLimit, cancellationToken).ConfigureAwait(false);
                    lock(this.stateLock)
                    {
                        foreach(PendingMapping pendingMapping in currentSession.PendingMappings.Values)
                        {
                            pendingMapping.AddWait(waitStart);
                        }
                    }
                }
            }
        }

        /// <summary>Waits for a task, whose failure the next read throws, but no longer than a limit or until the cancellation, which the caller looks for.</summary>
        private static async Task WaitAsync(Task task, TimeSpan limit, CancellationToken cancellationToken)
        {
            using(CancellationTokenSource limitCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                TaskCompletionSource ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                using(limitCancellation.Token.Register(() => ended.TrySetResult()))
                {
                    limitCancellation.CancelAfter(limit);
                    await Task.WhenAny(task, ended.Task).ConfigureAwait(false);
                }
            }
        }

        private async Task UnsubscribeIdleContractsFromReaderAsync(CancellationToken cancellationToken)
        {
            try
            {
                await this.controlLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch(OperationCanceledException)
            {
                // the reader sees it next, and closes the session
                return;
            }

            try
            {
                await this.UnsubscribeIdleContractsAsync().ConfigureAwait(false);
            }
            finally
            {
                this.controlLock.Release();
            }
        }

        private void CloseCanceledSession()
        {
            this.isConnected = false;
            lock(this.stateLock)
            {
                this.replay?.Cancel();
                this.session.Close();
            }
        }

        /// <summary>Raises the faults, one at a time and without a lock, so a handler may subscribe, and one that throws leaves the others for the next read.</summary>
        private void RaiseFaults()
        {
            while(true)
            {
                QuoteSubscriptionFaultedEventArgs fault;
                lock(this.stateLock)
                {
                    if(!this.waitingFaults.TryDequeue(out fault))
                    {
                        return;
                    }
                }

                this.SubscriptionFaulted?.Invoke(this, fault);
            }
        }

        /// <summary>Tells of a failed session, and opens another if the options say so; else throws the failure.</summary>
        private async Task RecoverAsync(QuoteFeedSession failedSession, Exception failure, CancellationToken cancellationToken)
        {
            try
            {
                await this.RecoverOrThrowAsync(failedSession, failure, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                // also when a handler threw or the wait for the lock was canceled, or later symbols would wait for a session that does not come
                this.isReconnecting = false;
            }
        }

        private async Task RecoverOrThrowAsync(QuoteFeedSession failedSession, Exception failure, CancellationToken cancellationToken)
        {
            ObjectDisposedException.ThrowIf(this.isDisposed, this);
            DateTimeOffset? lastHeardAt = failedSession.Client.LastSession.LastHeardAt;
            bool isReconnecting = this.options.AutoReconnect && LiveRetryPolicy.IsConnectionLoss(failedSession.Client.LastSession, failure);
            this.isReconnecting = isReconnecting;
            this.isConnected = false;
            failedSession.Close();
            lock(this.stateLock)
            {
                this.replay?.Cancel();
            }

            this.ConnectionStatusChanged?.Invoke(this, new LiveConnectionStatusChangedEventArgs(LiveConnectionStatus.Disconnected, failure, lastHeardAt));
            if(!isReconnecting)
            {
                ExceptionDispatchInfo.Capture(failure).Throw();
            }

            using(CancellationTokenSource linkedCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, this.disposeCancellation.Token))
            {
                try
                {
                    // held throughout, waits included, so a subscription made meanwhile goes to the new session
                    await this.controlLock.WaitAsync(linkedCancellation.Token).ConfigureAwait(false);
                    try
                    {
                        this.CloseSession();
                        if(LiveRetryPolicy.HasHeld(failedSession.Client.LastSession, failure, failedSession.Client.SilenceTimeout, this.options))
                        {
                            this.reconnectAttempts = 0;
                        }

                        await this.OpenSessionWithRetriesAsync(failure, linkedCancellation.Token).ConfigureAwait(false);

                        // each session has a client of its own, which knows nothing of the one before
                        this.session.Client.LastSession.FollowsSymbolError = failedSession.Client.LastSession.ClosedAfterSymbolError;
                    }
                    finally
                    {
                        this.isReconnecting = false;
                        this.controlLock.Release();
                    }
                }
                catch(OperationCanceledException)
                {
                    ObjectDisposedException.ThrowIf(this.isDisposed, this);
                    throw new OperationCanceledException("Reconnecting to the live gateway was canceled.", cancellationToken);
                }
            }

            this.ConnectionStatusChanged?.Invoke(this, new LiveConnectionStatusChangedEventArgs(LiveConnectionStatus.Connected, failure: null, lastHeardAt));
        }

        private async Task OpenSessionWithRetriesAsync(Exception failure, CancellationToken cancellationToken)
        {
            while(true)
            {
                if(this.reconnectAttempts >= this.options.MaxReconnectAttempts)
                {
                    ExceptionDispatchInfo.Capture(failure).Throw();
                }

                ++this.reconnectAttempts;
                await this.DelayAsync(LiveRetryPolicy.DelayBeforeAttempt(this.options, this.reconnectAttempts), cancellationToken).ConfigureAwait(false);
                try
                {
                    await this.OpenSessionAsync(cancellationToken).ConfigureAwait(false);
                    return;
                }
                catch(Exception ex) when(LiveRetryPolicy.IsRetried(ex))
                {
                    failure = ex;
                }
            }
        }

        // =====================================================================
        // Records, under the state lock
        // =====================================================================

        private void TakeRecord(QuoteFeedSession currentSession, IRecord record)
        {
            switch(record)
            {
                case BboRecordDbn bbo:
                    if(this.contracts.TryGetValue(bbo.InstrumentId, out QuoteContract bboContract))
                    {
                        bboContract.SetLast(bbo.Price, bbo.Size);
                        bboContract.SetBook(bbo.TsReceivedUtc, bbo.Level.BidPrice, bbo.Level.BidSize, bbo.Level.AskPrice, bbo.Level.AskSize);
                        this.NoteChanged(bboContract);
                    }

                    break;

                case OhlcvRecordDbn bar:
                    if(this.contracts.TryGetValue(bar.InstrumentId, out QuoteContract barContract))
                    {
                        barContract.AddToTotals(bar.TsEventUtc, bar.Open, bar.High, bar.Low, (long)bar.Volume);
                        this.NoteChanged(barContract);
                    }

                    break;

                case TbboRecordDbn tbbo:
                    if(this.contracts.TryGetValue(tbbo.InstrumentId, out QuoteContract tbboContract))
                    {
                        AddTrade(tbboContract, tbbo.TsReceivedUtc, tbbo.Price, tbbo.Size);
                        tbboContract.SetBook(tbbo.TsReceivedUtc, tbbo.Level.BidPrice, tbbo.Level.BidSize, tbbo.Level.AskPrice, tbbo.Level.AskSize);
                        this.GiveQuotes(tbboContract);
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
                        if(this.quoteOptions.CombineChanges)
                        {
                            this.NoteChanged(mbp1Contract);
                        }
                        else
                        {
                            this.GiveQuotes(mbp1Contract);
                        }
                    }

                    break;

                case SymbolMappingRecordDbn mapping:
                    this.TakeMapping(currentSession, mapping);
                    break;

                // it comes after the records of its interval, one for the quotes and one for the bars, and only its text says which: so each second gives a quote, or two if both changed it
                case SystemRecordDbn system when system.Code == LiveSystemCode.EndOfInterval:
                    this.GiveChangedQuotes();
                    break;

                case ErrorRecordDbn error when error.Code == LiveErrorCode.SymbolResolutionFailed:
                    if(currentSession.PendingMappings.Count > 0)
                    {
                        currentSession.SymbolErrors.Add(error.Message);
                    }

                    break;
            }
        }

        private static void AddTrade(QuoteContract contract, DateTime receivedAt, double price, uint size)
        {
            contract.SetLast(price, size);
            contract.AddToTotals(receivedAt, price, price, price, size);
        }

        /// <summary>Finds which contract a symbol is, once the mapping records of all its requests have come, so that none of an earlier subscription is taken for one of a later.</summary>
        private void TakeMapping(QuoteFeedSession currentSession, SymbolMappingRecordDbn mapping)
        {
            if(mapping.STypeInSymbol == null || !currentSession.PendingMappings.TryGetValue(mapping.STypeInSymbol, out PendingMapping pendingMapping))
            {
                return;
            }

            --pendingMapping.RemainingCount;
            if(pendingMapping.RemainingCount > 0)
            {
                return;
            }

            RemovePending(currentSession, mapping.STypeInSymbol);
            QuoteSymbol symbol = pendingMapping.Symbol;
            if(symbol == null)
            {
                if(this.IsCurrent(pendingMapping.Contract))
                {
                    this.BeginQuotes(pendingMapping.Contract, subscriber: null, mapping.TsEventUtc);
                }

                return;
            }

            if(!this.contracts.TryGetValue(mapping.InstrumentId, out QuoteContract contract))
            {
                contract = new QuoteContract(mapping.InstrumentId, mapping.STypeOutSymbol ?? mapping.STypeInSymbol, this.quoteOptions.IncludeTotals);
                this.contracts.Add(contract.InstrumentId, contract);
            }

            symbol.Contract = contract;
            if(symbol.IsWanted)
            {
                contract.Subscribers.Add(symbol);
            }
            else
            {
                this.symbols.Remove(symbol.SentSymbol);
            }

            this.hasIdleContract |= contract.Subscribers.Count == 0;
            this.BeginQuotes(contract, symbol, mapping.TsEventUtc);
        }

        /// <summary>
        /// Gives a contract's first quote, once the contract is known: to all its symbols, or only the one that joins a contract already mapped, which needs no replay of its own.
        /// </summary>
        private void BeginQuotes(QuoteContract contract, QuoteSymbol subscriber, DateTime mappedAt)
        {
            if(!contract.MappedAt.HasValue)
            {
                contract.BeginRecords(mappedAt);
                this.GiveQuotes(contract);
            }
            else if(subscriber != null && subscriber.IsWanted)
            {
                this.GiveQuote(contract, subscriber);
            }
        }

        /// <summary>
        /// Gives up the names the gateway has not mapped in time. It sends an error for a symbol it does not know, but only the error's text names the symbol, and that may change.
        /// </summary>
        private void GiveUpMappings(QuoteFeedSession currentSession)
        {
            foreach((string name, PendingMapping pendingMapping) in currentSession.PendingMappings.Where(pending => pending.Value.Waited >= this.MappingTimeout).ToArray())
            {
                string message = PendingMapping.ErrorMessage(name, currentSession.SymbolErrors);
                RemovePending(currentSession, name);
                if(pendingMapping.Symbol != null)
                {
                    this.RemoveUnresolved(pendingMapping.Symbol, message);
                }
                else if(this.IsCurrent(pendingMapping.Contract))
                {
                    this.RemoveUnresolved(pendingMapping.Contract, message);
                }
            }
        }

        /// <summary>
        /// How long to wait at most for the next record: until a replay stops waiting for a mapping, or the mapping is given up. It has a limit without any too, since a symbol may be subscribed
        /// during the wait.
        /// </summary>
        private TimeSpan NextMappingLimit(QuoteFeedSession currentSession)
        {
            TimeSpan nextLimit = this.MappingTimeout;
            foreach(PendingMapping pendingMapping in currentSession.PendingMappings.Values)
            {
                TimeSpan limit = (pendingMapping.Waited < this.ReplayWait && this.ReplayWait < this.MappingTimeout ? this.ReplayWait : this.MappingTimeout) - pendingMapping.Waited;
                nextLimit = limit < nextLimit ? limit : nextLimit;
            }

            // a wait may end a little early, and one of less than a millisecond would not wait at all
            return nextLimit < TimeSpan.FromMilliseconds(1) ? TimeSpan.FromMilliseconds(1) : nextLimit;
        }

        private static void RemovePending(QuoteFeedSession currentSession, string name)
        {
            currentSession.PendingMappings.Remove(name);
            if(currentSession.PendingMappings.Count == 0)
            {
                currentSession.SymbolErrors.Clear();
            }
        }

        /// <summary>Takes off a contract the gateway no longer knows after a reconnect, as when it expired meanwhile.</summary>
        private void RemoveUnresolved(QuoteContract contract, string message)
        {
            // its other names may have been mapped, and then it is known
            if(contract.MappedAt.HasValue)
            {
                return;
            }

            this.contracts.Remove(contract.InstrumentId);
            this.changedContracts.Remove(contract);
            foreach(QuoteSymbol subscriber in contract.Subscribers)
            {
                this.RemoveUnresolved(subscriber, message);
            }
        }

        private void RemoveUnresolved(QuoteSymbol symbol, string message)
        {
            this.symbols.Remove(symbol.SentSymbol);
            if(symbol.IsWanted)
            {
                symbol.IsWanted = false;
                this.waitingFaults.Enqueue(new QuoteSubscriptionFaultedEventArgs(symbol.RequestedSymbol, QuoteSubscriptionFault.SymbolNotResolved, message, failure: null));
            }
        }

        // =====================================================================
        // Totals and quotes, under the state lock
        // =====================================================================

        /// <summary>
        /// Starts a replay for the contracts that wait for one, unless one is running, which they then follow. It waits a little for the mappings still to come, so contracts subscribed one right
        /// after another share a replay.
        /// </summary>
        private void StartReplayIfNeeded()
        {
            if(this.replay != null || this.session.PendingMappings.Values.Any(pendingMapping => pendingMapping.Waited < this.ReplayWait))
            {
                return;
            }

            QuoteContract[] waitingContracts = this.contracts.Values.Where(contract => contract.NeedsReplay).ToArray();
            if(waitingContracts.Length == 0)
            {
                return;
            }

            foreach(QuoteContract contract in waitingContracts)
            {
                contract.NeedsReplay = false;
            }

            this.replay = new TotalsReplay(waitingContracts, this.Dataset, this.options, this.CreateClient, (delay, cancellationToken) => this.DelayAsync(delay, cancellationToken), this.CreateTotals);
            this.replay.Start();
        }

        /// <summary>Takes the totals of a replay that is done, or marks them as unavailable.</summary>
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

                // from the cut, since the live updates before it were left to the replay: a reset before it does not make the totals complete
                contract.SetTotals(totals ?? new QuoteTotals(this.priceSchedule, this.volumeSchedule, contract.Cut, isComplete: false));
                if(totals == null)
                {
                    string message = finishedReplay.ErrorOf(contract) ?? finishedReplay.Failure.Message;
                    foreach(QuoteSymbol subscriber in contract.Subscribers)
                    {
                        this.waitingFaults.Enqueue(
                            new QuoteSubscriptionFaultedEventArgs(subscriber.RequestedSymbol, QuoteSubscriptionFault.TotalsUnavailable, message, finishedReplay.Failure));
                    }
                }

                this.GiveQuotes(contract);
            }

            // contracts subscribed meanwhile
            this.StartReplayIfNeeded();
        }

        private void NoteChanged(QuoteContract contract)
        {
            if(contract.IsChanged && !contract.IsListed)
            {
                contract.IsListed = true;
                this.changedContracts.Add(contract);
            }
        }

        private void GiveChangedQuotes()
        {
            foreach(QuoteContract contract in this.changedContracts)
            {
                contract.IsListed = false;

                // it may have been given since, with its totals
                if(contract.IsChanged)
                {
                    this.GiveQuotes(contract);
                }
            }

            this.changedContracts.Clear();
        }

        private void GiveQuotes(QuoteContract contract)
        {
            contract.IsChanged = false;
            foreach(QuoteSymbol subscriber in contract.Subscribers)
            {
                this.GiveQuote(contract, subscriber);
            }
        }

        private void GiveQuote(QuoteContract contract, QuoteSymbol subscriber)
        {
            if(!this.quoteOptions.WaitForTotals || contract.TotalsStatus != QuoteTotalsStatus.Pending)
            {
                this.waitingQuotes.Enqueue((subscriber, contract.ToQuote(subscriber)));
            }
        }
    }
}
