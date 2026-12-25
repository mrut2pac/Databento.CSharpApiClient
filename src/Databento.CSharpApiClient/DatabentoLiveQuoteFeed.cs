using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

using Databento.CSharpApiClient.Exceptions;
using Databento.CSharpApiClient.Live;

namespace Databento.CSharpApiClient
{
    /// <summary>
    /// A stream of quotes from Databento's Live API: the best bid and ask and the last trade of each subscribed contract, with the open, high, low and volume of its day so far. Call
    /// <see cref="ConnectAsync"/>, <see cref="SubscribeQuotesAsync"/> at any time and as often as needed, and read with <see cref="ReadQuotesAsync"/>. For the records themselves use
    /// <see cref="DatabentoLiveClient"/>.
    /// </summary>
    /// <remarks>
    /// The gateway does not send a day's totals, so the feed works them out from one-second bars: those from before a subscription are replayed on a second, short session, during which the quotes
    /// have none (<see cref="QuoteTotalsStatus.Pending"/>). A feed so uses one of the sessions a team may have for the dataset, and for seconds a second one. The feed is thread-safe; one enumeration
    /// of <see cref="ReadQuotesAsync"/> reads at a time. This version serves <see cref="Datasets.GlbxMdp3"/> only.
    /// </remarks>
    public sealed partial class DatabentoLiveQuoteFeed : IDisposable, IAsyncDisposable
    {
        private readonly DatabentoLiveOptions options;
        private readonly QuoteOptions quoteOptions;
        private readonly Func<string, int, CancellationToken, Task<Stream>> openConnection;
        private readonly CancellationTokenSource disposeCancellation = new CancellationTokenSource();

        // one of connecting, reconnecting, subscribing and unsubscribing at a time; the reader takes it only to reconnect or to unsubscribe, and raises events without it
        private readonly SemaphoreSlim controlLock = new SemaphoreSlim(1, 1);

        // guards everything below, which the reader and the callers of the other methods share; never held over an await or an event
        private readonly object stateLock = new object();
        private readonly Dictionary<string, QuoteSymbol> symbols = new Dictionary<string, QuoteSymbol>(StringComparer.Ordinal);
        private readonly Dictionary<uint, QuoteContract> contracts = new Dictionary<uint, QuoteContract>();
        private QuoteFeedSession session;
        private ResetSchedule priceSchedule;
        private ResetSchedule volumeSchedule;
        private volatile bool isConnected;

        // from when a loss is noticed until the new session is open or given up; symbols subscribed meanwhile go to that session
        private volatile bool isReconnecting;
        private volatile bool isDisposed;
        private bool isReading;

        /// <summary>
        /// Initializes a feed with the given options, which are checked and copied here, so later changes to them do not reach it; it connects only when <see cref="ConnectAsync"/> is called.
        /// </summary>
        /// <param name="options">
        /// Authentication, gateway and connection settings. The feed uses neither <see cref="DatabentoLiveOptions.ReconnectReplay"/> nor <see cref="DatabentoLiveOptions.ReconnectSnapshot"/>, which
        /// are about records, and with <see cref="QuoteGranularity.EveryChange"/> it sets <see cref="DatabentoLiveOptions.SlowReaderBehavior"/> to <see cref="SlowReaderBehavior.Warn"/> itself, since
        /// a trade the gateway skipped would be missing in the volume.
        /// </param>
        /// <param name="quoteOptions">What the quotes are to have, for every symbol of the feed.</param>
        /// <exception cref="ArgumentNullException"><paramref name="options"/> or <paramref name="quoteOptions"/> is <see langword="null"/>.</exception>
        /// <exception cref="ArgumentException">
        /// The options are not ones <see cref="DatabentoLiveClient(DatabentoLiveOptions)"/> takes, or <see cref="QuoteOptions.WaitForTotals"/> is set without <see cref="QuoteOptions.IncludeTotals"/>.
        /// </exception>
        /// <exception cref="ArgumentOutOfRangeException">A setting is out of its range, or <see cref="QuoteOptions.Granularity"/> is not a <see cref="QuoteGranularity"/>.</exception>
        public DatabentoLiveQuoteFeed(DatabentoLiveOptions options, QuoteOptions quoteOptions)
            : this(options, quoteOptions, openConnection: null)
        {
        }

