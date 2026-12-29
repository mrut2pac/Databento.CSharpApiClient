namespace Databento.CSharpApiClient
{
    /// <summary>
    /// How often a <see cref="DatabentoLiveQuoteFeed"/> or a <see cref="DatabentoLiveQuoteStream"/> has a new quote of a symbol.
    /// </summary>
    public enum QuoteGranularity
    {
        /// <summary>
        /// At most every second, with each record of the <c>bbo-1s</c> schema. The totals come from <c>ohlcv-1s</c>, whose bars give no quote of their own, so a quote's totals may be a second behind.
        /// A second without a change has no record, and gives no quote; <see cref="QuoteStreamOptions.QuoteHeartbeatInterval"/> has a quiet contract's last one given again.
        /// </summary>
        OneSecond = 0,

        /// <summary>
        /// On every trade, from the <c>tbbo</c> schema. The bid and ask are those just before the trade and stay so until the next one, so for a quiet contract they may be old.
        /// </summary>
        EveryTrade = 1,

        /// <summary>
        /// On every trade and every change of the best bid and ask or their sizes, from the <c>mbp-1</c> schema.
        /// </summary>
        EveryChange = 2,
    }
}
