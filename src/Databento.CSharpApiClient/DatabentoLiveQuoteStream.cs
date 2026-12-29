using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;

using Databento.CSharpApiClient.Exceptions;
using Databento.CSharpApiClient.Live;

namespace Databento.CSharpApiClient
{
    /// <summary>
    /// A stream of quotes from Databento's Live API: the best bid and ask and the last trade of each subscribed contract, with the open, high, low and volume of its day so far. Call
    /// <see cref="DatabentoLiveQuoteSource.ConnectAsync"/>, <see cref="DatabentoLiveQuoteSource.SubscribeQuotesAsync"/> at any time and as often as needed, and read with <see cref="ReadQuotesAsync"/>.
    /// Callers who only want the latest quote use <see cref="DatabentoLiveQuoteFeed"/>.
    /// </summary>
    public sealed class DatabentoLiveQuoteStream : DatabentoLiveQuoteSource
    {
        private readonly QuoteQueues quoteQueues;
        private int readerCount;

        /// <summary>
        /// Initializes a stream with the given options, which are checked and copied here, so later changes to them do not reach it; it connects only when
        /// <see cref="DatabentoLiveQuoteSource.ConnectAsync"/> is called.
        /// </summary>
        /// <param name="options">
        /// Authentication, gateway and connection settings. The stream uses neither <see cref="DatabentoLiveOptions.ReconnectReplay"/> nor <see cref="DatabentoLiveOptions.ReconnectSnapshot"/>, which
        /// are about records, and with <see cref="QuoteGranularity.EveryChange"/> or <see cref="QuoteStreamOptions.QuoteHeartbeatInterval"/> it sets <see
        /// cref="DatabentoLiveOptions.SlowReaderBehavior"/> to <see cref="SlowReaderBehavior.Warn"/> itself, since a trade the gateway skipped would be missing in the volume, and a contract whose
        /// quote it skipped would be taken for unchanged.
        /// </param>
        /// <param name="quoteOptions">What the quotes are to have, for every symbol of the stream, and how many wait for the reader.</param>
        /// <exception cref="ArgumentNullException"><paramref name="options"/> or <paramref name="quoteOptions"/> is <see langword="null"/>.</exception>
        /// <exception cref="ArgumentException">
        /// The options are not ones <see cref="DatabentoLiveClient(DatabentoLiveOptions)"/> takes, or <see cref="QuoteStreamOptions.WaitForTotals"/> is set without
        /// <see cref="QuoteOptions.IncludeTotals"/>, or <see cref="QuoteStreamOptions.QuoteHeartbeatInterval"/> with another granularity than <see cref="QuoteGranularity.OneSecond"/>.
        /// </exception>
        /// <exception cref="ArgumentOutOfRangeException">
        /// A setting is out of its range, <see cref="QuoteOptions.Granularity"/> is not a <see cref="QuoteGranularity"/>, <see cref="QuoteStreamOptions.MaxQueuedQuotesPerSymbol"/> is less than 1, or
        /// <see cref="QuoteStreamOptions.QuoteHeartbeatInterval"/> is less than a second.
        /// </exception>
        public DatabentoLiveQuoteStream(DatabentoLiveOptions options, QuoteStreamOptions quoteOptions)
            : this(options, quoteOptions, openConnection: null)
        {
        }

        /// <summary>
        /// Initializes a stream whose sessions open their connection with <paramref name="openConnection"/>, which the tests give fake gateways' streams.
        /// </summary>
        internal DatabentoLiveQuoteStream(DatabentoLiveOptions options, QuoteStreamOptions quoteOptions, Func<string, int, CancellationToken, Task<Stream>> openConnection)
            : this(options, CheckedOptions(quoteOptions), openConnection, new QuoteQueues(quoteOptions.MaxQueuedQuotesPerSymbol))
        {
        }

        private DatabentoLiveQuoteStream(
            DatabentoLiveOptions options,
            QuoteStreamOptions quoteOptions,
            Func<string, int, CancellationToken, Task<Stream>> openConnection,
            QuoteQueues quoteQueues)
            : base(options, quoteOptions, quoteOptions.WaitForTotals, quoteOptions.QuoteHeartbeatInterval, quoteQueues, openConnection)
        {
            this.quoteQueues = quoteQueues;
        }

        /// <summary>
        /// Gets how many quotes were dropped because the caller did not keep up: a symbol with <see cref="QuoteStreamOptions.MaxQueuedQuotesPerSymbol"/> quotes waiting loses its oldest for each new one.
        /// The totals of the later quotes count every trade all the same.
        /// </summary>
        public long DroppedQuoteCount => this.quoteQueues.DroppedCount;

