using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

using Databento.CSharpApiClient.Exceptions;
using Databento.CSharpApiClient.Live;

namespace Databento.CSharpApiClient
{
    /// <summary>
    /// What <see cref="DatabentoLiveQuoteFeed"/>, which keeps the latest quote of each symbol, and <see cref="DatabentoLiveQuoteStream"/>, which gives the quotes one after another, have in common:
    /// the connection and the symbols. For the records themselves use <see cref="DatabentoLiveClient"/>.
    /// </summary>
    /// <remarks>
    /// The gateway does not send a day's totals, so they are worked out from one-second bars: those from before a subscription are replayed on a second, short session, during which the quotes have none
    /// (<see cref="QuoteTotalsStatus.Pending"/>). A feed so uses one of the sessions a team may have for the dataset, and for seconds a second one. A background loop reads them, whether or not the
    /// caller takes the quotes. All members are thread-safe. This version serves <see cref="Datasets.GlbxMdp3"/> only.
    /// </remarks>
    public abstract class DatabentoLiveQuoteSource : IDisposable, IAsyncDisposable
    {
        /// <summary>
        /// Checks and copies the options, and makes the loop that gives the quotes to the receiver.
        /// </summary>
        private protected DatabentoLiveQuoteSource(
            DatabentoLiveOptions options,
            QuoteOptions quoteOptions,
            bool waitForTotals,
            TimeSpan? quoteHeartbeatInterval,
            IQuoteReceiver receiver,
            Func<string, int, CancellationToken, Task<Stream>> openConnection)
        {
            ArgumentNullException.ThrowIfNull(options);
            ArgumentNullException.ThrowIfNull(quoteOptions);
            if(!Enum.IsDefined(quoteOptions.Granularity))
            {
                throw new ArgumentOutOfRangeException(nameof(quoteOptions), quoteOptions.Granularity, "Granularity is not a QuoteGranularity.");
            }

            // checks the options, those a feed does not use too
            new DatabentoLiveClient(options).Dispose();
            this.Loop = new QuoteLoop(this.GetType().Name, options.Clone(), quoteOptions.Clone(), waitForTotals, quoteHeartbeatInterval, receiver, openConnection)
            {
                OnStatusChanged = eventArgs => this.Raise(this.ConnectionStatusChanged, eventArgs),
                OnFaulted = eventArgs => this.Raise(this.SubscriptionFaulted, eventArgs),
            };
        }

        /// <summary>
        /// Raised when the connection is lost or made. <see cref="LiveConnectionStatus.Disconnected"/> comes once for each loss, as soon as it is noticed, and with
        /// <see cref="DatabentoLiveOptions.AutoReconnect"/> once more should the reconnecting be given up. It is not raised when the feed is disposed. A connection that only goes silent is noticed after
        /// <see cref="DatabentoLiveOptions.HeartbeatInterval"/> and 5 seconds.
        /// </summary>
        /// <remarks>
        /// It is raised on the background loop: a handler should return quickly, and must not block on a call of the feed, which the loop could not answer meanwhile. An exception it throws is ignored.
        /// </remarks>
        public event EventHandler<LiveConnectionStatusChangedEventArgs> ConnectionStatusChanged;

        /// <summary>
        /// Raised when a contract is gone after a reconnect, as when it expired meanwhile, or a symbol's totals could not be worked out. The other symbols go on.
        /// </summary>
        /// <remarks>
        /// It is raised on the background loop: a handler should return quickly, and must not block on a call of the feed, which the loop could not answer meanwhile. An exception it throws is ignored.
        /// </remarks>
        public event EventHandler<QuoteSubscriptionFaultedEventArgs> SubscriptionFaulted;

        /// <summary>
        /// Gets whether the feed is connected.
        /// </summary>
        public LiveConnectionStatus ConnectionStatus => this.Loop.IsConnected ? LiveConnectionStatus.Connected : LiveConnectionStatus.Disconnected;

        /// <summary>
        /// Gets the dataset, or <see langword="null"/> before the feed has connected.
        /// </summary>
        public string Dataset => this.Loop.Dataset;

        /// <summary>
        /// Gets the background loop.
        /// </summary>
        internal QuoteLoop Loop { get; }