        /// <summary>Initializes a feed whose sessions open their connection with <paramref name="openConnection"/>, which the tests give fake gateways' streams.</summary>
        internal DatabentoLiveQuoteFeed(DatabentoLiveOptions options, QuoteOptions quoteOptions, Func<string, int, CancellationToken, Task<Stream>> openConnection)
        {
            ArgumentNullException.ThrowIfNull(options);
            ArgumentNullException.ThrowIfNull(quoteOptions);
            if(!Enum.IsDefined(quoteOptions.Granularity))
            {
                throw new ArgumentOutOfRangeException(nameof(quoteOptions), quoteOptions.Granularity, "Granularity is not a QuoteGranularity.");
            }

            if(quoteOptions.WaitForTotals && !quoteOptions.IncludeTotals)
            {
                throw new ArgumentException("WaitForTotals needs IncludeTotals: without totals there is nothing to wait for.", nameof(quoteOptions));
            }

            this.options = options.Clone();
            this.quoteOptions = quoteOptions.Clone();
            this.openConnection = openConnection;

            // checks the options, those the feed does not use too
            new DatabentoLiveClient(this.options).Dispose();
        }

        /// <summary>
        /// Raised when the connection is lost or made. <see cref="LiveConnectionStatus.Disconnected"/> comes once for each loss, as soon as it is noticed, from within the read of the quotes and so
        /// possibly on a thread-pool thread: before the first wait to reconnect with <see cref="DatabentoLiveOptions.AutoReconnect"/>, else before the read throws. It is not raised when the caller
        /// cancels the read or disposes the feed. A connection that only goes silent is noticed after <see cref="DatabentoLiveOptions.HeartbeatInterval"/> and 5 seconds.
        /// <see cref="ReconnectAsync"/> on a feed that is still connected closes that session without an event, and raises only <see cref="LiveConnectionStatus.Connected"/> for the new one.
        /// </summary>
        /// <remarks>
        /// An exception a handler throws comes out of the call that raised the event. Out of the read on a loss, it leaves the feed disconnected, for <see cref="ReconnectAsync"/>; on a connection
        /// made, the feed stays connected.
        /// </remarks>
        public event EventHandler<LiveConnectionStatusChangedEventArgs> ConnectionStatusChanged;

        /// <summary>
        /// Raised when the gateway does not know a symbol, which is noticed after 10 seconds without an answer to it, or its totals could not be worked out, from within the read of the quotes and so
        /// possibly on a thread-pool thread. The other symbols go on.
        /// </summary>
        /// <remarks>An exception a handler throws ends the read and leaves the session open, so the quotes can be read again.</remarks>
        public event EventHandler<QuoteSubscriptionFaultedEventArgs> SubscriptionFaulted;

        /// <summary>Gets whether the feed is connected. Any thread may ask.</summary>
        public LiveConnectionStatus ConnectionStatus => this.isConnected ? LiveConnectionStatus.Connected : LiveConnectionStatus.Disconnected;

        /// <summary>Gets the dataset, once <see cref="ConnectAsync"/> has been called.</summary>
        public string Dataset { get; private set; }

        /// <summary>Gets or sets the clock of the feed's sessions, which the tests replace.</summary>
        internal Func<DateTimeOffset> GetUtcNow { get; set; } = () => DateTimeOffset.UtcNow;

        /// <summary>Gets or sets how long the reader waits for the gateway to say which contract a symbol is before it gives the symbol up, which the tests shorten.</summary>
        internal TimeSpan MappingTimeout { get; set; } = TimeSpan.FromSeconds(10);

        /// <summary>Gets or sets how long a replay waits for the contracts of symbols just subscribed, to share it with them. They normally come within milliseconds.</summary>
        internal TimeSpan ReplayWait { get; set; } = TimeSpan.FromSeconds(1);

        /// <summary>Gets or sets the wait before an attempt to connect again, which the tests replace.</summary>
        internal Func<TimeSpan, CancellationToken, Task> DelayAsync { get; set; } = Task.Delay;

