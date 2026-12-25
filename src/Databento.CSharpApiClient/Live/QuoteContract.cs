using System;
using System.Collections.Generic;

using Databento.CSharpApiClient.DataModel;

namespace Databento.CSharpApiClient.Live
{
    /// <summary>A contract of a quote feed: its latest quote and its totals, shared by every symbol that is subscribed and is this contract. Times are in UTC.</summary>
    internal sealed class QuoteContract
    {
        // the live bars or trades that wait for the replay, or null once the totals have been worked out
        private List<TotalsUpdate> waitingUpdates;
        private QuoteTotals totals;

        public QuoteContract(uint instrumentId, string symbol, bool includeTotals)
        {
            this.InstrumentId = instrumentId;
            this.Symbol = symbol;
            this.BeginSession(includeTotals);
        }

        public uint InstrumentId { get; }

        /// <summary>Gets the contract's own symbol.</summary>
        public string Symbol { get; }

        /// <summary>Gets the subscribed symbols that are this contract. Without any it is idle, until it is unsubscribed or subscribed again.</summary>
        public List<QuoteSymbol> Subscribers { get; } = new List<QuoteSymbol>();

        /// <summary>Gets when the gateway acknowledged the contract's subscriptions on this session, or <see langword="null"/> before.</summary>
        public DateTime? AcknowledgedAt { get; private set; }

        /// <summary>Gets the time that parts the replayed bars, which start before it, from the live updates.</summary>
        public DateTime Cut { get; private set; }

        /// <summary>Gets or sets whether the contract waits for a replay to be started.</summary>
        public bool NeedsReplay { get; set; }

        /// <summary>Gets or sets whether the contract changed since its last quote was given.</summary>
        public bool IsChanged { get; set; }

        /// <summary>Gets or sets whether the contract is on the feed's list of changed ones.</summary>
        public bool IsListed { get; set; }

        public QuoteTotalsStatus TotalsStatus { get; private set; }

        private DateTime Time { get; set; }

        private bool HasQuote { get; set; }

        private double? Bid { get; set; }

        private long? BidSize { get; set; }

        private double? Ask { get; set; }

        private long? AskSize { get; set; }

        private double? Last { get; set; }

        private long? LastSize { get; set; }

        /// <summary>Forgets everything that came on a session, for a new one.</summary>
        public void BeginSession(bool includeTotals)
        {
            this.AcknowledgedAt = null;
            this.Cut = default;
            this.NeedsReplay = false;
            this.IsChanged = false;
            this.TotalsStatus = includeTotals ? QuoteTotalsStatus.Pending : QuoteTotalsStatus.NotRequested;
            this.waitingUpdates = includeTotals ? new List<TotalsUpdate>() : null;
            this.totals = null;
            this.Time = default;
            this.HasQuote = false;
            this.Bid = null;
            this.BidSize = null;
            this.Ask = null;
            this.AskSize = null;
            this.Last = null;
            this.LastSize = null;
        }

        /// <summary>Notes that the gateway sends the contract's records from now on, and sets the cut: the first whole second after, and one more to spare.</summary>
        public void Acknowledge(DateTime acknowledgedAt)
        {
            this.AcknowledgedAt = acknowledgedAt;
            this.Cut = acknowledgedAt.AddTicks(-(acknowledgedAt.Ticks % TimeSpan.TicksPerSecond)).AddSeconds(2);
            this.NeedsReplay = this.TotalsStatus == QuoteTotalsStatus.Pending;
            if(this.Time < acknowledgedAt && !this.HasQuote)
            {
                this.Time = acknowledgedAt;
            }
        }

        public void SetBook(DateTime time, double bid, uint bidSize, double ask, uint askSize)
        {
            this.HasQuote = true;
            this.IsChanged = true;
            this.Bid = UndefinedValues.Price(bid);
            this.BidSize = this.Bid.HasValue ? bidSize : null;
            this.Ask = UndefinedValues.Price(ask);
            this.AskSize = this.Ask.HasValue ? askSize : null;
            this.MoveTo(time);
        }

        public void SetLast(double price, uint size)
        {
            this.Last = UndefinedValues.Price(price);
            this.LastSize = this.Last.HasValue ? size : null;
        }

        /// <summary>Adds a live bar, or a trade as a bar of one price, to the totals, or keeps it until they are worked out.</summary>
        public void AddToTotals(DateTime time, double open, double high, double low, long volume)
        {
            // the replay has it, however late this session's record is read
            if(time < this.Cut)
            {
                return;
            }

            if(this.waitingUpdates != null)
            {
                this.waitingUpdates.Add(new TotalsUpdate(time, open, high, low, volume));
            }
            else if(this.totals != null)
            {
                this.totals.Add(time, open, high, low, volume);
                this.IsChanged = true;
                this.UpdateTotalsStatus();
            }
        }

        /// <summary>Takes the totals up to the cut, or those that failed and are empty, and adds the live updates that waited.</summary>
        public void SetTotals(QuoteTotals replayedTotals)
        {
            this.totals = replayedTotals;
            foreach(TotalsUpdate update in this.waitingUpdates)
            {
                if(update.Time >= this.Cut)
                {
                    replayedTotals.Add(update.Time, update.Open, update.High, update.Low, update.Volume);
                }
            }

            this.waitingUpdates = null;
            replayedTotals.AdvanceTo(this.Time);
            this.UpdateTotalsStatus();
        }

        /// <summary>The contract as it is now, for one of its symbols.</summary>
        public Quote ToQuote(QuoteSymbol subscriber)
        {
            bool hasTotals = this.TotalsStatus == QuoteTotalsStatus.Ready;
            return new Quote
            {
                RequestedSymbol = subscriber.RequestedSymbol,
                Symbol = this.Symbol,
                InstrumentId = this.InstrumentId,
                Time = new DateTimeOffset(this.Time, TimeSpan.Zero),
                HasQuote = this.HasQuote,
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
            this.TotalsStatus = this.totals.IsComplete ? QuoteTotalsStatus.Ready : QuoteTotalsStatus.Unavailable;
        }

        /// <summary>A live bar or trade.</summary>
        private readonly record struct TotalsUpdate(DateTime Time, double Open, double High, double Low, long Volume);
    }
}