        /// <summary>
        /// Connects to the dataset's gateway and starts the session, on which symbols can then be subscribed. Should it fail, it can be called again.
        /// </summary>
        /// <param name="dataset">Dataset of the contracts: <see cref="Datasets.GlbxMdp3"/>.</param>
        /// <param name="cancellationToken">Cancels the connection, once it is being made.</param>
        /// <exception cref="ArgumentException">The feed does not serve the dataset.</exception>
        /// <exception cref="DatabentoLiveException">The gateway could not be reached, or refused the login.</exception>
        /// <exception cref="TimeoutException">The connection or the authentication took longer than its timeout.</exception>
        /// <exception cref="InvalidOperationException">
        /// The feed has connected already, or the caller's <see cref="QuoteOptions.TotalsResets"/> has no reset in the last 7 days, or one that is not at a whole second.
        /// </exception>
        /// <exception cref="ObjectDisposedException">The feed was disposed.</exception>
        public async Task ConnectAsync(string dataset, CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(this.Loop.IsDisposed, this);
            ArgumentNullException.ThrowIfNull(dataset);
            if(!string.Equals(dataset, Datasets.GlbxMdp3, StringComparison.Ordinal))
            {
                throw new ArgumentException("Live quotes serve " + Datasets.GlbxMdp3 + " only, not " + dataset + ".", nameof(dataset));
            }

            await this.Loop.ExecuteAsync(new QuoteRequest { RequestType = QuoteRequestType.Connect, Dataset = dataset, CancellationToken = cancellationToken }).ConfigureAwait(false);
        }

        /// <summary>
        /// Opens a new session after a loss, and subscribes the feed's symbols again, each to the contract it was: for callers that reconnect by themselves rather than with
        /// <see cref="DatabentoLiveOptions.AutoReconnect"/>, or once its attempts ran out. The totals are worked out anew.
        /// </summary>
        /// <param name="cancellationToken">Cancels the connection, once it is being made.</param>
        /// <exception cref="InvalidOperationException">The feed was never connected, is still connected, or is reconnecting by itself.</exception>
        /// <exception cref="DatabentoLiveException">The gateway could not be reached, or refused the login; the feed can try again.</exception>
        /// <exception cref="TimeoutException">The connection or the authentication took longer than its timeout.</exception>
        /// <exception cref="ObjectDisposedException">The feed was disposed.</exception>
        public async Task ReconnectAsync(CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(this.Loop.IsDisposed, this);
            if(this.Loop.IsReconnecting)
            {
                throw new InvalidOperationException("The feed is reconnecting by itself.");
            }

            await this.Loop.ExecuteAsync(new QuoteRequest { RequestType = QuoteRequestType.Reconnect, CancellationToken = cancellationToken }).ConfigureAwait(false);
        }

        /// <summary>
        /// Subscribes a contract's quotes, by its own symbol, such as <c>ESH7</c>, or a continuous one, such as <c>ES.v.0</c>, and returns once the gateway has said which contract it is, normally at once.
        /// A continuous symbol stays the contract it is now, also over a reconnect, until it is unsubscribed and subscribed again. The first quote is there when this returns, also while the market is
        /// closed (<see cref="Quote.HasQuote"/>). While the feed reconnects by itself, the call waits for the new session.
        /// </summary>
        /// <param name="symbol">Symbol of one contract; not a parent, such as <c>ES.FUT</c>, nor <c>ALL_SYMBOLS</c>.</param>
        /// <param name="cancellationToken">Cancels the subscription, unless it is made already.</param>
        /// <exception cref="ArgumentException">The symbol is not one contract's.</exception>
        /// <exception cref="InvalidOperationException">
        /// The symbol is subscribed already, or the feed is not connected, or the caller's <see cref="QuoteOptions.TotalsResets"/> has no reset in the last 7 days any more, which ends the session.
        /// </exception>
        /// <exception cref="DatabentoLiveException">
        /// The gateway does not know the symbol (<see cref="LiveFailureReason.SymbolNotResolved"/>), after which the feed goes on, or the connection was lost.
        /// </exception>
        /// <exception cref="TimeoutException">The connection was lost, and the last attempt to reconnect took longer than its timeout.</exception>
        /// <exception cref="ObjectDisposedException">The feed was disposed.</exception>
        public Task SubscribeQuotesAsync(string symbol, CancellationToken cancellationToken = default)
        {
            return this.ExecuteForSymbolAsync(QuoteRequestType.Subscribe, symbol, cancellationToken);
        }