        /// <summary>
        /// Reads the quotes of every subscribed symbol, in the order they came. Quotes wait for the caller from the subscription on, also between two reads. The stream does not end by itself: it ends by
        /// the caller stopping or canceling, after which it can be read again and goes on, or by the connection being lost, once the quotes from before were read; after
        /// <see cref="DatabentoLiveQuoteSource.ReconnectAsync"/> it can be read again. With <see cref="DatabentoLiveOptions.AutoReconnect"/> a lost connection does not end it, unless the reconnecting is
        /// given up.
        /// </summary>
        /// <param name="cancellationToken">Cancels the wait for the next quote; the session goes on.</param>
        /// <exception cref="InvalidOperationException">The stream has not connected yet, or its quotes are being read already.</exception>
        /// <exception cref="DatabentoLiveException">
        /// Thrown while reading: the connection was lost, or the license does not cover the schemas. With <see cref="DatabentoLiveOptions.AutoReconnect"/>, a failure not worth reconnecting after, or
        /// the last attempt's.
        /// </exception>
        /// <exception cref="InvalidOperationException">
        /// Thrown while reading: the caller's <see cref="QuoteOptions.TotalsResets"/> has no reset in the last 7 days any more, or one that is not at a whole second. It ends the session.
        /// </exception>
        /// <exception cref="InvalidDataException">Thrown while reading: the gateway sent a record the client cannot read. It ends the session.</exception>
        /// <exception cref="TimeoutException">Thrown while reading: the last attempt to reconnect took longer than its timeout.</exception>
        /// <exception cref="ObjectDisposedException">The stream was disposed, before or while reading.</exception>
        public IAsyncEnumerable<Quote> ReadQuotesAsync(CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(this.Loop.IsDisposed, this);
            if(this.Dataset == null)
            {
                throw new InvalidOperationException("Connect the stream first.");
            }

            if(Volatile.Read(ref this.readerCount) > 0)
            {
                throw BeingReadFailure();
            }

            return this.EnumerateQuotesAsync(cancellationToken);
        }

        private static QuoteStreamOptions CheckedOptions(QuoteStreamOptions quoteOptions)
        {
            ArgumentNullException.ThrowIfNull(quoteOptions);
            if(quoteOptions.WaitForTotals && !quoteOptions.IncludeTotals)
            {
                throw new ArgumentException("WaitForTotals needs IncludeTotals: without totals there is nothing to wait for.", nameof(quoteOptions));
            }

            if(quoteOptions.QuoteHeartbeatInterval.HasValue && quoteOptions.Granularity != QuoteGranularity.OneSecond)
            {
                throw new ArgumentException("QuoteHeartbeatInterval needs the granularity OneSecond: with another the gateway does not tell when a second is over.", nameof(quoteOptions));
            }

            if(quoteOptions.QuoteHeartbeatInterval < TimeSpan.FromSeconds(1))
            {
                throw new ArgumentOutOfRangeException(nameof(quoteOptions), quoteOptions.QuoteHeartbeatInterval, "QuoteHeartbeatInterval needs to be at least a second, or null for no heartbeats.");
            }

            if(quoteOptions.MaxQueuedQuotesPerSymbol < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(quoteOptions), quoteOptions.MaxQueuedQuotesPerSymbol, "MaxQueuedQuotesPerSymbol needs to be at least 1, or null for no limit.");
            }

            return quoteOptions;
        }

        private static InvalidOperationException BeingReadFailure()
        {
            return new InvalidOperationException("The stream's quotes are being read already; one reader reads them.");
        }

        private async IAsyncEnumerable<Quote> EnumerateQuotesAsync([EnumeratorCancellation] CancellationToken cancellationToken)
        {
            if(Interlocked.CompareExchange(ref this.readerCount, 1, 0) != 0)
            {
                throw BeingReadFailure();
            }

            try
            {
                while(true)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    ObjectDisposedException.ThrowIf(this.Loop.IsDisposed, this);
                    if(this.quoteQueues.TryTake(out Quote quote, out Exception endFailure))
                    {
                        yield return quote;
                    }
                    else if(endFailure != null)
                    {
                        ExceptionDispatchInfo.Capture(endFailure).Throw();
                    }
                    else
                    {
                        await this.quoteQueues.WaitAsync().WaitAsync(cancellationToken).ConfigureAwait(false);
                    }
                }
            }
            finally
            {
                Volatile.Write(ref this.readerCount, 0);
            }
        }
    }
}
