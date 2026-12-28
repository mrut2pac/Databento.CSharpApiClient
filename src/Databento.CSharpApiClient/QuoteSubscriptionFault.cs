namespace Databento.CSharpApiClient
{
    /// <summary>
    /// What went wrong with a symbol of a <see cref="DatabentoLiveQuoteFeed"/> or a <see cref="DatabentoLiveQuoteStream"/>.
    /// </summary>
    public enum QuoteSubscriptionFault
    {
        /// <summary>
        /// The gateway no longer knows the symbol's contract after a reconnect. The symbol is subscribed no longer.
        /// </summary>
        SymbolNotResolved = 0,

        /// <summary>
        /// The totals could not be worked out. The quotes go on without them until the prices and the volume have both been reset.
        /// </summary>
        TotalsUnavailable = 1,
    }
}
