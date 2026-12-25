namespace Databento.CSharpApiClient.Live
{
    /// <summary>A symbol subscribed to a quote feed.</summary>
    internal sealed class QuoteSymbol
    {
        /// <summary>Gets the symbol as the caller gave it.</summary>
        public string RequestedSymbol { get; init; }

        /// <summary>Gets the symbol as it is sent to the gateway, whose mapping record names it.</summary>
        public string SentSymbol { get; init; }

        /// <summary>Gets the symbology of <see cref="SentSymbol"/>: a contract's own symbol or a continuous one.</summary>
        public string STypeIn { get; init; }

        /// <summary>Gets or sets the contract, or <see langword="null"/> until the gateway's mapping record was read.</summary>
        public QuoteContract Contract { get; set; }

        /// <summary>Gets or sets the subscription the symbol was sent with, while its contract is not known.</summary>
        public QuoteSubscription Subscription { get; set; }

        /// <summary>
        /// Gets or sets whether the caller still wants the symbol. One unsubscribed before its contract is known is kept until then, since the gateway takes off a continuous symbol only by its
        /// contract.
        /// </summary>
        public bool IsWanted { get; set; } = true;
    }
}
