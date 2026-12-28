using System;
using System.Collections.Concurrent;

namespace Databento.CSharpApiClient.Live
{
    /// <summary>
    /// The latest quote of each symbol, which any thread may read while the loop replaces it.
    /// </summary>
    internal sealed class LatestQuotes : IQuoteReceiver
    {
        private readonly ConcurrentDictionary<string, Quote> quotes = new ConcurrentDictionary<string, Quote>(StringComparer.Ordinal);

        /// <summary>
        /// Gives a symbol's latest quote, if it is subscribed.
        /// </summary>
        public bool TryGet(string sentSymbol, out Quote quote)
        {
            return this.quotes.TryGetValue(sentSymbol, out quote);
        }

        /// <inheritdoc/>
        public void Publish(string sentSymbol, Quote quote)
        {
            this.quotes[sentSymbol] = quote;
        }

        /// <inheritdoc/>
        public void Refresh(string sentSymbol, Quote quote)
        {
            this.quotes[sentSymbol] = quote;
        }

        /// <inheritdoc/>
        public void Remove(string sentSymbol)
        {
            this.quotes.TryRemove(sentSymbol, out _);
        }

        /// <inheritdoc/>
        public void Begin()
        {
        }

        /// <inheritdoc/>
        public void End(Exception failure)
        {
            // the last quotes stay during an outage
        }
    }
}
