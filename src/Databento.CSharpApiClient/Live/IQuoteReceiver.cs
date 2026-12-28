using System;

namespace Databento.CSharpApiClient.Live
{
    /// <summary>
    /// What <see cref="QuoteLoop"/> gives its quotes to. The loop calls it from one thread at a time, and it must not wait for the caller of the feed.
    /// </summary>
    internal interface IQuoteReceiver
    {
        /// <summary>
        /// Takes a symbol's new quote.
        /// </summary>
        /// <param name="sentSymbol">Symbol as it was sent to the gateway</param>
        /// <param name="quote">The quote</param>
        void Publish(string sentSymbol, Quote quote);

        /// <summary>
        /// Takes a symbol's quote with totals newer than those of the last one, which is no quote of its own.
        /// </summary>
        /// <param name="sentSymbol">Symbol as it was sent to the gateway</param>
        /// <param name="quote">The quote</param>
        void Refresh(string sentSymbol, Quote quote);

        /// <summary>
        /// Forgets a symbol that is subscribed no longer.
        /// </summary>
        /// <param name="sentSymbol">Symbol as it was sent to the gateway</param>
        void Remove(string sentSymbol);

        /// <summary>
        /// Notes that there is a session, from which quotes come.
        /// </summary>
        void Begin();

        /// <summary>
        /// Notes that there is no session any more, and none on its way.
        /// </summary>
        /// <param name="failure">What ended it</param>
        void End(Exception failure);
    }
}
