using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using Databento.CSharpApiClient.DataModel;
using Databento.CSharpApiClient.DataModel.Dbn;
using Databento.CSharpApiClient.Exceptions;

namespace Databento.CSharpApiClient.Live
{
    /// <summary>
    /// One connection to the live gateway and everything that ends with it: the streams, the decoder with its symbol map, the silence watchdog and whether it is closed.
    /// A reconnect makes a new one rather than resetting this, so nothing of the old connection is carried over; what outlives a connection, such as the subscriptions, is the client's.
    /// </summary>
    /// <remarks>
    /// The client sends one request at a time and has one reader, which may run at the same time; <see cref="Close"/> and <see cref="Dispose"/> may be called on any thread.
    /// </remarks>
    internal sealed class LiveSession : IDisposable
    {
        internal const int ApiKeyBucketLength = 5;

        // the handshake's keys the client reads, from lines of key=value pairs joined by '|'
        private const string CramKey = "cram";
        private const string ErrorKey = "error";
        private const string SuccessKey = "success";
        private const string SessionIdKey = "session_id";

        private readonly DatabentoLiveOptions options;
        private readonly Func<TimeSpan> getSilenceTimeout;
        private readonly Func<DateTimeOffset> getUtcNow;
        private readonly object stateLock = new object();
        private Stream connectionStream;
        private LiveConnectionReadStream connectionReadStream;
        private Stream recordStream;
        private LiveDbnDecoder decoder;
        private string fatalError;
        private string unclassifiedError;
        private bool recordsFollowedError;

        // the text of an error the session should survive, while no other record has followed it
        private string survivableError;
        private bool isSymbolErrorLast;

        // one is counted by whoever subscribes, the other by the reader
        private int subscriptionRequestCount;
        private int acknowledgedRequestCount;
        private bool isReading;
        private bool isClosed;
        private bool isDisposed;

        /// <summary>Initializes a session that is not connected yet.</summary>
        /// <param name="options">The client's checked options</param>
        /// <param name="getSilenceTimeout">How long reading may find nothing at all, asked at each check</param>
        /// <param name="getUtcNow">The clock the session's times are taken from</param>
        public LiveSession(DatabentoLiveOptions options, Func<TimeSpan> getSilenceTimeout, Func<DateTimeOffset> getUtcNow)
        {
            this.options = options;
            this.getSilenceTimeout = getSilenceTimeout;
            this.getUtcNow = getUtcNow;
        }

        /// <summary>Gets the session's ID, as the gateway gave it on authenticating.</summary>
        public string SessionId { get; private set; }

        /// <summary>Gets when <c>start_session</c> was sent, or <see langword="null"/> before.</summary>
        public DateTimeOffset? StartedAt { get; private set; }

        /// <summary>Gets when a record, heartbeats included, was last read, or when the session started before any was; <see langword="null"/> before it started.</summary>
        public DateTimeOffset? LastHeardAt { get; private set; }

        /// <summary>Gets when the session was closed, by a failure or by the client, or <see langword="null"/> while it is open.</summary>
        public DateTimeOffset? ClosedAt { get; private set; }

        /// <summary>Gets whether the session has started, so its records can be read.</summary>
        public bool IsStarted => this.decoder != null;

        /// <summary>Gets whether the gateway sent an error that ends a session, which connecting again would only bring back.</summary>
        public bool EndedByError => this.fatalError != null || (this.unclassifiedError != null && !this.recordsFollowedError) || (this.FollowsSymbolError && this.ClosedAfterSymbolError);

        /// <summary>
        /// Gets whether the session was closed right after a <see cref="LiveErrorCode.SymbolResolutionFailed"/> with a subscription request not acknowledged. That is how the gateway ends one over a
        /// symbol it cannot parse. A request with a symbol that only does not resolve brings the same code, but is acknowledged, before the error or after it, and the session goes on.
        /// </summary>
        public bool ClosedAfterSymbolError => this.isSymbolErrorLast && this.ClosedAt.HasValue && this.acknowledgedRequestCount < Volatile.Read(ref this.subscriptionRequestCount);