        /// <summary>Connects to the dataset's gateway and starts the session, on which symbols can then be subscribed. Should it fail, it can be called again.</summary>
        /// <param name="dataset">Dataset of the contracts: <see cref="Datasets.GlbxMdp3"/>.</param>
        /// <param name="cancellationToken">Cancels the connection.</param>
        /// <exception cref="ArgumentException">The feed does not serve the dataset.</exception>
        /// <exception cref="DatabentoLiveException">The gateway could not be reached, or refused the login.</exception>
        /// <exception cref="TimeoutException">The connection or the authentication took longer than its timeout.</exception>
        /// <exception cref="InvalidOperationException">
        /// The feed has connected already, or the caller's <see cref="QuoteOptions.TotalsResets"/> has no reset in the last 7 days, or one that is not at a whole second.
        /// </exception>
        /// <exception cref="ObjectDisposedException">The feed was disposed.</exception>
        public async Task ConnectAsync(string dataset, CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(this.isDisposed, this);
            ArgumentNullException.ThrowIfNull(dataset);
            if(!string.Equals(dataset, Datasets.GlbxMdp3, StringComparison.Ordinal))
            {
                throw new ArgumentException("The quote feed serves " + Datasets.GlbxMdp3 + " only, not " + dataset + ".", nameof(dataset));
            }

            await this.controlLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                if(this.session != null)
                {
                    throw new InvalidOperationException("The feed has connected already; ReconnectAsync opens a new session.");
                }

                if(this.quoteOptions.IncludeTotals)
                {
                    ITotalsResets totalsResets = this.quoteOptions.TotalsResets ?? TotalsResets.DefaultFor(dataset);
                    this.priceSchedule = new ResetSchedule(totalsResets.TimeZone, totalsResets.GetPriceResets);
                    this.volumeSchedule = new ResetSchedule(totalsResets.TimeZone, totalsResets.GetVolumeResets);

                    // throws if there is no last reset
                    this.CreateTotals(this.GetUtcNow().UtcDateTime);
                }

                this.Dataset = dataset;
                await this.OpenSessionAsync(cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                this.controlLock.Release();
            }

            this.ConnectionStatusChanged?.Invoke(this, new LiveConnectionStatusChangedEventArgs(LiveConnectionStatus.Connected, failure: null, lastHeardAt: null));
        }

        /// <summary>
        /// Opens a new session, in the place of the last one, and subscribes the feed's symbols again, each to the contract it was: for callers that reconnect by themselves rather than with
        /// <see cref="DatabentoLiveOptions.AutoReconnect"/>, or once its attempts ran out. The totals are worked out anew. Then call <see cref="ReadQuotesAsync"/> again.
        /// </summary>
        /// <param name="cancellationToken">Cancels the connection.</param>
        /// <exception cref="InvalidOperationException">The feed was never connected, or its quotes are being read.</exception>
        /// <exception cref="DatabentoLiveException">The gateway could not be reached, or refused the login; the feed can try again.</exception>
        /// <exception cref="TimeoutException">The connection or the authentication took longer than its timeout.</exception>
        /// <exception cref="ObjectDisposedException">The feed was disposed.</exception>
        public async Task ReconnectAsync(CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(this.isDisposed, this);
            this.ThrowIfReading();
            DateTimeOffset? lastHeardAt;
            await this.controlLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                // in one step, so no read begins in between
                lock(this.stateLock)
                {
                    this.ThrowIfReading();
                    if(this.session == null)
                    {
                        throw new InvalidOperationException("Connect the feed before reconnecting it.");
                    }

                    lastHeardAt = this.session.Client.LastSession?.LastHeardAt;
                    this.CloseSession();
                }

                this.reconnectAttempts = 0;
                await this.OpenSessionAsync(cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                this.controlLock.Release();
            }

            this.ConnectionStatusChanged?.Invoke(this, new LiveConnectionStatusChangedEventArgs(LiveConnectionStatus.Connected, failure: null, lastHeardAt));
        }

