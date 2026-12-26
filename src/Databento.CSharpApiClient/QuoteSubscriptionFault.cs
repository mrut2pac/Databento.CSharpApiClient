namespace Databento.CSharpApiClient
{
    /// <summary>What went wrong with a symbol of a <see cref="DatabentoLiveQuoteFeed"/>.</summary>
    public enum QuoteSubscriptionFault
    {
        /// <summary>The gateway does not know the symbol. It is subscribed no longer.</summary>
        SymbolNotResolved = 0,

        /// <summary>The totals could not be worked out. The quotes go on without them until the prices and the volume have both been reset.</summary>
        TotalsUnavailable = 1,
    }
}
