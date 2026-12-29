using System;
using System.Collections.Generic;

using Databento.CSharpApiClient.DataModel;

namespace Databento.CSharpApiClient.Live
{
    /// <summary>
    /// A contract of a quote feed: its latest quote and its totals, shared by every symbol that is subscribed and is this contract. Times are in UTC.
    /// </summary>
    internal sealed class QuoteContract
    {
        // the live updates from the cut on, with the replayed ones once the replay is done
        private QuoteTotals totals;

        /// <summary>
        /// Makes a contract without a quote, whose totals, if they are wanted, are pending.
        /// </summary>
        public QuoteContract(uint instrumentId, string symbol, bool includeTotals)
        {
            this.InstrumentId = instrumentId;
            this.Symbol = symbol;
            this.BeginSession(includeTotals);
        }

        /// <summary>
        /// Gets the contract's instrument ID, which its records have.
        /// </summary>
        public uint InstrumentId { get; }

        /// <summary>
        /// Gets the contract's own symbol.
        /// </summary>
        public string Symbol { get; }

        /// <summary>
        /// Gets the subscribed symbols that are this contract. Without any it is unsubscribed.
        /// </summary>
        public List<QuoteSymbol> Subscribers { get; } = new List<QuoteSymbol>();

        /// <summary>
        /// Gets the time of the last mapping record of the contract's subscriptions on this session, or <see langword="null"/> before.
        /// </summary>
        public DateTime? MappedAt { get; private set; }

        /// <summary>
        /// Gets the time that parts the replayed bars, which start before it, from the live updates.
        /// </summary>
        public DateTime Cut { get; private set; }

        /// <summary>
        /// Gets or sets whether the contract waits for a replay to be started.
        /// </summary>
        public bool NeedsReplay { get; set; }

        /// <summary>
        /// Gets whether the totals are wanted and complete.
        /// </summary>
        public QuoteTotalsStatus TotalsStatus { get; private set; }

        private DateTime Time { get; set; }

        private double? Bid { get; set; }

        private long? BidSize { get; set; }

        private double? Ask { get; set; }

        private long? AskSize { get; set; }

        private double? Last { get; set; }

        private long? LastSize { get; set; }

        /// <summary>
        /// Forgets everything that came on a session, for a new one.
        /// </summary>
        public void BeginSession(bool includeTotals)
        {
            this.MappedAt = null;
            this.Cut = default;
            this.NeedsReplay = false;
            this.TotalsStatus = includeTotals ? QuoteTotalsStatus.Pending : QuoteTotalsStatus.NotRequested;
            this.totals = null;
            this.Time = default;
            this.Bid = null;
            this.BidSize = null;
            this.Ask = null;
            this.AskSize = null;
            this.Last = null;
            this.LastSize = null;
        }

        /// <summary>
        /// Notes that the gateway sends the contract's records from now on, and sets the cut: the first whole second after, and one more to spare. The live totals count from it.
        /// </summary>
        public void BeginRecords(DateTime mappedAt, Func<DateTime, QuoteTotals> createTotals)
        {
            this.MappedAt = mappedAt;
            this.Cut = mappedAt.AddTicks(-(mappedAt.Ticks % TimeSpan.TicksPerSecond)).AddSeconds(2);
            this.NeedsReplay = this.TotalsStatus == QuoteTotalsStatus.Pending;
            this.totals = this.NeedsReplay ? createTotals(this.Cut) : null;

            // a quote can come before the last mapping record
            if(this.Time == default)
            {
                this.Time = mappedAt;
            }
        }

        /// <summary>
        /// Takes the best bid and ask as of a time, up to which it moves the contract and its totals. A side without a price is none.
        /// </summary>
        public void SetBook(DateTime time, double bid, uint bidSize, double ask, uint askSize)
        {
            this.Bid = UndefinedValues.Price(bid);
            this.BidSize = this.Bid.HasValue ? bidSize : null;
            this.Ask = UndefinedValues.Price(ask);
            this.AskSize = this.Ask.HasValue ? askSize : null;
            this.MoveTo(time);
        }