        /// <summary>
        /// Subscribes a contract's quotes, by its own symbol, such as <c>ESH7</c>, or a continuous one, such as <c>ES.v.0</c>. A continuous symbol stays the contract it is now, also over a reconnect,
        /// until it is unsubscribed and subscribed again. The first quote comes as soon as the gateway says which contract it is, also while the market is closed (<see cref="Quote.HasQuote"/>).
        /// A symbol the gateway does not know is told of by <see cref="SubscriptionFaulted"/>.
        /// </summary>
        /// <param name="symbol">Symbol of one contract; not a parent, such as <c>ES.FUT</c>, nor <c>ALL_SYMBOLS</c>.</param>
        /// <param name="cancellationToken">Cancels the wait to send the request.</param>
        /// <exception cref="ArgumentException">The symbol is not one contract's.</exception>
        /// <exception cref="InvalidOperationException">The symbol is subscribed already, or the feed is not connected.</exception>
        /// <exception cref="DatabentoLiveException">The connection broke while sending.</exception>
        /// <exception cref="ObjectDisposedException">The feed was disposed.</exception>
        public async Task SubscribeQuotesAsync(string symbol, CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(this.isDisposed, this);
            QuoteSymbol newSymbol = ToQuoteSymbol(symbol);
            await this.controlLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                bool isSentLater = this.isReconnecting;
                QuoteFeedSession currentSession = isSentLater ? null : this.OpenedSession();
                lock(this.stateLock)
                {
                    if(this.symbols.TryGetValue(newSymbol.SentSymbol, out QuoteSymbol existingSymbol))
                    {
                        if(existingSymbol.IsWanted)
                        {
                            throw new InvalidOperationException(symbol + " is subscribed already.");
                        }

                        // unsubscribed before its contract was known, and so not yet taken off at the gateway
                        existingSymbol.IsWanted = true;
                        return;
                    }

                    this.symbols.Add(newSymbol.SentSymbol, newSymbol);
                }

                if(isSentLater)
                {
                    return;
                }

                try
                {
                    // an earlier subscription may still hold at the gateway, for another symbol of the same contract
                    await currentSession.Client.ForgetSymbolAsync(newSymbol.STypeIn, newSymbol.SentSymbol, CancellationToken.None).ConfigureAwait(false);
                    // not canceled any more, since a request cut off in the middle would cost the session
                    Dictionary<string, PendingMapping> pendingMappings = new Dictionary<string, PendingMapping> { [newSymbol.SentSymbol] = new PendingMapping { Symbol = newSymbol } };
                    await this.SendSubscriptionAsync(currentSession, pendingMappings, newSymbol.STypeIn, CancellationToken.None).ConfigureAwait(false);
                }
                catch(Exception) when(this.options.AutoReconnect && !this.isDisposed && currentSession.Client.LastSession.ClosedAt.HasValue)
                {
                    // the connection was lost and the reader has not noticed yet; the new session has the symbol
                }
                catch
                {
                    lock(this.stateLock)
                    {
                        this.symbols.Remove(newSymbol.SentSymbol);
                        newSymbol.IsWanted = false;
                        newSymbol.Contract?.Subscribers.Remove(newSymbol);
                    }

                    throw;
                }
            }
            finally
            {
                this.controlLock.Release();
            }
        }

