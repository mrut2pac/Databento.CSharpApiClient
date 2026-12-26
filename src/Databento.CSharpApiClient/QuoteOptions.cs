namespace Databento.CSharpApiClient
{
    /// <summary>What quotes a <see cref="DatabentoLiveQuoteFeed"/> gives, for every symbol of it.</summary>
    public sealed class QuoteOptions
    {
        /// <summary>Gets or sets how often a symbol's quote comes. Default: <see cref="QuoteGranularity.OneSecond"/>.</summary>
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
        /// Gets or sets whether a symbol's quotes are held back while its totals are <see cref="QuoteTotalsStatus.Pending"/>, after subscribing and after a reconnect. Default: <see
        /// langword="false"/>. The first quote given is then the latest. Should the totals turn out <see cref="QuoteTotalsStatus.Unavailable"/>, the quotes start without them.
        /// </summary>
        public bool WaitForTotals { get; set; }

        /// <summary>
        /// Gets or sets whether <see cref="QuoteGranularity.EveryChange"/> gives one quote, the latest, for the changes of a symbol that have already arrived. Default: <see langword="true"/>, so a
        /// caller slower than the market falls no further behind. The totals count every trade either way. With <see langword="false"/> there is a quote for each change, and keeping up is the
        /// caller's part.
        /// </summary>
        public bool CombineChanges { get; set; } = true;

        /// <summary>Copies the options, so the caller's later changes do not reach the feed.</summary>
        internal QuoteOptions Clone()
        {
            return (QuoteOptions)this.MemberwiseClone();
        }
    }
}