        /// <summary>
        /// Ends a symbol's quotes. Another symbol of the same contract goes on, and the gateway is told once the contract has none left.
        /// </summary>
        /// <param name="symbol">Symbol, as it was subscribed.</param>
        /// <param name="cancellationToken">Ends the wait; the symbol may be unsubscribed all the same.</param>
        /// <exception cref="ArgumentException">The symbol is not one contract's.</exception>
        /// <exception cref="InvalidOperationException">The symbol is not subscribed.</exception>
        /// <exception cref="ObjectDisposedException">The feed was disposed.</exception>
        public Task UnsubscribeQuotesAsync(string symbol, CancellationToken cancellationToken = default)
        {
            return this.ExecuteForSymbolAsync(QuoteRequestType.Unsubscribe, symbol, cancellationToken);
        }

        /// <summary>
        /// Synchronous counterpart of <see cref="ConnectAsync"/>.
        /// </summary>
        /// <param name="dataset">Dataset of the contracts: <see cref="Datasets.GlbxMdp3"/>.</param>
        public void Connect(string dataset)
        {
            this.ConnectAsync(dataset).GetAwaiter().GetResult();
        }

        /// <summary>
        /// Synchronous counterpart of <see cref="ReconnectAsync"/>.
        /// </summary>
        public void Reconnect()
        {
            this.ReconnectAsync().GetAwaiter().GetResult();
        }

        /// <summary>
        /// Synchronous counterpart of <see cref="SubscribeQuotesAsync"/>.
        /// </summary>
        /// <param name="symbol">Symbol of one contract, its own or a continuous one.</param>
        public void SubscribeQuotes(string symbol)
        {
            this.SubscribeQuotesAsync(symbol).GetAwaiter().GetResult();
        }

        /// <summary>
        /// Synchronous counterpart of <see cref="UnsubscribeQuotesAsync"/>.
        /// </summary>
        /// <param name="symbol">Symbol, as it was subscribed.</param>
        public void UnsubscribeQuotes(string symbol)
        {
            this.UnsubscribeQuotesAsync(symbol).GetAwaiter().GetResult();
        }

        /// <summary>
        /// Closes the sessions, without waiting until they are closed. Calls in progress end with <see cref="ObjectDisposedException"/>.
        /// </summary>
        public void Dispose()
        {
            this.Loop.Dispose();
            GC.SuppressFinalize(this);
        }

        /// <summary>
        /// Closes the sessions, as <see cref="Dispose"/> does.
        /// </summary>
        public ValueTask DisposeAsync()
        {
            this.Dispose();
            return ValueTask.CompletedTask;
        }

        private async Task ExecuteForSymbolAsync(QuoteRequestType requestType, string symbol, CancellationToken cancellationToken)
        {
            ObjectDisposedException.ThrowIf(this.Loop.IsDisposed, this);
            QuoteRequest request = new QuoteRequest { RequestType = requestType, Symbol = QuoteSymbol.Parse(symbol) };
            using(cancellationToken.Register(() => request.Completion.TrySetCanceled(cancellationToken)))
            {
                await this.Loop.ExecuteAsync(request).ConfigureAwait(false);
            }
        }

        /// <summary>
        /// Calls each handler on the loop. No caller could catch what one throws there, and it must not end the loop, nor keep the next handler from being called.
        /// </summary>
        private void Raise<TEventArgs>(EventHandler<TEventArgs> handlers, TEventArgs eventArgs)
        {
            if(handlers == null)
            {
                return;
            }

            foreach(EventHandler<TEventArgs> handler in handlers.GetInvocationList())
            {
                try
                {
                    handler(this, eventArgs);
                }
                catch(Exception)
                {
                    // documented on the events
                }
            }
        }
    }
}
