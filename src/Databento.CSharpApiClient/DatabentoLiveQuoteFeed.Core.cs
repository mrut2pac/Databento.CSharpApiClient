using System;
using System.Collections.Generic;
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

        /// <summary>The schemas a contract is subscribed to: the quotes' and, unless its trades make the totals, the bars'.</summary>
        private string[] ContractSchemas => this.quoteOptions.IncludeTotals && this.quoteOptions.Granularity == QuoteGranularity.OneSecond
            ? new[] { this.QuoteSchema, Schema.Ohlcv1Sec }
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
                        await this.SendSubscriptionAsync(newSession, new QuoteSubscription { Contracts = knownContracts }, SymbolTypes.InstrumentId, linkedCancellation.Token).ConfigureAwait(false);
                    }

                    foreach(IGrouping<string, QuoteSymbol> group in unresolvedSymbols.GroupBy(symbol => symbol.STypeIn))
                    {
                        await this.SendSubscriptionAsync(newSession, new QuoteSubscription { Symbols = group.ToArray() }, group.Key, linkedCancellation.Token).ConfigureAwait(false);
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

        /// <summary>Sends a subscription, one request for each schema, whose acknowledgments may be read before this returns.</summary>
        private async Task SendSubscriptionAsync(QuoteFeedSession targetSession, QuoteSubscription subscription, string stypeIn, CancellationToken cancellationToken)
        {
            string[] schemas = this.ContractSchemas;
            string[] names = subscription.Contracts.Count > 0
                ? subscription.Contracts.Select(contract => contract.InstrumentId.ToString(CultureInfo.InvariantCulture)).ToArray()
                : subscription.Symbols.Select(symbol => symbol.SentSymbol).ToArray();
            int firstId;
            lock(this.stateLock)
            {
                firstId = targetSession.NextSubscriptionId;
                targetSession.NextSubscriptionId += schemas.Length;
                subscription.UnacknowledgedCount = schemas.Length;
                for(int i = 0; i < schemas.Length; i++)
                {
                    targetSession.UnacknowledgedRequests.Add(firstId + i, subscription);
                }

                foreach(QuoteSymbol symbol in subscription.Symbols)
                {
                    symbol.Subscription = subscription;
                }
            }

            for(int i = 0; i < schemas.Length; i++)
            {
                try
                {
                    // once one was sent the others are too, or the contract would be without its totals
                    await targetSession.Client.SubscribeAsync(schemas[i], stypeIn, names, start: null, i == 0 ? cancellationToken : CancellationToken.None).ConfigureAwait(false);
                }
                catch when(i == 0)
                {
                    // nothing was sent, or the session is closed
                    lock(this.stateLock)
                    {
                        targetSession.NextSubscriptionId = firstId;
                        for(int j = 0; j < schemas.Length; j++)
                        {
                            targetSession.UnacknowledgedRequests.Remove(firstId + j);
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
                                this.recordsSincePause++;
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
                            this.StartReplayIfNeeded();
                        }
                    }

                    if(!hasRecord && failure == null)
                    {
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
                    // a failure is thrown by the next read; a cancellation is seen at the top
                    await Task.WhenAny(nextEvent, WaitForCancellation(cancellationToken, out CancellationTokenRegistration registration)).ConfigureAwait(false);
                    registration.Dispose();
                }
            }
        }

        private static Task WaitForCancellation(CancellationToken cancellationToken, out CancellationTokenRegistration registration)
        {
            TaskCompletionSource canceled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            registration = cancellationToken.Register(() => canceled.TrySetResult());
            return canceled.Task;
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

                this.reconnectAttempts++;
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
                    this.TakeMapping(mapping);
                    break;

                case SystemRecordDbn system when system.Code == LiveSystemCode.SubscriptionAck:
                    this.TakeAcknowledgment(currentSession, system);
                    break;

                // it comes after the records of its interval, so each second gives one quote with all that changed
                case SystemRecordDbn system when system.Code == LiveSystemCode.EndOfInterval && LiveMessages.IsEndOfInterval(system.Message, this.QuoteSchema):
                    this.GiveChangedQuotes();
                    break;

                case ErrorRecordDbn error when error.Code == LiveErrorCode.SymbolResolutionFailed:
                    this.TakeUnresolved(error.Message);
                    break;
            }
        }

        private static void AddTrade(QuoteContract contract, DateTime receivedAt, double price, uint size)
        {
            contract.SetLast(price, size);
            contract.AddToTotals(receivedAt, price, price, price, size);
        }

        /// <summary>Finds which contract a symbol is.</summary>
        private void TakeMapping(SymbolMappingRecordDbn mapping)
        {
            // on reconnecting the contracts are subscribed by their instrument IDs, which are no symbols of the caller's
            if(mapping.STypeInSymbol == null
                || !this.symbols.TryGetValue(mapping.STypeInSymbol, out QuoteSymbol symbol)
                || symbol.Contract != null)
            {
                return;
            }

            if(!this.contracts.TryGetValue(mapping.InstrumentId, out QuoteContract contract))
            {
                contract = new QuoteContract(mapping.InstrumentId, mapping.STypeOutSymbol ?? mapping.STypeInSymbol, this.quoteOptions.IncludeTotals);
                this.contracts.Add(contract.InstrumentId, contract);
            }

            symbol.Contract = contract;
            QuoteSubscription subscription = symbol.Subscription;
            symbol.Subscription = null;
            if(symbol.IsWanted)
            {
                contract.Subscribers.Add(symbol);
            }
            else
            {
                this.symbols.Remove(symbol.SentSymbol);
            }

            this.hasIdleContract |= contract.Subscribers.Count == 0;
            if(subscription.UnacknowledgedCount == 0)
            {
                this.BeginQuotes(contract, symbol, subscription.AcknowledgedAt);
            }
        }

        private void TakeAcknowledgment(QuoteFeedSession currentSession, SystemRecordDbn acknowledgment)
        {
            int? id = LiveMessages.AcknowledgedIdOf(acknowledgment.Message);
            if(!id.HasValue || !currentSession.UnacknowledgedRequests.Remove(id.Value, out QuoteSubscription subscription))
            {
                return;
            }

            subscription.UnacknowledgedCount--;
            subscription.AcknowledgedAt = acknowledgment.TsEventUtc;
            if(subscription.UnacknowledgedCount > 0)
            {
                return;
            }

            foreach(QuoteContract contract in subscription.Contracts.Where(this.IsCurrent))
            {
                this.BeginQuotes(contract, subscriber: null, subscription.AcknowledgedAt);
            }

            foreach(QuoteSymbol symbol in subscription.Symbols.Where(symbol => symbol.Contract != null))
            {
                this.BeginQuotes(symbol.Contract, symbol, subscription.AcknowledgedAt);
            }
        }

        /// <summary>
        /// Gives a contract's first quote, once the gateway has acknowledged its subscriptions and the contract is known: to all its symbols, or only the one that joins a contract already
        /// acknowledged, which needs no replay of its own.
        /// </summary>
        private void BeginQuotes(QuoteContract contract, QuoteSymbol subscriber, DateTime acknowledgedAt)
        {
            if(!contract.AcknowledgedAt.HasValue)
            {
                contract.Acknowledge(acknowledgedAt);
                this.GiveQuotes(contract);
            }
            else if(subscriber != null && subscriber.IsWanted)
            {
                this.GiveQuote(contract, subscriber);
            }
        }

        private void TakeUnresolved(string message)
        {
            string unresolvedName = LiveMessages.UnresolvedSymbolOf(message);
            if(unresolvedName == null)
            {
                return;
            }

            if(this.symbols.TryGetValue(unresolvedName, out QuoteSymbol symbol) && symbol.Contract == null)
            {
                this.RemoveUnresolved(symbol, message);
            }
            else if(uint.TryParse(unresolvedName, NumberStyles.None, CultureInfo.InvariantCulture, out uint instrumentId)
                && this.contracts.Remove(instrumentId, out QuoteContract contract))
            {
                // a contract that expired while the feed was disconnected
                this.changedContracts.Remove(contract);
                foreach(QuoteSymbol subscriber in contract.Subscribers)
                {
                    this.RemoveUnresolved(subscriber, message);
                }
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
        /// Starts a replay for the contracts that wait for one, unless one is running, which they then follow. It waits for the acknowledgments still to come, so contracts subscribed one right after
        /// another share a replay.
        /// </summary>
        private void StartReplayIfNeeded()
        {
            if(this.replay != null || this.session.UnacknowledgedRequests.Count > 0)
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
