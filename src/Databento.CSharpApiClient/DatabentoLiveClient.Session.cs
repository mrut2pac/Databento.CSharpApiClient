using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using Databento.CSharpApiClient.DataModel;
using Databento.CSharpApiClient.DataModel.Dbn;
using Databento.CSharpApiClient.Exceptions;
using Databento.CSharpApiClient.Live;

namespace Databento.CSharpApiClient
{
    public sealed partial class DatabentoLiveClient
    {
        private const string ConnectedAlready = "The client has connected already; ReconnectAsync opens a new session with the same dataset.";

        /// <summary>
        /// Connects to the dataset's gateway over TCP and authenticates by the gateway's challenge (CRAM), so the session can subscribe.
        /// A client connects once; after that, <see cref="ReconnectAsync"/> opens a new session.
        /// </summary>
        /// <param name="dataset">Dataset of the session, such as <see cref="Datasets.GlbxMdp3"/>.</param>
        /// <param name="cancellationToken">Cancels the connection and the authentication.</param>
        /// <exception cref="DatabentoLiveException">
        /// The gateway could not be reached or closed the connection (<see cref="LiveFailureReason.ConnectionClosed"/>), refused the login (<see cref="LiveFailureReason.LicenseRequired"/> or
        /// <see cref="LiveFailureReason.AuthenticationFailed"/>), or answered out of protocol (<see cref="LiveFailureReason.GatewayError"/>).
        /// </exception>
        /// <exception cref="TimeoutException">The connection or the authentication took longer than its timeout.</exception>
        /// <exception cref="InvalidOperationException">The client has connected already.</exception>
        /// <exception cref="ObjectDisposedException">The client was disposed, before or during the connection.</exception>
        public async Task ConnectAsync(string dataset, CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(this.isDisposed, this);
            CheckControlValue(dataset, nameof(dataset));
            if(this.Dataset != null)
            {
                throw new InvalidOperationException(ConnectedAlready);
            }

            // under the send lock, so a reconnect meanwhile waits for this connection, and closes it
            await this.sendLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                if(this.Dataset != null)
                {
                    throw new InvalidOperationException(ConnectedAlready);
                }

                this.Dataset = dataset;
                await this.ConnectSessionAsync(cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                this.sendLock.Release();
            }
        }

