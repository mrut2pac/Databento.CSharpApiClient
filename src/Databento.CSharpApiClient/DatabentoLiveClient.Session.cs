using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

using Databento.CSharpApiClient.DataModel;
using Databento.CSharpApiClient.DataModel.Dbn;
using Databento.CSharpApiClient.Exceptions;

namespace Databento.CSharpApiClient
{
    public sealed partial class DatabentoLiveClient
    {
        /// <summary>
        /// Connects to the dataset's gateway over TCP and authenticates by the gateway's challenge (CRAM), so the session can subscribe. A client connects once.
        /// </summary>
        /// <param name="dataset">Dataset of the session, such as <see cref="Datasets.GlbxMdp3"/>.</param>
        /// <param name="ct">Cancels the connection and the authentication.</param>
        /// <exception cref="DatabentoLiveException">
        /// The gateway could not be reached or closed the connection (<see cref="LiveFailureReason.ConnectionClosed"/>), refused the login (<see cref="LiveFailureReason.LicenseRequired"/> or
        /// <see cref="LiveFailureReason.AuthenticationFailed"/>), or answered out of protocol (<see cref="LiveFailureReason.GatewayError"/>).
        /// </exception>
        /// <exception cref="TimeoutException">The connection or the authentication took longer than its timeout.</exception>
        /// <exception cref="InvalidOperationException">The client has connected already.</exception>
        /// <exception cref="ObjectDisposedException">The client was disposed, before or during the connection.</exception>
        public async Task ConnectAsync(string dataset, CancellationToken ct = default)
        {
            ObjectDisposedException.ThrowIf(this.disposed, this);
            CheckControlValue(dataset, nameof(dataset));
            lock(this.stateGate)
            {
                if(this.Dataset != null)
                {
                    throw new InvalidOperationException("The client has connected already; a client holds one session.");
                }

                this.Dataset = dataset;
            }

            string host = this.options.GatewayHost ?? GatewayHostOf(dataset);
            bool authenticating = false;
            try
            {
                using(CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    timeout.CancelAfter(this.options.ConnectTimeout);
                    this.connection = await this.connect(host, this.options.GatewayPort, timeout.Token).ConfigureAwait(false);
                }

                // a Dispose during the connection found nothing to close, so the late connection is closed here, before anything is sent on it
                ObjectDisposedException.ThrowIf(this.disposed, this);
                authenticating = true;
                using(CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    timeout.CancelAfter(this.options.AuthTimeout);
                    await this.AuthenticateAsync(dataset, timeout.Token).ConfigureAwait(false);
                }

                ObjectDisposedException.ThrowIf(this.disposed, this);
            }
            catch(Exception ex)
            {
                this.Close();
                ObjectDisposedException.ThrowIf(this.disposed, this);
                if(ex is OperationCanceledException && !ct.IsCancellationRequested)
                {
                    throw new TimeoutException(
                        authenticating
                            ? "The live gateway " + host + " did not complete the authentication within " + this.options.AuthTimeout + "."
                            : "Could not connect to the live gateway " + host + " within " + this.options.ConnectTimeout + ".",
                        ex);
                }

                if(ex is IOException || ex is SocketException)
                {
                    throw new DatabentoLiveException(
                        LiveFailureReason.ConnectionClosed,
                        authenticating
                            ? "The connection to the live gateway broke during the authentication: " + ex.Message
                            : "Could not connect to the live gateway " + host + ":" + this.options.GatewayPort + ": " + ex.Message,
                        ex);
                }

                throw;
            }
        }