        /// <summary>Gets or sets whether the session was opened after one that was <see cref="ClosedAfterSymbolError"/>: a drop can come right after such an error by chance, but not twice.</summary>
        public bool FollowsSymbolError { get; set; }

        /// <summary>Gets or sets whether the session's subscriptions replay the gap since the session before it, so a refused replay is the client's to handle.</summary>
        public bool ReplaysGap { get; set; }

        /// <summary>Gets the schemas subscribed on this session, those unsubscribed since included: records of theirs may still come.</summary>
        public HashSet<string> SubscribedSchemas { get; } = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>
        /// Gets or sets whether an unsubscribe request was sent on this session, after which an <see cref="LiveErrorCode.InvalidSubscription"/> may be about it and not end the session.
        /// </summary>
        public bool HasUnsubscribed { get; set; }

        /// <summary>
        /// Opens the connection with <paramref name="openConnection"/> and authenticates on it, each within its timeout. Any failure closes the session.
        /// </summary>
        /// <param name="openConnection">Opens a stream to a host and port</param>
        /// <param name="host">The gateway's host</param>
        /// <param name="dataset">Dataset of the session</param>
        /// <param name="cancellationToken">Cancels the connection and the authentication</param>
        public async Task ConnectAsync(Func<string, int, CancellationToken, Task<Stream>> openConnection, string host, string dataset, CancellationToken cancellationToken)
        {
            bool isAuthenticating = false;
            try
            {
                using(CancellationTokenSource timeoutCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
                {
                    timeoutCancellation.CancelAfter(this.options.ConnectTimeout);
                    this.connectionStream = await openConnection(host, this.options.GatewayPort, timeoutCancellation.Token).ConfigureAwait(false);
                }

                // a Dispose during the connection found nothing to close, so the late connection is closed here, before anything is sent on it
                ObjectDisposedException.ThrowIf(this.isDisposed, typeof(DatabentoLiveClient));
                isAuthenticating = true;
                using(CancellationTokenSource timeoutCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
                {
                    timeoutCancellation.CancelAfter(this.options.AuthenticationTimeout);
                    await this.AuthenticateAsync(dataset, timeoutCancellation.Token).ConfigureAwait(false);
                }

                ObjectDisposedException.ThrowIf(this.isDisposed, typeof(DatabentoLiveClient));
            }
            catch(Exception ex)
            {
                this.Close();
                ObjectDisposedException.ThrowIf(this.isDisposed, typeof(DatabentoLiveClient));
                if(ex is OperationCanceledException && !cancellationToken.IsCancellationRequested)
                {
                    throw new TimeoutException(
                        isAuthenticating
                            ? "The live gateway " + host + " did not complete the authentication within " + this.options.AuthenticationTimeout + "."
                            : "Could not connect to the live gateway " + host + " within " + this.options.ConnectTimeout + ".",
                        ex);
                }

                if(ex is IOException || ex is SocketException)
                {
                    throw new DatabentoLiveException(
                        LiveFailureReason.ConnectionClosed,
                        isAuthenticating
                            ? "The connection to the live gateway broke during the authentication: " + ex.Message
                            : "Could not connect to the live gateway " + host + ":" + this.options.GatewayPort + ": " + ex.Message,
                        ex);
                }

                throw;
            }
        }

        /// <summary>Starts the session: sends <c>start_session</c> and makes the decoder of what the gateway then sends.</summary>
        /// <param name="mbp1RecordsAreTbbo">Whether tbbo is subscribed, whose records come with mbp-1's type</param>
        /// <param name="cancellationToken">Cancels the sending</param>
        public async Task StartAsync(bool mbp1RecordsAreTbbo, CancellationToken cancellationToken)
        {
            if(this.IsStarted)
            {
                throw new InvalidOperationException("The session has started already.");
            }

            await this.SendLineAsync("start_session", cancellationToken).ConfigureAwait(false);
            this.StartedAt = this.getUtcNow();
            this.LastHeardAt = this.StartedAt;
            this.decoder = new LiveDbnDecoder(this.recordStream)
            {
                Mbp1RecordsAreTbbo = mbp1RecordsAreTbbo,
            };
        }

        /// <summary>Has the records of mbp-1's type read as tbbo from now on, for a tbbo subscription made after the start; before it, <see cref="StartAsync"/> says so.</summary>
        public void ReadMbp1RecordsAsTbbo()
        {
            if(this.IsStarted)
            {
                this.decoder.Mbp1RecordsAreTbbo = true;
            }
        }

        /// <summary>Reads the metadata the gateway sends on the start, before the records.</summary>
        public Task<DbnMetadata> ReadMetadataAsync(CancellationToken cancellationToken)
        {
            return this.ReadGuardedAsync(token => this.decoder.ReadMetadataAsync(token), cancellationToken);
        }

        /// <summary>Marks an enumeration of the records as under way, which <see cref="Close"/> then leaves the decoder to.</summary>
        public void BeginReading()
        {
            lock(this.stateLock)
            {
                this.isReading = true;
            }
        }

        /// <summary>Ends the enumeration, whose reads are over, and disposes the decoder a <see cref="Close"/> on another thread left to it. Calling it again does nothing.</summary>
        public void EndReading()
        {
            bool shouldDisposeDecoder;
            lock(this.stateLock)
            {
                this.isReading = false;
                shouldDisposeDecoder = this.isClosed;
            }

            if(shouldDisposeDecoder)
            {
                this.decoder?.Dispose();
            }
        }

        /// <summary>
        /// Reads the next record, heartbeats included. The connection's end throws, naming the gateway's error before it, and so does a refused schema's error record; either closes the session.
        /// </summary>
        public async ValueTask<IRecord> NextRecordAsync(CancellationToken cancellationToken)
        {
            IRecord record = await this.ReadGuardedAsync(token => this.decoder.NextRecordAsync(token), cancellationToken).ConfigureAwait(false);
            if(record == null)
            {
                this.Close();
                string error = this.fatalError ?? this.survivableError ?? this.unclassifiedError;
                throw new DatabentoLiveException(
                    LiveFailureReason.ConnectionClosed,
                    error == null ? "The live gateway closed the connection." : "The live gateway closed the connection after its error: " + error);
            }

            this.LastHeardAt = this.getUtcNow();
            this.isSymbolErrorLast = record is ErrorRecordDbn { Code: LiveErrorCode.SymbolResolutionFailed };
            if(record is SystemRecordDbn { Code: LiveSystemCode.SubscriptionAck })
            {
                this.acknowledgedRequestCount++;
            }

            if(record is ErrorRecordDbn received)
            {
                if(IsUnlicensedSchema(received))
                {
                    this.Close();
                    throw new DatabentoLiveException(LiveFailureReason.LicenseRequired, "The live gateway refused a subscription the license does not cover: " + received.Message);
                }

                this.KeepError(received);
            }
            else
            {
                // the gateway closes the connection right after a fatal error, so one it sent more records after was not
                this.recordsFollowedError = true;
                this.survivableError = null;
            }

            return record;
        }

        /// <summary>Counts a subscription request about to be sent: the gateway acknowledges each once, however many lines it takes.</summary>
        public void CountSubscriptionRequest()
        {
            Interlocked.Increment(ref this.subscriptionRequestCount);
        }

        /// <summary>Sends a control line, its newline added; the session must be open.</summary>
        public Task SendLineAsync(string line, CancellationToken cancellationToken)
        {
            this.ThrowIfNotOpen();
            return this.WriteToConnectionAsync(line, cancellationToken);
        }

        /// <summary>Throws unless the session is connected and still open.</summary>
        public void ThrowIfNotOpen()
        {
            ObjectDisposedException.ThrowIf(this.isDisposed, typeof(DatabentoLiveClient));
            if(this.isClosed)
            {
                throw new InvalidOperationException(
                    this.options.AutoReconnect
                        ? "The live session is closed; ReadAllAsync opens a new one as it reads on, or ReconnectAsync does when nothing is being read."
                        : "The live session is closed; ReconnectAsync opens a new one.");
            }

            if(this.recordStream == null)
            {
                throw new InvalidOperationException("Connect the client before using the session.");
            }
        }

        /// <summary>Closes the session for good, as the client is disposed: what fails on it from now on throws <see cref="ObjectDisposedException"/>.</summary>
        public void Dispose()
        {
            this.isDisposed = true;
            this.Close();
        }

        /// <summary>
        /// Closes the session; it may run on another thread than a read. The decoder is disposed here only when no enumeration of the records is under way, since it parses records in a pooled
        /// buffer its disposal returns; otherwise the enumeration disposes it as it ends, which the closed connection makes it do.
        /// </summary>
        public void Close()
        {
            bool shouldDisposeDecoder;
            lock(this.stateLock)
            {
                if(!this.isClosed)
                {
                    this.isClosed = true;
                    this.ClosedAt = this.getUtcNow();
                }

                shouldDisposeDecoder = !this.isReading;
            }

            if(shouldDisposeDecoder)
            {
                this.decoder?.Dispose();
            }

            // the connection first, which ends a read in progress, so the decompressor under it can be disposed
            this.connectionStream?.Dispose();
            this.recordStream?.Dispose();
        }

        /// <summary>The reply to the gateway's challenge: the SHA-256 of <c>{challenge}|{api key}</c> in lower-case hex, then <c>-</c> and the key's last 5 characters.</summary>
        internal static string CramReply(string challenge, string apiKey)
        {
            byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(challenge + "|" + apiKey));
            return Convert.ToHexString(hash).ToLowerInvariant() + "-" + apiKey.Substring(apiKey.Length - ApiKeyBucketLength);
        }

        /// <summary>
        /// The handshake, as the C++ client does it: the gateway's greeting (<c>lsg_version=</c>), its challenge (<c>cram=</c>), the client's auth request, and the gateway's reply,
        /// <c>success=1|session_id=...</c> or <c>success=0|error=...</c>. What the gateway sends after the reply is kept for the session's records.
        /// </summary>
        private async Task AuthenticateAsync(string dataset, CancellationToken cancellationToken)
        {
            LiveControlLineReader lineReader = new LiveControlLineReader(this.connectionStream);
            string challenge = null;
            while(challenge == null)
            {
                string line = await lineReader.ReadLineAsync(cancellationToken).ConfigureAwait(false)
                    ?? throw new DatabentoLiveException(LiveFailureReason.ConnectionClosed, "The live gateway closed the connection before sending its authentication challenge.");

                // the greeting, lsg_version=..., comes first and is passed over; an error in place of the challenge ends the handshake with its text
                Dictionary<string, string> received = ParseControlLine(line);
                if(received.TryGetValue(CramKey, out string cram))
                {
                    challenge = cram;
                }
                else if(received.TryGetValue(ErrorKey, out string error))
                {
                    // not over a license: the gateway does not know yet who is asking, or for what
                    throw new DatabentoLiveException(LiveFailureReason.GatewayError, "The live gateway sent an error instead of its authentication challenge: " + error);
                }
            }

            await this.WriteToConnectionAsync(this.AuthRequest(dataset, challenge), cancellationToken).ConfigureAwait(false);

            string reply = await lineReader.ReadLineAsync(cancellationToken).ConfigureAwait(false)
                ?? throw new DatabentoLiveException(LiveFailureReason.ConnectionClosed, "The live gateway closed the connection before answering the authentication.");
            Dictionary<string, string> fields = ParseControlLine(reply);
            if(!fields.TryGetValue(SuccessKey, out string success))
            {
                throw new DatabentoLiveException(LiveFailureReason.GatewayError, "The live gateway's authentication reply has no success key: " + reply);
            }

            if(success != "1")
            {
                string error = fields.TryGetValue(ErrorKey, out string message) ? message : reply;

                // only the text tells a missing license; should it change, the reason is the other one, which is no more retried
                LiveFailureReason reason = error.Contains("license", StringComparison.OrdinalIgnoreCase) ? LiveFailureReason.LicenseRequired : LiveFailureReason.AuthenticationFailed;
                throw new DatabentoLiveException(reason, "The live gateway refused the authentication: " + error);
            }

            this.SessionId = fields.TryGetValue(SessionIdKey, out string sessionId) ? sessionId : null;
            // with zstd the gateway compresses everything after its reply
            this.connectionReadStream = lineReader.RestOfStream();
            Stream plainDbnStream = this.options.Compression == DataCompression.Zstd ? Zstd.CreateDecompressor(this.connectionReadStream, leaveOpen: false) : this.connectionReadStream;
            this.recordStream = new SilenceWatchdogStream(plainDbnStream, () => this.getSilenceTimeout());
        }

        private string AuthRequest(string dataset, string challenge)
        {
            StringBuilder request = new StringBuilder()
                .Append("auth=").Append(CramReply(challenge, this.options.ApiKey))
                .Append("|dataset=").Append(dataset)
                .Append("|encoding=dbn|ts_out=0|compression=").Append(this.options.Compression.ToApiValue(nameof(this.options.Compression)))
                .Append("|client=").Append(this.options.UserAgent ?? DatabentoConstants.DefaultLiveUserAgent);
            if(this.options.HeartbeatInterval.HasValue)
            {
                request.Append("|heartbeat_interval_s=").Append(((long)this.options.HeartbeatInterval.Value.TotalSeconds).ToString(CultureInfo.InvariantCulture));
            }

            if(this.options.SlowReaderBehavior.HasValue)
            {
                request.Append("|slow_reader_behavior=").Append(this.options.SlowReaderBehavior.Value.ToGatewayValue());
            }

            return request.ToString();
        }

        /// <summary>A control message's <c>|</c>-joined <c>key=value</c> pairs; a pair's value is what follows its first <c>=</c>.</summary>
        private static Dictionary<string, string> ParseControlLine(string line)
        {
            Dictionary<string, string> fields = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach(string pair in line.Split('|'))
            {
                int equalsIndex = pair.IndexOf('=');
                if(equalsIndex > 0)
                {
                    fields[pair.Substring(0, equalsIndex)] = pair.Substring(equalsIndex + 1);
                }
            }

            return fields;
        }

        /// <summary>Keeps an error that ends the session, or may: one whose code is unset, or unknown to the client, is told by whether the session goes on after it.</summary>
        private void KeepError(ErrorRecordDbn error)
        {
            if(this.HasUnsubscribed && error.Code == LiveErrorCode.InvalidSubscription)
            {
                // "No active subscription for trades schema" has this code and does not end the session. Should another one end it after all, the next session tells: it has not unsubscribed
                // anything
                this.unclassifiedError = error.Message ?? string.Empty;
                this.recordsFollowedError = true;
                return;
            }

            switch(error.Code)
            {
                // not fatal, so a close right after it is retried, though after a symbol's only once, since the gateway closes every session over one it cannot parse; the exception names it
                case LiveErrorCode.SymbolResolutionFailed:
                case LiveErrorCode.SkippedRecordsAfterSlowReading:
                    this.survivableError = error.Message;
                    break;

                case LiveErrorCode.AuthFailed:
                case LiveErrorCode.ApiKeyDeactivated:
                case LiveErrorCode.ConnectionLimitExceeded:
                case LiveErrorCode.InvalidSubscription:
                case LiveErrorCode.InternalError:
                case LiveErrorCode.ReplayDataAgedOut:
                    this.fatalError = error.Message ?? string.Empty;
                    break;

                default:
                    this.survivableError = null;
                    this.unclassifiedError = error.Message ?? string.Empty;
                    this.recordsFollowedError = false;
                    break;
            }
        }

        /// <summary>
        /// Whether an error record is the gateway's refusal of a schema the license does not cover, which it tells only by its text, with the code unset, as
        /// <c>Not authorized for mbo schema</c>. Should the text change, the caller gets the record, and the close after it as <see cref="LiveFailureReason.ConnectionClosed"/>, which is no more
        /// retried than <see cref="LiveFailureReason.LicenseRequired"/>.
        /// </summary>
        private static bool IsUnlicensedSchema(ErrorRecordDbn error)
        {
            return error.Code == null && error.Message != null && error.Message.StartsWith("Not authorized for", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Sends a control line. A send that fails or is canceled closes the session, as a failed read does: the gateway may hold part of the line, or part of a request split over several, so
        /// what it reads next is not known.
        /// </summary>
        private async Task WriteToConnectionAsync(string line, CancellationToken cancellationToken)
        {
            byte[] lineBytes = Encoding.UTF8.GetBytes(line + "\n");
            try
            {
                await this.connectionStream.WriteAsync(lineBytes, cancellationToken).ConfigureAwait(false);
                await this.connectionStream.FlushAsync(cancellationToken).ConfigureAwait(false);
            }
            catch(Exception ex)
            {
                this.Close();
                ObjectDisposedException.ThrowIf(this.isDisposed, typeof(DatabentoLiveClient));
                if(ex is OperationCanceledException)
                {
                    throw new OperationCanceledException("Sending to the live gateway was canceled, which closed the session.", ex, cancellationToken);
                }

                // a session the reader closed has its connection disposed under the write
                if(ex is IOException || ex is ObjectDisposedException)
                {
                    throw new DatabentoLiveException(LiveFailureReason.ConnectionClosed, "The connection to the live gateway broke: " + ex.Message, ex);
                }

                throw;
            }
        }

        /// <summary>
        /// Runs a read of the session's stream and turns its failures into the client's: the watchdog's timeout is a heartbeat timeout, a broken connection is closed, and the caller's
        /// cancellation stays one. Any failure closes the session, since the stream's place is lost.
        /// </summary>
        private async ValueTask<T> ReadGuardedAsync<T>(Func<CancellationToken, ValueTask<T>> readAsync, CancellationToken cancellationToken)
        {
            try
            {
                return await readAsync(cancellationToken).ConfigureAwait(false);
            }
            catch(Exception ex) when(!(ex is DatabentoLiveException))
            {
                this.Close();
                ObjectDisposedException.ThrowIf(this.isDisposed, typeof(DatabentoLiveClient));
                if(ex is TimeoutException)
                {
                    throw new DatabentoLiveException(
                        LiveFailureReason.HeartbeatTimeout,
                        "The live gateway sent nothing for " + this.getSilenceTimeout() + ", the heartbeat interval and 5 seconds, so the session is taken as dead.",
                        ex);
                }

                if(ex is OperationCanceledException)
                {
                    throw new OperationCanceledException("Reading the live session was canceled, which closed it.", ex, cancellationToken);
                }

                // a session closed by a failed send has its connection, or the decoder, disposed under the read
                if(ex is IOException || ex is ObjectDisposedException)
                {
                    throw new DatabentoLiveException(LiveFailureReason.ConnectionClosed, "The connection to the live gateway broke: " + ex.Message, ex);
                }

                // a record or a zstd frame cut short by the connection's end is the connection closing, not bad data
                if(ex is InvalidDataException && this.connectionReadStream != null && this.connectionReadStream.Ended)
                {
                    throw new DatabentoLiveException(LiveFailureReason.ConnectionClosed, "The live gateway closed the connection inside a record: " + ex.Message, ex);
                }

                throw;
            }
        }

        /// <summary>Runs a read of the session's stream that returns a task, as the metadata's does, with the failures mapped as for the records.</summary>
        private async Task<T> ReadGuardedAsync<T>(Func<CancellationToken, Task<T>> readAsync, CancellationToken cancellationToken)
        {
            return await this.ReadGuardedAsync(token => new ValueTask<T>(readAsync(token)), cancellationToken).ConfigureAwait(false);
        }
    }
}
