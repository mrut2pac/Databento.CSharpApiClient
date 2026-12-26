namespace Databento.CSharpApiClient
{
    /// <summary>How often <see cref="DatabentoLiveQuoteFeed"/> gives a symbol's quote.</summary>
    public enum QuoteGranularity
    {
        /// <summary>For every second in which something changed, from the <c>bbo-1s</c> and <c>ohlcv-1s</c> schemas: one quote, or two when the bid and ask and the totals both changed.</summary>
        OneSecond = 0,

        /// <summary>
        /// On every trade, from the <c>tbbo</c> schema. The bid and ask are those just before the trade and stay so until the next one, so for a quiet contract they may be old.
        /// </summary>
        EveryTrade = 1,

        /// <summary>
        /// On every trade and every change of the best bid and ask or their sizes, from the <c>mbp-1</c> schema. Changes that wait to be read are combined, unless
        /// <see cref="QuoteOptions.CombineChanges"/> is off.
        /// </summary>
        EveryChange = 2,
    }
}