        /// <summary>
        /// Subscribes the session to a schema's records for the given symbols, live only or replayed from <paramref name="start"/>. A session takes any number of subscriptions, before and after
        /// <see cref="StartAsync"/>; more than 500 symbols are sent in several requests, as the gateway takes them. tbbo and mbp-1 cannot both be subscribed in one session, since up to DBN
        /// version 3 their records cannot be told apart.
        /// </summary>
        /// <param name="schema">Schema of the records, such as <see cref="Schema.Trades"/>.</param>
        /// <param name="stypeIn">Symbology of <paramref name="symbols"/>, such as <see cref="SymbolTypes.RawSymbol"/> or <see cref="SymbolTypes.Parent"/>.</param>
        /// <param name="symbols">Symbols to subscribe to, such as <c>ESH7</c>, or <c>ES.FUT</c> for every ES contract.</param>
        /// <param name="start">
        /// <see langword="null"/> for live records only; a time to replay records from, by their event time (<c>ts_event</c>), inclusive; <see cref="ReplayWindowStart"/> for everything the
        /// gateway still holds. The gateway refuses a start older than its window, about 24 hours, with an error record and closes the connection.
        /// </param>
        /// <param name="ct">Cancels the sending.</param>
        /// <exception cref="ArgumentException">A value is empty or holds a character of the protocol's framing (<c>|</c>, <c>,</c> in a symbol, or a line break), or no symbol is given.</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="start"/> is before <see cref="DateTimeOffset.UnixEpoch"/>, or after what DBN's nanoseconds hold (2262).</exception>
        /// <exception cref="InvalidOperationException">The client is not connected, its session is closed, or the subscription would put tbbo and mbp-1 in one session.</exception>
        /// <exception cref="DatabentoLiveException">The connection broke while sending (<see cref="LiveFailureReason.ConnectionClosed"/>); the session is then closed.</exception>
        /// <exception cref="OperationCanceledException">
        /// <paramref name="ct"/> was canceled: before anything was sent, the session is kept; once a request was sent in part, it is closed, since the gateway may hold half a subscription.
        /// </exception>
        /// <exception cref="ObjectDisposedException">The client was disposed.</exception>
        public Task SubscribeAsync(string schema, string stypeIn, IReadOnlyList<string> symbols, DateTimeOffset? start = null, CancellationToken ct = default)
        {
            if(start.HasValue && (start.Value < DateTimeOffset.UnixEpoch || start.Value > LatestStart))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(start),
                    start,
                    "A subscription's start must be from the Unix epoch to 2262, as nanoseconds since the epoch hold; ReplayWindowStart asks for the gateway's whole window.");
            }

