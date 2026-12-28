using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using Databento.CSharpApiClient.DataModel;
using Databento.CSharpApiClient.DataModel.Dbn;

namespace Databento.CSharpApiClient.Live
{
    /// <summary>
    /// Works out contracts' totals from their last resets up to each one's cut, from a replay of one-second bars on a session of its own, which is closed when done. A session that drops is tried
    /// again from the start, as the options say.
    /// </summary>
    internal sealed class TotalsReplay
    {
        private readonly Func<DatabentoLiveClient> createClient;
        private readonly Func<TimeSpan, CancellationToken, Task> delayAsync;
        private readonly DatabentoLiveOptions options;
        private readonly string dataset;
        private readonly Func<DateTime, QuoteTotals> createTotals;
        private readonly CancellationTokenSource cancellation = new CancellationTokenSource();
        private readonly Dictionary<uint, ReplayedContract> replayedContracts;

        /// <summary>
        /// Initializes a replay for contracts the gateway has mapped.
        /// </summary>
        /// <param name="contracts">Contracts to work the totals out for</param>
        /// <param name="dataset">Dataset of the contracts</param>
        /// <param name="options">Options of the feed, for the attempts</param>
        /// <param name="createClient">Makes a client for an attempt</param>
        /// <param name="delayAsync">Waits before another attempt</param>
        /// <param name="createTotals">Makes empty totals that count from the last resets at a time</param>
        public TotalsReplay(
            IReadOnlyList<QuoteContract> contracts,
            string dataset,
            DatabentoLiveOptions options,
            Func<DatabentoLiveClient> createClient,
            Func<TimeSpan, CancellationToken, Task> delayAsync,
            Func<DateTime, QuoteTotals> createTotals)
        {
            this.Contracts = contracts;
            this.dataset = dataset;
            this.options = options;
            this.createClient = createClient;
            this.delayAsync = delayAsync;
            this.createTotals = createTotals;

            // copied, since the contracts belong to the loop
            this.replayedContracts = contracts.ToDictionary(contract => contract.InstrumentId, contract => new ReplayedContract(contract.MappedAt.Value, contract.Cut));
        }

        /// <summary>
        /// Gets the contracts whose bars are replayed.
        /// </summary>
        public IReadOnlyList<QuoteContract> Contracts { get; }

        /// <summary>
        /// Gets the work, which does not fail: <see cref="Failure"/> says what went wrong.
        /// </summary>
        public Task Completion { get; private set; }

        /// <summary>
        /// Gets why there are no totals, or <see langword="null"/> if there are.
        /// </summary>
        public Exception Failure { get; private set; }

        /// <summary>
        /// Starts the replay in the background.
        /// </summary>
        public void Start()
        {
            // on the thread pool, so adding up a day's bars does not hold up the quotes
            this.Completion = Task.Run(this.ReplayWithRetriesAsync);
        }

        /// <summary>
        /// Ends the replay, on the thread pool, so what waits for it does not go on within the caller.
        /// </summary>
        public void Cancel()
        {
            _ = this.cancellation.CancelAsync();
        }

        /// <summary>
        /// The contract's totals, or <see langword="null"/> if they could not be worked out.
        /// </summary>
        public QuoteTotals TotalsOf(QuoteContract contract)
        {
            return this.Failure == null ? this.replayedContracts[contract.InstrumentId].Totals : null;
        }

        /// <summary>
        /// Why the contract has no totals although the replay went well, or <see langword="null"/>.
        /// </summary>
        public string ErrorOf(QuoteContract contract)
        {
            return this.replayedContracts[contract.InstrumentId].Error;
        }

        private async Task ReplayWithRetriesAsync()
        {
            int attempts = 0;
            while(true)
            {
                using(DatabentoLiveClient client = this.createClient())
                {
                    try
                    {
                        await this.ReplayAsync(client).ConfigureAwait(false);
                        return;
                    }
                    catch(Exception ex)
                    {
                        ++attempts;
                        bool isRetried = LiveRetryPolicy.IsRetriable(ex) && client.LastSession?.EndedByError != true && attempts <= this.options.MaxReconnectAttempts;
                        if(!isRetried || this.cancellation.IsCancellationRequested)
                        {
                            this.Failure = ex;
                            return;
                        }
                    }
                }

                try
                {
                    await this.delayAsync(LiveRetryPolicy.DelayBeforeAttempt(this.options, attempts), this.cancellation.Token).ConfigureAwait(false);
                }
                catch(OperationCanceledException ex)
                {
                    this.Failure = ex;
                    return;
                }
            }
        }

