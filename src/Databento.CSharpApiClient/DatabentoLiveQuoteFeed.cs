using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

using Databento.CSharpApiClient.Live;

namespace Databento.CSharpApiClient
{
    /// <summary>
    /// Keeps the latest quote of each subscribed contract, from Databento's Live API: the best bid and ask and the last trade, with the open, high, low and volume of its day so far. Call
    /// <see cref="DatabentoLiveQuoteSource.ConnectAsync"/>, <see cref="DatabentoLiveQuoteSource.SubscribeQuotesAsync"/> at any time and as often as needed, and <see cref="GetQuote"/> whenever a price is
    /// needed. Callers who act on every quote use <see cref="DatabentoLiveQuoteStream"/>.
    /// </summary>
    public sealed class DatabentoLiveQuoteFeed : DatabentoLiveQuoteSource
    {
        private readonly LatestQuotes latestQuotes;

        /// <summary>
        /// Initializes a feed with the given options, which are checked and copied here, so later changes to them do not reach it; it connects only when
        /// <see cref="DatabentoLiveQuoteSource.ConnectAsync"/> is called.
        /// </summary>
        /// <param name="options">
        /// Authentication, gateway and connection settings. The feed uses neither <see cref="DatabentoLiveOptions.ReconnectReplay"/> nor <see cref="DatabentoLiveOptions.ReconnectSnapshot"/>, which
        /// are about records, and with <see cref="QuoteGranularity.EveryChange"/> it sets <see cref="DatabentoLiveOptions.SlowReaderBehavior"/> to <see cref="SlowReaderBehavior.Warn"/> itself, since
        /// a trade the gateway skipped would be missing in the volume.
        /// </param>
        /// <param name="quoteOptions">What the quotes are to have, for every symbol of the feed. What <see cref="QuoteStreamOptions"/> adds has no effect here.</param>
        /// <exception cref="ArgumentNullException"><paramref name="options"/> or <paramref name="quoteOptions"/> is <see langword="null"/>.</exception>
        /// <exception cref="ArgumentException">The options are not ones <see cref="DatabentoLiveClient(DatabentoLiveOptions)"/> takes.</exception>
        /// <exception cref="ArgumentOutOfRangeException">A setting is out of its range, or <see cref="QuoteOptions.Granularity"/> is not a <see cref="QuoteGranularity"/>.</exception>
        public DatabentoLiveQuoteFeed(DatabentoLiveOptions options, QuoteOptions quoteOptions)
            : this(options, quoteOptions, openConnection: null)
        {
        }

        /// <summary>
        /// Initializes a feed whose sessions open their connection with <paramref name="openConnection"/>, which the tests give fake gateways' streams.
        /// </summary>
        internal DatabentoLiveQuoteFeed(DatabentoLiveOptions options, QuoteOptions quoteOptions, Func<string, int, CancellationToken, Task<Stream>> openConnection)
            : this(options, quoteOptions, openConnection, new LatestQuotes())
        {
        }

        private DatabentoLiveQuoteFeed(
            DatabentoLiveOptions options,
            QuoteOptions quoteOptions,
            Func<string, int, CancellationToken, Task<Stream>> openConnection,
            LatestQuotes latestQuotes)
            : base(options, quoteOptions, waitForTotals: false, repeatUnchangedQuotes: false, latestQuotes, openConnection)
        {
            this.latestQuotes = latestQuotes;
        }

        /// <summary>
        /// Gives a symbol's latest quote, without waiting. During an outage that is the last one from before, as <see cref="DatabentoLiveQuoteSource.ConnectionStatus"/> tells. Once the feed has
        /// reconnected it starts anew, without a bid, ask and last trade until the first comes (<see cref="Quote.HasQuote"/>).
        /// </summary>
        /// <param name="symbol">Symbol, as it was subscribed.</param>
        /// <exception cref="ArgumentException">The symbol is not one contract's.</exception>
        /// <exception cref="InvalidOperationException">The symbol is not subscribed.</exception>
        /// <exception cref="ObjectDisposedException">The feed was disposed.</exception>
        public Quote GetQuote(string symbol)
        {
            ObjectDisposedException.ThrowIf(this.Loop.IsDisposed, this);
            ArgumentNullException.ThrowIfNull(symbol);
            if(this.latestQuotes.TryGet(symbol, out Quote quote) || this.latestQuotes.TryGet(QuoteSymbol.Parse(symbol).SentSymbol, out quote))
            {
                return quote;
            }

            throw new InvalidOperationException(symbol + " is not subscribed.");
        }
    }
}
