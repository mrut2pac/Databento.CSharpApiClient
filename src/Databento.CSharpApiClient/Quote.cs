using System;

namespace Databento.CSharpApiClient
{
    /// <summary>
    /// A contract's best bid and ask, last trade and totals at a moment, as <see cref="DatabentoLiveQuoteFeed"/> and <see cref="DatabentoLiveQuoteStream"/> give them. It never changes: every
    /// update makes a new one.
    /// </summary>
    public sealed class Quote
    {
        /// <summary>
        /// Gets the symbol as it was subscribed, such as <c>ES.v.0</c>.
        /// </summary>
        public string RequestedSymbol { get; init; }

        /// <summary>
        /// Gets the contract's own symbol, such as <c>ESH7</c>.
        /// </summary>
        public string Symbol { get; init; }

        /// <summary>
        /// Gets the contract's instrument ID.
        /// </summary>
        public uint InstrumentId { get; init; }

        /// <summary>
        /// Gets when the gateway received the contract's last update (<c>ts_recv</c>), or mapped the subscribed symbol to the contract while there was none. A quote given again by
        /// <see cref="QuoteStreamOptions.RepeatUnchangedQuotes"/> has the end of the second in which nothing changed.
        /// </summary>
        public DateTimeOffset Time { get; init; }

        /// <summary>
        /// Gets whether there is a bid, an ask or a last trade; one is enough, since a contract can have a bid and no ask. <see langword="false"/> normally means that none has come since the contract
        /// was subscribed or the feed reconnected, as when the market is closed.
        /// </summary>
        public bool HasQuote => this.Bid.HasValue || this.Ask.HasValue || this.Last.HasValue;

        /// <summary>
        /// Gets the best bid, or <see langword="null"/> when there is none.
        /// </summary>
        public double? Bid { get; init; }

        /// <summary>
        /// Gets the size at the best bid, or <see langword="null"/> when there is none.
        /// </summary>
        public long? BidSize { get; init; }

        /// <summary>
        /// Gets the best ask, or <see langword="null"/> when there is none.
        /// </summary>
        public double? Ask { get; init; }

        /// <summary>
        /// Gets the size at the best ask, or <see langword="null"/> when there is none.
        /// </summary>
        public long? AskSize { get; init; }

        /// <summary>
        /// Gets the last trade's price, or <see langword="null"/> while none is known.
        /// </summary>
        public double? Last { get; init; }

        /// <summary>
        /// Gets the last trade's size, or <see langword="null"/> while none is known.
        /// </summary>
        public long? LastSize { get; init; }

        /// <summary>
        /// Gets whether the totals are complete. Unless they are <see cref="QuoteTotalsStatus.Ready"/>, all of them are <see langword="null"/>.
        /// </summary>
        public QuoteTotalsStatus TotalsStatus { get; init; }

        /// <summary>
        /// Gets the reset <see cref="Open"/>, <see cref="High"/> and <see cref="Low"/> count from.
        /// </summary>
        public DateTimeOffset? PriceTotalsSince { get; init; }

        /// <summary>
        /// Gets the first trade's price since the reset, or <see langword="null"/> without a trade.
        /// </summary>
        public double? Open { get; init; }

        /// <summary>
        /// Gets the highest trade's price since the reset, or <see langword="null"/> without a trade.
        /// </summary>
        public double? High { get; init; }

        /// <summary>
        /// Gets the lowest trade's price since the reset, or <see langword="null"/> without a trade.
        /// </summary>
        public double? Low { get; init; }

        /// <summary>
        /// Gets the reset <see cref="Volume"/> counts from.
        /// </summary>
        public DateTimeOffset? VolumeSince { get; init; }

        /// <summary>
        /// Gets the volume traded since the reset, 0 without a trade.
        /// </summary>
        public long? Volume { get; init; }
    }
}
