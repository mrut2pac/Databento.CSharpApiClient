namespace Databento.CSharpApiClient
{
    /// <summary>
    /// What quotes a <see cref="DatabentoLiveQuoteFeed"/> or a <see cref="DatabentoLiveQuoteStream"/> gives, for every symbol of it.
    /// </summary>
    public class QuoteOptions
    {
        /// <summary>
        /// Gets or sets how often a symbol's quote comes. Default: <see cref="QuoteGranularity.OneSecond"/>.
        /// </summary>
        public QuoteGranularity Granularity { get; set; } = QuoteGranularity.OneSecond;

        /// <summary>
        /// Gets or sets whether quotes have the open, high, low and volume since their last reset. Default: <see langword="true"/>. A symbol's totals are then worked out from a replay on a second,
        /// short session, so for a few seconds after subscribing they are <see cref="QuoteTotalsStatus.Pending"/>.
        /// </summary>
        public bool IncludeTotals { get; set; } = true;

        /// <summary>
        /// Gets or sets when the totals start again from nothing. Default: <see langword="null"/>, which takes the dataset's own of the ready-made ones in <see
        /// cref="Databento.CSharpApiClient.TotalsResets"/>.
        /// </summary>
        public ITotalsResets TotalsResets { get; set; }

        /// <summary>
        /// Copies the options, so the caller's later changes do not reach the feed.
        /// </summary>
        internal QuoteOptions Clone()
        {
            return (QuoteOptions)this.MemberwiseClone();
        }
    }
}