            return this.SendSubscriptionAsync(schema, stypeIn, symbols, start, snapshot: false, ct);
        }

        /// <summary>
        /// Subscribes the session to mbo records for the given symbols, starting with a snapshot of each one's order book, then live. Only mbo has snapshots: the gateway refuses one for any other
        /// schema, so the client throws before sending.
        /// </summary>
        /// <param name="schema">Schema of the records: <see cref="Schema.Mbo"/>.</param>
        /// <param name="stypeIn">Symbology of <paramref name="symbols"/>, such as <see cref="SymbolTypes.RawSymbol"/>.</param>
        /// <param name="symbols">Symbols to subscribe to.</param>
        /// <param name="ct">Cancels the sending.</param>
        /// <exception cref="ArgumentException"><paramref name="schema"/> is not mbo, a value is empty or holds a character of the protocol's framing, or no symbol is given.</exception>
        /// <exception cref="InvalidOperationException">The client is not connected, or its session is closed.</exception>
        /// <exception cref="DatabentoLiveException">The connection broke while sending (<see cref="LiveFailureReason.ConnectionClosed"/>); the session is then closed.</exception>
        /// <exception cref="OperationCanceledException">
        /// <paramref name="ct"/> was canceled: before anything was sent, the session is kept; once a request was sent in part, it is closed, since the gateway may hold half a subscription.
        /// </exception>
        /// <exception cref="ObjectDisposedException">The client was disposed.</exception>
        public Task SubscribeWithSnapshotAsync(string schema, string stypeIn, IReadOnlyList<string> symbols, CancellationToken ct = default)
        {
            if(!string.Equals(schema, Schema.Mbo, StringComparison.Ordinal))
            {
                throw new ArgumentException("Only mbo subscriptions take a snapshot; the gateway refuses one for " + schema + ".", nameof(schema));
            }

            return this.SendSubscriptionAsync(schema, stypeIn, symbols, null, snapshot: true, ct);
        }

        /// <summary>
        /// Starts the session: the gateway sends the session's DBN metadata, which this returns, then its records, which <see cref="ReadAllAsync"/> reads.
        /// </summary>
        /// <param name="ct">Cancels the start; once <c>start_session</c> was sent, the session is then closed.</param>
        /// <exception cref="InvalidOperationException">The client is not connected, its session is closed, or it has started already.</exception>
        /// <exception cref="DatabentoLiveException">The connection broke or closed, or the gateway went silent, before the metadata came; the session is then closed.</exception>
        /// <exception cref="InvalidDataException">The gateway's metadata is not DBN or is malformed.</exception>
        /// <exception cref="ObjectDisposedException">The client was disposed.</exception>
        public async Task<DbnMetadata> StartAsync(CancellationToken ct = default)
        {
            this.ThrowIfNotOpen();
            ct.ThrowIfCancellationRequested();
            await this.sending.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                // under the send lock, so a second start sees the first, and a tbbo subscription is either in the decoder's flag or sets it
                if(this.decoder != null)
                {
                    throw new InvalidOperationException("The session has started already.");
                }

                await this.WriteLineAsync("start_session", ct).ConfigureAwait(false);
                this.decoder = new LiveDbnDecoder(this.records)
                {
                    Mbp1RecordsAreTbbo = this.subscribedSchemas.Contains(Schema.Tbbo),
                };
            }
            finally
            {
                this.sending.Release();
            }

            this.Metadata = await this.ReadGuardedAsync(token => this.decoder.ReadMetadataAsync(token), ct).ConfigureAwait(false);
            return this.Metadata;
        }

        /// <summary>Synchronous counterpart of <see cref="ConnectAsync"/>.</summary>
        /// <param name="dataset">Dataset of the session, such as <see cref="Datasets.GlbxMdp3"/>.</param>
        public void Connect(string dataset)
        {
            this.ConnectAsync(dataset).GetAwaiter().GetResult();
        }

        /// <summary>Synchronous counterpart of <see cref="SubscribeAsync"/>.</summary>
        /// <param name="schema">Schema of the records, such as <see cref="Schema.Trades"/>.</param>
        /// <param name="stypeIn">Symbology of <paramref name="symbols"/>.</param>
        /// <param name="symbols">Symbols to subscribe to.</param>
        /// <param name="start"><see langword="null"/> for live records only; otherwise the time to replay from, or <see cref="ReplayWindowStart"/>.</param>
        public void Subscribe(string schema, string stypeIn, IReadOnlyList<string> symbols, DateTimeOffset? start = null)
        {
            this.SubscribeAsync(schema, stypeIn, symbols, start).GetAwaiter().GetResult();
        }

        /// <summary>Synchronous counterpart of <see cref="SubscribeWithSnapshotAsync"/>.</summary>
        /// <param name="schema">Schema of the records: <see cref="Schema.Mbo"/>.</param>
        /// <param name="stypeIn">Symbology of <paramref name="symbols"/>.</param>
        /// <param name="symbols">Symbols to subscribe to.</param>
        public void SubscribeWithSnapshot(string schema, string stypeIn, IReadOnlyList<string> symbols)
        {
            this.SubscribeWithSnapshotAsync(schema, stypeIn, symbols).GetAwaiter().GetResult();
        }

        /// <summary>Synchronous counterpart of <see cref="StartAsync"/>.</summary>
        public DbnMetadata Start()
        {
            return this.StartAsync().GetAwaiter().GetResult();
        }
    }
}
