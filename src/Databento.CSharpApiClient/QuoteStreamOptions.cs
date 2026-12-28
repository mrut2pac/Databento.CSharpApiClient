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
    }
}
