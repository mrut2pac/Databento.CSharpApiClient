using System;

namespace Databento.CSharpApiClient
{
    /// <summary>
    /// What quotes a <see cref="DatabentoLiveQuoteStream"/> gives, for every symbol of it, and how many wait for its reader.
    /// </summary>
    public sealed class QuoteStreamOptions : QuoteOptions
    {
        /// <summary>
        /// Gets or sets the most quotes of one symbol that wait for a caller who does not keep up, or <see langword="null"/> for no limit. Default: 1,000. A symbol that has that many loses its oldest
        /// for each new one (<see cref="DatabentoLiveQuoteStream.DroppedQuoteCount"/>), and never another symbol's; with 1 the caller always gets the latest. The totals count every trade either way.
        /// </summary>
        public int? MaxQueuedQuotesPerSymbol { get; set; } = 1000;

        /// <summary>
        /// Gets or sets whether a symbol's quotes are held back while its totals are <see cref="QuoteTotalsStatus.Pending"/>, after subscribing and after a reconnect. Default: <see
        /// langword="false"/>. The first quote given is then the latest. Should the totals turn out <see cref="QuoteTotalsStatus.Unavailable"/>, the quotes start without them.
        /// </summary>
        public bool WaitForTotals { get; set; }

        /// <summary>
        /// Gets or sets how long a symbol may go without a quote before the stream gives its last one again as a heartbeat (<see cref="Quote.IsHeartbeat"/>), and between two of them, or <see
        /// langword="null"/> for none. Default: <see langword="null"/>. It tells a contract that does not change from a problem: none comes while the connection is down, nor before a symbol's first
        /// quote on a new one. A heartbeat comes about a second after it is due, once that second is known to be over. The interval is at least a second, and needs
        /// <see cref="QuoteGranularity.OneSecond"/>.
        /// </summary>
        public TimeSpan? QuoteHeartbeatInterval { get; set; }
    }
}