        private async Task ReplayAsync(DatabentoLiveClient client)
        {
            DateTime start = DateTime.MaxValue;
            DateTime lastCut = DateTime.MinValue;
            foreach(ReplayedContract contract in this.replayedContracts.Values)
            {
                contract.Totals = this.createTotals(contract.MappedAt);
                contract.IsMapped = false;
                contract.Error = null;
                start = contract.Totals.EarliestReset < start ? contract.Totals.EarliestReset : start;
                lastCut = contract.Cut > lastCut ? contract.Cut : lastCut;
            }

            List<string> symbolErrors = new List<string>();
            string[] instrumentIds = this.replayedContracts.Keys.Select(instrumentId => instrumentId.ToString(CultureInfo.InvariantCulture)).ToArray();
            CancellationToken cancellationToken = this.cancellation.Token;
            await client.ConnectAsync(this.dataset, cancellationToken).ConfigureAwait(false);
            await client.SubscribeAsync(Schema.Ohlcv1Sec, SymbolTypes.InstrumentId, instrumentIds, new DateTimeOffset(start, TimeSpan.Zero), cancellationToken).ConfigureAwait(false);
            await client.StartAsync(cancellationToken).ConfigureAwait(false);
            await foreach(IRecord record in client.ReadAllAsync(cancellationToken).ConfigureAwait(false))
            {
                switch(record)
                {
                    case OhlcvRecordDbn bar:
                        if(this.replayedContracts.TryGetValue(bar.InstrumentId, out ReplayedContract contract) && bar.TsEventUtc < contract.Cut)
                        {
                            contract.Totals.Add(bar.TsEventUtc, bar.Open, bar.High, bar.Low, (long)bar.Volume);
                        }

                        break;

                    case SymbolMappingRecordDbn mapping:
                        if(this.replayedContracts.TryGetValue(mapping.InstrumentId, out ReplayedContract mappedContract))
                        {
                            mappedContract.IsMapped = true;
                        }

                        break;

                    // it comes after the bars of the interval that ends at its time, also while the market is closed
                    case SystemRecordDbn system when system.Code == LiveSystemCode.EndOfInterval && system.TsEventUtc >= lastCut:
                        this.GiveUpUnmapped(symbolErrors);
                        return;

                    case ErrorRecordDbn error when error.Code == LiveErrorCode.SymbolResolutionFailed:
                        symbolErrors.Add(error.Message);
                        break;
                }
            }
        }

        /// <summary>
        /// Leaves the contracts the gateway did not map without totals: it sent no bars of theirs, which must not pass for a day without trades.
        /// </summary>
        private void GiveUpUnmapped(List<string> symbolErrors)
        {
            foreach((uint instrumentId, ReplayedContract contract) in this.replayedContracts)
            {
                if(!contract.IsMapped)
                {
                    contract.Totals = null;
                    contract.Error = PendingSubscription.ErrorMessage(instrumentId.ToString(CultureInfo.InvariantCulture), symbolErrors);
                }
            }
        }

        private sealed class ReplayedContract
        {
            /// <summary>
            /// Makes a contract from what the replay needs of it.
            /// </summary>
            public ReplayedContract(DateTime mappedAt, DateTime cut)
            {
                this.MappedAt = mappedAt;
                this.Cut = cut;
            }

            /// <summary>
            /// Gets when the contract was mapped on the feed's main session.
            /// </summary>
            public DateTime MappedAt { get; }

            /// <summary>
            /// Gets the time the replayed bars count up to.
            /// </summary>
            public DateTime Cut { get; }

            /// <summary>
            /// Gets or sets the totals of the replayed bars, or <see langword="null"/> if the gateway did not know the contract.
            /// </summary>
            public QuoteTotals Totals { get; set; }

            /// <summary>
            /// Gets or sets whether the replay's own session has mapped the contract.
            /// </summary>
            public bool IsMapped { get; set; }

            /// <summary>
            /// Gets or sets why there are no totals, or <see langword="null"/>.
            /// </summary>
            public string Error { get; set; }
        }
    }
}