        /// <summary>
        /// Moves the contract and its totals to a time up to which nothing of it changed, if a heartbeat is due then: its quote is at least that old, and is not an empty one.
        /// </summary>
        public bool TryBeginHeartbeat(DateTime time, TimeSpan heartbeatInterval)
        {
            if(time - this.Time < heartbeatInterval || !(this.Bid.HasValue || this.Ask.HasValue || this.Last.HasValue))
            {
                return false;
            }

            this.MoveTo(time);
            return true;
        }

        /// <summary>
        /// Takes the last trade, for the quote only: <see cref="AddToTotals"/> counts it.
        /// </summary>
        public void SetLast(double price, uint size)
        {
            this.Last = UndefinedValues.Price(price);
            this.LastSize = this.Last.HasValue ? size : null;
        }

        /// <summary>
        /// Adds a live bar, or a trade as a bar of one price, to the totals, and says whether that changed what the quotes show.
        /// </summary>
        public bool AddToTotals(DateTime time, double open, double high, double low, long volume)
        {
            // the replay has what is before the cut, however late this session's record is read
            if(this.totals == null || time < this.Cut)
            {
                return false;
            }

            this.totals.Add(time, open, high, low, volume);
            this.UpdateTotalsStatus();
            return this.TotalsStatus != QuoteTotalsStatus.Pending;
        }

        /// <summary>
        /// Joins the replayed totals, which end at the cut, with the live ones. Without any, as after a failed replay, the live ones are complete only from the next reset on.
        /// </summary>
        public void EndReplay(QuoteTotals replayedTotals)
        {
            if(replayedTotals != null)
            {
                this.totals.AddEarlier(replayedTotals);
            }

            this.TotalsStatus = QuoteTotalsStatus.Unavailable;
            this.UpdateTotalsStatus();
        }

        /// <summary>
        /// The contract as it is now, for one of its symbols.
        /// </summary>
        public Quote ToQuote(QuoteSymbol subscriber, bool isHeartbeat = false)
        {
            bool hasTotals = this.TotalsStatus == QuoteTotalsStatus.Ready;
            return new Quote
            {
                RequestedSymbol = subscriber.RequestedSymbol,
                Symbol = this.Symbol,
                InstrumentId = this.InstrumentId,
                Time = new DateTimeOffset(this.Time, TimeSpan.Zero),
                IsHeartbeat = isHeartbeat,
                Bid = this.Bid,
                BidSize = this.BidSize,
                Ask = this.Ask,
                AskSize = this.AskSize,
                Last = this.Last,
                LastSize = this.LastSize,
                TotalsStatus = this.TotalsStatus,
                PriceTotalsSince = hasTotals ? new DateTimeOffset(this.totals.PriceTotalsSince, TimeSpan.Zero) : null,
                Open = hasTotals ? this.totals.Open : null,
                High = hasTotals ? this.totals.High : null,
                Low = hasTotals ? this.totals.Low : null,
                VolumeSince = hasTotals ? new DateTimeOffset(this.totals.VolumeSince, TimeSpan.Zero) : null,
                Volume = hasTotals ? this.totals.Volume : null,
            };
        }

        private void MoveTo(DateTime time)
        {
            this.Time = time;
            if(this.totals != null)
            {
                this.totals.AdvanceTo(time);
                this.UpdateTotalsStatus();
            }
        }

        private void UpdateTotalsStatus()
        {
            // while the replay runs they stay pending
            if(this.TotalsStatus != QuoteTotalsStatus.Pending)
            {
                this.TotalsStatus = this.totals.IsComplete ? QuoteTotalsStatus.Ready : QuoteTotalsStatus.Unavailable;
            }
        }
    }
}