        /// <summary>Ends a symbol's quotes. Another symbol of the same contract goes on, and the gateway is told once the contract has none left.</summary>
        /// <param name="symbol">Symbol, as it was subscribed.</param>
        /// <param name="cancellationToken">Cancels the wait to send the request.</param>
        /// <exception cref="ArgumentException">The symbol is not one contract's.</exception>
        /// <exception cref="InvalidOperationException">The symbol is not subscribed.</exception>
        /// <exception cref="ObjectDisposedException">The feed was disposed.</exception>
        public async Task UnsubscribeQuotesAsync(string symbol, CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(this.isDisposed, this);
            string sentSymbol = ToQuoteSymbol(symbol).SentSymbol;
            await this.controlLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                lock(this.stateLock)
                {
                    if(!this.symbols.TryGetValue(sentSymbol, out QuoteSymbol existingSymbol) || !existingSymbol.IsWanted)
                    {
                        throw new InvalidOperationException(symbol + " is not subscribed.");
                    }

                    existingSymbol.IsWanted = false;
                    if(existingSymbol.Contract != null)
                    {
                        this.symbols.Remove(sentSymbol);
                        existingSymbol.Contract.Subscribers.Remove(existingSymbol);
                    }
                }

                await this.UnsubscribeIdleContractsAsync().ConfigureAwait(false);
            }
            finally
            {
                this.controlLock.Release();
            }
        }

        /// <summary>
        /// Reads the quotes of every subscribed symbol as they come. The stream does not end by itself: it ends by the caller stopping, after which it can be read again and goes on, or by
        /// cancellation or a failure, which close the session; then <see cref="ReconnectAsync"/> opens another. With <see cref="DatabentoLiveOptions.AutoReconnect"/> a lost connection does not end
        /// it.
        /// </summary>
        /// <param name="cancellationToken">Cancels the wait for the next quote, and closes the session.</param>
        /// <exception cref="InvalidOperationException">The feed is not connected, or its quotes are being read already.</exception>
        /// <exception cref="DatabentoLiveException">
        /// Thrown while reading: the connection was lost, or the license does not cover the schemas. With <see cref="DatabentoLiveOptions.AutoReconnect"/>, a failure not worth reconnecting after, or
        /// the last attempt's.
        /// </exception>
        /// <exception cref="InvalidOperationException">
        /// Thrown while reading: the caller's <see cref="QuoteOptions.TotalsResets"/> has no reset in the last 7 days any more, or one that is not at a whole second. It ends the session.
        /// </exception>
        /// <exception cref="TimeoutException">Thrown while reading: the last attempt to reconnect took longer than its timeout.</exception>
        /// <exception cref="ObjectDisposedException">The feed was disposed, before or while reading.</exception>
        public IAsyncEnumerable<Quote> ReadQuotesAsync(CancellationToken cancellationToken = default)
        {
            this.ThrowIfCannotRead();
            return this.EnumerateQuotesAsync(cancellationToken);
        }

        /// <summary>Synchronous counterpart of <see cref="ConnectAsync"/>.</summary>
        /// <param name="dataset">Dataset of the contracts: <see cref="Datasets.GlbxMdp3"/>.</param>
        public void Connect(string dataset)
        {
            this.ConnectAsync(dataset).GetAwaiter().GetResult();
        }

        /// <summary>Synchronous counterpart of <see cref="ReconnectAsync"/>.</summary>
        public void Reconnect()
        {
            this.ReconnectAsync().GetAwaiter().GetResult();
        }

        /// <summary>Synchronous counterpart of <see cref="SubscribeQuotesAsync"/>.</summary>
        /// <param name="symbol">Symbol of one contract, its own or a continuous one.</param>
        public void SubscribeQuotes(string symbol)
        {
            this.SubscribeQuotesAsync(symbol).GetAwaiter().GetResult();
        }

        /// <summary>Synchronous counterpart of <see cref="UnsubscribeQuotesAsync"/>.</summary>
        /// <param name="symbol">Symbol, as it was subscribed.</param>
        public void UnsubscribeQuotes(string symbol)
        {
            this.UnsubscribeQuotesAsync(symbol).GetAwaiter().GetResult();
        }

        /// <summary>Closes the feed's sessions. A read in progress ends with <see cref="ObjectDisposedException"/>.</summary>
        public void Dispose()
        {
            QuoteFeedSession lastSession;
            TotalsReplay lastReplay;
            lock(this.stateLock)
            {
                this.isDisposed = true;
                this.isConnected = false;
                lastSession = this.session;
                lastReplay = this.replay;
            }

            this.disposeCancellation.Cancel();
            lastReplay?.Cancel();
            lastSession?.Close();
        }

        /// <summary>Closes the feed's sessions, as <see cref="Dispose"/> does.</summary>
        public ValueTask DisposeAsync()
        {
            this.Dispose();
            return ValueTask.CompletedTask;
        }

        private async IAsyncEnumerable<Quote> EnumerateQuotesAsync([EnumeratorCancellation] CancellationToken cancellationToken)
        {
            lock(this.stateLock)
            {
                this.ThrowIfCannotRead();
                this.isReading = true;
            }

            try
            {
                while(true)
                {
                    if(!this.TryTakeQuote(out Quote quote))
                    {
                        await this.ReadUntilQuoteAsync(cancellationToken).ConfigureAwait(false);
                        continue;
                    }

                    yield return quote;
                }
            }
            finally
            {
                lock(this.stateLock)
                {
                    this.isReading = false;
                }
            }
        }

        private void ThrowIfCannotRead()
        {
            lock(this.stateLock)
            {
                ObjectDisposedException.ThrowIf(this.isDisposed, this);
                if(this.isReading)
                {
                    throw new InvalidOperationException("The feed's quotes are being read already; one reader reads them.");
                }

                this.OpenedSession();
            }
        }

        private void ThrowIfReading()
        {
            lock(this.stateLock)
            {
                if(this.isReading)
                {
                    throw new InvalidOperationException("The feed's quotes are being read; end the reading before reconnecting by hand, or set AutoReconnect.");
                }
            }
        }

        private QuoteFeedSession OpenedSession()
        {
            ObjectDisposedException.ThrowIf(this.isDisposed, this);
            if(!this.isConnected)
            {
                throw new InvalidOperationException(
                    this.session == null ? "Connect the feed first." : "The feed has lost its connection or its reading was canceled; ReconnectAsync opens a new session.");
            }

            return this.session;
        }
    }
}