        /// <summary>
        /// Subscribes the session to a schema's records for the given symbols, live only or replayed from <paramref name="start"/>. A session takes any number of subscriptions, before and after
        /// <see cref="StartAsync"/>; more than 500 symbols are sent in several requests, as the gateway takes them. tbbo and mbp-1 cannot both be subscribed in one session, since up to DBN
        /// version 3 their records cannot be told apart. Subscriptions may overlap through different symbols, such as <c>ESH7</c> with <c>ES.FUT</c>: the gateway sends each record once. The same
        /// symbol twice throws. While <see cref="ReadAllAsync"/> reconnects this waits, and subscribes on the new session.
        /// </summary>
        /// <param name="schema">Schema of the records, such as <see cref="Schema.Trades"/>.</param>
        /// <param name="stypeIn">Symbology of <paramref name="symbols"/>, such as <see cref="SymbolTypes.RawSymbol"/> or <see cref="SymbolTypes.Parent"/>.</param>
        /// <param name="symbols">Symbols to subscribe to, such as <c>ESH7</c>, or <c>ES.FUT</c> for every ES contract.</param>
        /// <param name="start">
        /// <see langword="null"/> for live records only; before <see cref="StartAsync"/>, a time to replay records from, by their event time (<c>ts_event</c>, or for bbo and cbbo bars their
        /// receive time), inclusive; <see cref="ReplayWindowStart"/> for everything the
        /// gateway still holds. The gateway refuses a start older than its window, about 24 hours, with an error record and closes the connection.
        /// </param>
        /// <param name="cancellationToken">Cancels the sending.</param>
        /// <returns>The subscription's ID, which the client sends and the gateway's acknowledgement names.</returns>
        /// <exception cref="ArgumentException">
        /// A value is empty or holds a character of the protocol's framing (<c>|</c>, <c>,</c> in a symbol, or a line break), no symbol is given, or a symbol does not have the format of
        /// <paramref name="stypeIn"/>, over which the gateway would end the session: a parent is <c>ES.FUT</c> (or <c>.OPT</c>, <c>.SPOT</c>), a continuous symbol <c>ES.c.0</c>, an instrument ID
        /// a number. A symbol that has it and does not resolve throws nothing: the gateway reports it in an error record.
        /// </exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="start"/> is before <see cref="DateTimeOffset.UnixEpoch"/>, or after what DBN's nanoseconds hold (2262).</exception>
        /// <exception cref="InvalidOperationException">
        /// The client is not connected, its session is closed, or the subscription is one it cannot take: a symbol subscribed already in the same
        /// schema and symbology, a <paramref name="start"/> after <see cref="StartAsync"/>, for which the gateway would end the session, or tbbo and mbp-1 in one session, also after one was
        /// unsubscribed.
        /// </exception>
        /// <exception cref="DatabentoLiveException">The connection broke while sending (<see cref="LiveFailureReason.ConnectionClosed"/>); the session is then closed.</exception>
        /// <exception cref="OperationCanceledException">
        /// <paramref name="cancellationToken"/> was canceled: before anything was sent, the session is kept; once a request was sent in part, it is closed, as the gateway may hold half of it.
        /// </exception>
        /// <exception cref="ObjectDisposedException">The client was disposed.</exception>
        public Task<int> SubscribeAsync(string schema, string stypeIn, IReadOnlyList<string> symbols, DateTimeOffset? start = null, CancellationToken cancellationToken = default)
        {
            if(start.HasValue && (start.Value < DateTimeOffset.UnixEpoch || start.Value > LatestStart))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(start),
                    start,
                    "A subscription's start must be from the Unix epoch to 2262, as nanoseconds since the epoch hold; ReplayWindowStart asks for the gateway's whole window.");
            }

