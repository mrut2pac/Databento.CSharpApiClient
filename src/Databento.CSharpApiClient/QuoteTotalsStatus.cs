namespace Databento.CSharpApiClient
{
    /// <summary>
    /// Whether a <see cref="Quote"/> has its totals: the open, high, low and volume since their last reset.
    /// </summary>
    public enum QuoteTotalsStatus
    {
        /// <summary>
        /// The feed was made without totals (<see cref="QuoteOptions.IncludeTotals"/>).
        /// </summary>
        NotRequested = 0,

        /// <summary>
        /// The totals are being worked out, after subscribing or a reconnect, and are <see langword="null"/> until then.
        /// </summary>
        Pending = 1,

        /// <summary>
        /// The totals are complete.
        /// </summary>
        Ready = 2,

        /// <summary>
        /// The totals could not be worked out, which <see cref="DatabentoLiveQuoteSource.SubscriptionFaulted"/> told of. They are <see langword="null"/> until the prices and the volume have both been
        /// reset.
        /// </summary>
        Unavailable = 3,
    }
}