            return this.SendSubscriptionAsync(schema, stypeIn, symbols, start, requestSnapshot: false, cancellationToken);
        }

        /// <summary>
        /// Subscribes the session to mbo records for the given symbols, starting with a snapshot of each one's order book, then live. Only mbo has snapshots: the gateway refuses one for any other
        /// schema, so the client throws before sending.
        /// </summary>
        /// <param name="schema">Schema of the records: <see cref="Schema.Mbo"/>.</param>
        /// <param name="stypeIn">Symbology of <paramref name="symbols"/>, such as <see cref="SymbolTypes.RawSymbol"/>.</param>
        /// <param name="symbols">Symbols to subscribe to.</param>
        /// <param name="cancellationToken">Cancels the sending.</param>
        /// <returns>The subscription's ID, which the client sends and the gateway's acknowledgement names.</returns>
        /// <exception cref="ArgumentException"><paramref name="schema"/> is not mbo, or as for <see cref="SubscribeAsync"/>.</exception>
        /// <exception cref="InvalidOperationException">The client is not connected, its session is closed, or a symbol is subscribed to mbo in the same symbology already.</exception>
        /// <exception cref="DatabentoLiveException">The connection broke while sending (<see cref="LiveFailureReason.ConnectionClosed"/>); the session is then closed.</exception>
        /// <exception cref="OperationCanceledException">
        /// <paramref name="cancellationToken"/> was canceled: before anything was sent, the session is kept; once a request was sent in part, it is closed, as the gateway may hold half of it.
        /// </exception>
        /// <exception cref="ObjectDisposedException">The client was disposed.</exception>
        public Task<int> SubscribeWithSnapshotAsync(string schema, string stypeIn, IReadOnlyList<string> symbols, CancellationToken cancellationToken = default)
        {
            if(!string.Equals(schema, Schema.Mbo, StringComparison.Ordinal))
            {
                throw new ArgumentException("Only mbo subscriptions take a snapshot; the gateway refuses one for " + schema + ".", nameof(schema));
            }

            return this.SendSubscriptionAsync(schema, stypeIn, symbols, null, requestSnapshot: true, cancellationToken);
        }

        /// <summary>
        /// Takes symbols off the client's subscriptions to a schema, before or after <see cref="StartAsync"/>: any of them, whichever calls subscribed them. A reconnect does not send them again,
        /// and they can be subscribed again. The gateway acknowledges the request with a system record (<see cref="LiveSystemCode.UnsubscribeAck"/>); records of the
        /// symbols may come until then, and none after. A symbol it could not remove it reports in an error record (<see cref="LiveErrorCode.SymbolResolutionFailed"/>, or
        /// <see cref="LiveErrorCode.InvalidSubscription"/> when nothing of the schema is subscribed), and the session goes on; the client has then taken it off its own list all the same.
        /// Unsubscribing during a replay ends it for those symbols; with none left in the schema, no <see cref="LiveSystemCode.ReplayCompleted"/> may come.
        /// </summary>
        /// <param name="schema">Schema to unsubscribe from, such as <see cref="Schema.Trades"/>.</param>
        /// <param name="stypeIn">
        /// Symbology of <paramref name="symbols"/>: <see cref="SymbolTypes.RawSymbol"/>, <see cref="SymbolTypes.InstrumentId"/> or <see cref="SymbolTypes.Parent"/>. A parent subscription is
        /// removed only as a parent, and one to a continuous symbol by the raw symbol or instrument ID it resolved to, once <see cref="ReadAllAsync"/> has read its symbol-mapping record;
        /// until then it stays among the active subscriptions. A raw symbol so ends every subscription that resolved to it, not only the one made with it;
        /// one that a parent subscription covers too goes on, with an error record saying so, until the parent is removed as well.
        /// </param>
        /// <param name="symbols">Symbols to unsubscribe, or <see cref="DatabentoConstants.AllSymbols"/> alone for every subscription to the schema.</param>
        /// <param name="cancellationToken">Cancels the sending.</param>
        /// <exception cref="ArgumentException">
        /// <paramref name="stypeIn"/> is another symbology, <see cref="DatabentoConstants.AllSymbols"/> is not alone, a value is empty or holds a character of the protocol's framing, or no
        /// symbol is given.
        /// </exception>
        /// <exception cref="InvalidOperationException">The client is not connected, its session is closed, or it has not subscribed to one of the symbols by name; nothing is removed.</exception>
        /// <exception cref="DatabentoLiveException">
        /// The connection broke while sending (<see cref="LiveFailureReason.ConnectionClosed"/>); the session is then closed, and the subscriptions stay as they were.
        /// </exception>
        /// <exception cref="OperationCanceledException">
        /// <paramref name="cancellationToken"/> was canceled: before anything was sent, the session is kept; once a request was sent in part, it is closed, as the gateway may hold half of it.
        /// </exception>
        /// <exception cref="ObjectDisposedException">The client was disposed.</exception>
        public async Task UnsubscribeAsync(string schema, string stypeIn, IReadOnlyList<string> symbols, CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(this.isDisposed, this);
            CheckRequest(schema, stypeIn, symbols);
            if(stypeIn != SymbolTypes.RawSymbol && stypeIn != SymbolTypes.InstrumentId && stypeIn != SymbolTypes.Parent)
            {
                throw new ArgumentException("The gateway unsubscribes symbols by raw_symbol, instrument_id or parent, not by " + stypeIn + ".", nameof(stypeIn));
            }

            if(symbols.Count > 1 && symbols.Contains(DatabentoConstants.AllSymbols, StringComparer.Ordinal))
            {
                throw new ArgumentException(DatabentoConstants.AllSymbols + " stands for every symbol of the schema, so it is given alone.", nameof(symbols));
            }

            // a wait canceled here sends nothing, so the session is kept
            cancellationToken.ThrowIfCancellationRequested();
            await this.sendLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                await this.SendUnsubscriptionLockedAsync(schema, stypeIn, symbols, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                this.sendLock.Release();
            }
        }

        /// <summary>
        /// Starts the session: the gateway sends the session's DBN metadata, which this returns, then its records, which <see cref="ReadAllAsync"/> reads.
        /// </summary>
        /// <param name="cancellationToken">Cancels the start; once <c>start_session</c> was sent, the session is then closed.</param>
        /// <exception cref="InvalidOperationException">The client is not connected, its session is closed, or it has started already.</exception>
        /// <exception cref="DatabentoLiveException">The connection broke or closed, or the gateway went silent, before the metadata came; the session is then closed.</exception>
        /// <exception cref="InvalidDataException">The gateway's metadata is not DBN or is malformed.</exception>
        /// <exception cref="ObjectDisposedException">The client was disposed.</exception>
        public async Task<DbnMetadata> StartAsync(CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(this.isDisposed, this);
            cancellationToken.ThrowIfCancellationRequested();
            LiveSession currentSession;
            await this.sendLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                // under the send lock, so a second start sees the first, and a tbbo subscription is either in the list or tells the started session
                currentSession = this.OpenSession();
                await currentSession.StartAsync(this.IsSubscribed(Schema.Tbbo), cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                this.sendLock.Release();
            }

            this.Metadata = await currentSession.ReadMetadataAsync(cancellationToken).ConfigureAwait(false);
            return this.Metadata;
        }

        /// <summary>
        /// Synchronous counterpart of <see cref="ConnectAsync"/>.
        /// </summary>
        /// <param name="dataset">Dataset of the session, such as <see cref="Datasets.GlbxMdp3"/>.</param>
        public void Connect(string dataset)
        {
            this.ConnectAsync(dataset).GetAwaiter().GetResult();
        }

        /// <summary>
        /// Synchronous counterpart of <see cref="SubscribeAsync"/>.
        /// </summary>
        /// <param name="schema">Schema of the records, such as <see cref="Schema.Trades"/>.</param>
        /// <param name="stypeIn">Symbology of <paramref name="symbols"/>.</param>
        /// <param name="symbols">Symbols to subscribe to.</param>
        /// <param name="start"><see langword="null"/> for live records only; otherwise the time to replay from, or <see cref="ReplayWindowStart"/>.</param>
        /// <returns>The subscription's ID, which the client sends and the gateway's acknowledgement names.</returns>
        public int Subscribe(string schema, string stypeIn, IReadOnlyList<string> symbols, DateTimeOffset? start = null)
        {
            return this.SubscribeAsync(schema, stypeIn, symbols, start).GetAwaiter().GetResult();
        }

        /// <summary>
        /// Synchronous counterpart of <see cref="SubscribeWithSnapshotAsync"/>.
        /// </summary>
        /// <param name="schema">Schema of the records: <see cref="Schema.Mbo"/>.</param>
        /// <param name="stypeIn">Symbology of <paramref name="symbols"/>.</param>
        /// <param name="symbols">Symbols to subscribe to.</param>
        /// <returns>The subscription's ID, which the client sends and the gateway's acknowledgement names.</returns>
        public int SubscribeWithSnapshot(string schema, string stypeIn, IReadOnlyList<string> symbols)
        {
            return this.SubscribeWithSnapshotAsync(schema, stypeIn, symbols).GetAwaiter().GetResult();
        }

        /// <summary>
        /// Synchronous counterpart of <see cref="UnsubscribeAsync"/>.
        /// </summary>
        /// <param name="schema">Schema to unsubscribe from.</param>
        /// <param name="stypeIn">Symbology of <paramref name="symbols"/>: raw symbol, instrument ID or parent.</param>
        /// <param name="symbols">Symbols to unsubscribe, or <see cref="DatabentoConstants.AllSymbols"/> alone for every subscription to the schema.</param>
        public void Unsubscribe(string schema, string stypeIn, IReadOnlyList<string> symbols)
        {
            this.UnsubscribeAsync(schema, stypeIn, symbols).GetAwaiter().GetResult();
        }

        /// <summary>
        /// Synchronous counterpart of <see cref="StartAsync"/>.
        /// </summary>
        public DbnMetadata Start()
        {
            return this.StartAsync().GetAwaiter().GetResult();
        }
    }
}
