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
using Databento.CSharpApiClient.Exceptions;
using Databento.CSharpApiClient.Live;

namespace Databento.CSharpApiClient
{
    public sealed partial class DatabentoLiveClient
    {
        private const int SymbolsPerRequest = 500;
        private const string DefaultUserAgent = "DatabentoLiveClient/1.0";

        private static void ValidateOptions(DatabentoLiveOptions options)
        {
            if(string.IsNullOrWhiteSpace(options.ApiKey))
            {
                throw new ArgumentException("ApiKey needs to be specified, otherwise the gateway refuses the session.", nameof(options));
            }

            if(options.ApiKey.Length < ApiKeyBucketLength || options.ApiKey.IndexOfAny(new[] { '|', '\n', '\r' }) >= 0)
            {
                throw new ArgumentException("ApiKey is not a Databento API key.", nameof(options));
            }

            if(options.UserAgent != null)
            {
                CheckControlValue(options.UserAgent, nameof(options) + "." + nameof(options.UserAgent));
            }

            if(options.GatewayHost != null)
            {
                CheckControlValue(options.GatewayHost, nameof(options) + "." + nameof(options.GatewayHost));
            }

            if(options.HeartbeatInterval.HasValue)
            {
                TimeSpan interval = options.HeartbeatInterval.Value;
                if(interval < TimeSpan.FromSeconds(MinHeartbeatSeconds) || interval > TimeSpan.FromSeconds(MaxHeartbeatSeconds) || interval.Ticks % TimeSpan.TicksPerSecond != 0)
                {
                    throw new ArgumentOutOfRangeException(nameof(options), interval, "HeartbeatInterval must be whole seconds from 5 to 1800.");
                }
            }

            if(options.GatewayPort < 1 || options.GatewayPort > 65535)
            {
                throw new ArgumentOutOfRangeException(nameof(options), options.GatewayPort, "GatewayPort is not a TCP port.");
            }

            if(options.ConnectTimeout <= TimeSpan.Zero || options.AuthTimeout <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(options), "ConnectTimeout and AuthTimeout must be positive.");
            }

            // throws for a value outside the enum
            options.Compression.ToApiValue(nameof(options));
        }

        /// <summary>A control value goes in a <c>|</c>-joined, line-ended message, so it cannot be empty or hold either.</summary>
        private static void CheckControlValue(string value, string paramName)
        {
            ArgumentNullException.ThrowIfNull(value, paramName);
            if(string.IsNullOrWhiteSpace(value) || value.IndexOfAny(new[] { '|', '\n', '\r' }) >= 0)
            {
                throw new ArgumentException("The value is empty or holds a '|' or a line break, which the gateway's control messages cannot carry.", paramName);
            }
        }

        /// <summary>The gateway of a dataset, as Databento's clients derive it: <c>GLBX.MDP3</c> is at <c>glbx-mdp3.lsg.databento.com</c>.</summary>
        private static string GatewayHostOf(string dataset)
        {
            return dataset.ToLowerInvariant().Replace('.', '-') + ".lsg.databento.com";
        }

        /// <summary>The reply to the gateway's challenge: the SHA-256 of <c>{challenge}|{api key}</c> in lower-case hex, then <c>-</c> and the key's last 5 characters.</summary>
        internal static string CramReply(string challenge, string apiKey)
        {
            byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(challenge + "|" + apiKey));
            return Convert.ToHexString(hash).ToLowerInvariant() + "-" + apiKey.Substring(apiKey.Length - ApiKeyBucketLength);
        }

        private static async Task<Stream> ConnectTcpAsync(string host, int port, CancellationToken ct)
        {
            Socket socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                await socket.ConnectAsync(host, port, ct).ConfigureAwait(false);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        }

        /// <summary>
        /// The handshake, as the C++ client does it: the gateway's greeting (<c>lsg_version=</c>), its challenge (<c>cram=</c>), the client's auth request, and the gateway's reply,
        /// <c>success=1|session_id=...</c> or <c>success=0|error=...</c>. What the gateway sends after the reply is kept for the session's records.
        /// </summary>
        private async Task AuthenticateAsync(string dataset, CancellationToken ct)
        {
            LiveControlLineReader lines = new LiveControlLineReader(this.connection);
            string challenge = null;
            while(challenge == null)
            {
                string line = await lines.ReadLineAsync(ct).ConfigureAwait(false)
                    ?? throw new DatabentoLiveException(LiveFailureReason.ConnectionClosed, "The live gateway closed the connection before sending its authentication challenge.");

                // the greeting, lsg_version=..., comes first and is passed over; an error in place of the challenge ends the handshake with its text
                Dictionary<string, string> received = ParseControlLine(line);
                if(received.TryGetValue(CramKey, out string cram))
                {
                    challenge = cram;
                }
                else if(received.TryGetValue(ErrorKey, out string error))
                {
                    LiveFailureReason reason = error.Contains("license", StringComparison.OrdinalIgnoreCase) ? LiveFailureReason.LicenseRequired : LiveFailureReason.GatewayError;
                    throw new DatabentoLiveException(reason, "The live gateway sent an error instead of its authentication challenge: " + error);
                }
            }

            await this.WriteToConnectionAsync(this.AuthRequest(dataset, challenge), ct).ConfigureAwait(false);

            string reply = await lines.ReadLineAsync(ct).ConfigureAwait(false)
                ?? throw new DatabentoLiveException(LiveFailureReason.ConnectionClosed, "The live gateway closed the connection before answering the authentication.");
            Dictionary<string, string> fields = ParseControlLine(reply);
            if(!fields.TryGetValue(SuccessKey, out string success))
            {
                throw new DatabentoLiveException(LiveFailureReason.GatewayError, "The live gateway's authentication reply has no success key: " + reply);
            }

            if(success != "1")
            {
                string error = fields.TryGetValue(ErrorKey, out string message) ? message : reply;
                LiveFailureReason reason = error.Contains("license", StringComparison.OrdinalIgnoreCase) ? LiveFailureReason.LicenseRequired : LiveFailureReason.AuthenticationFailed;
                throw new DatabentoLiveException(reason, "The live gateway refused the authentication: " + error);
            }

            this.SessionId = fields.TryGetValue(SessionIdKey, out string sessionId) ? sessionId : null;
            // with zstd the gateway compresses everything after its reply
            this.connectionRead = lines.RestOfStream();
            Stream data = this.options.Compression == DataCompression.Zstd ? Zstd.CreateDecompressor(this.connectionRead, leaveOpen: false) : this.connectionRead;
            this.records = new SilenceWatchdogStream(data, () => this.SilenceTimeout);
        }

        private string AuthRequest(string dataset, string challenge)
        {
            StringBuilder request = new StringBuilder()
                .Append("auth=").Append(CramReply(challenge, this.options.ApiKey))
                .Append("|dataset=").Append(dataset)
                .Append("|encoding=dbn|ts_out=0|compression=").Append(this.options.Compression.ToApiValue(nameof(this.options.Compression)))
                .Append("|client=").Append(this.options.UserAgent ?? DefaultUserAgent);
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
                int equals = pair.IndexOf('=');
                if(equals > 0)
                {
                    fields[pair.Substring(0, equals)] = pair.Substring(equals + 1);
                }
            }

            return fields;
        }

        private async Task SendSubscriptionAsync(string schema, string stypeIn, IReadOnlyList<string> symbols, DateTimeOffset? start, bool snapshot, CancellationToken ct)
        {
            this.ThrowIfNotOpen();
            CheckControlValue(schema, nameof(schema));
            CheckControlValue(stypeIn, nameof(stypeIn));
            ArgumentNullException.ThrowIfNull(symbols);
            if(symbols.Count == 0)
            {
                throw new ArgumentException("A subscription needs at least one symbol.", nameof(symbols));
            }

            foreach(string symbol in symbols)
            {
                CheckControlValue(symbol, nameof(symbols));
                if(symbol.Contains(',', StringComparison.Ordinal))
                {
                    throw new ArgumentException("A symbol cannot hold a ',', which separates the symbols of a subscription.", nameof(symbols));
                }
            }

            // a wait canceled here sends nothing, so the session is kept
            ct.ThrowIfCancellationRequested();
            await this.sending.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                await this.SendSubscriptionLockedAsync(schema, stypeIn, symbols, start, snapshot, ct).ConfigureAwait(false);
            }
            finally
            {
                this.sending.Release();
            }
        }

        /// <summary>Sends a subscription, under the send lock: its checks against the session's other subscriptions, its id and its requests are one step.</summary>
        private async Task SendSubscriptionLockedAsync(string schema, string stypeIn, IReadOnlyList<string> symbols, DateTimeOffset? start, bool snapshot, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            bool tbbo = string.Equals(schema, Schema.Tbbo, StringComparison.Ordinal);
            bool mbp1 = string.Equals(schema, Schema.Mbp1, StringComparison.Ordinal);
            if((tbbo && this.subscribedSchemas.Contains(Schema.Mbp1)) || (mbp1 && this.subscribedSchemas.Contains(Schema.Tbbo)))
            {
                throw new InvalidOperationException("A session cannot subscribe to both tbbo and mbp-1: up to DBN version 3 their records have the same type and cannot be told apart.");
            }

            // both set before sending, since the records may come at once after it; a send that fails closes the session, so neither outlives a subscription not sent
            this.subscribedSchemas.Add(schema);
            if(tbbo && this.decoder != null)
            {
                this.decoder.Mbp1RecordsAreTbbo = true;
            }

            StringBuilder prefix = new StringBuilder().Append("schema=").Append(schema).Append("|stype_in=").Append(stypeIn);
            if(start.HasValue)
            {
                long nanoseconds = (start.Value - DateTimeOffset.UnixEpoch).Ticks * 100;
                prefix.Append("|start=").Append(nanoseconds.ToString(CultureInfo.InvariantCulture));
            }

            prefix.Append("|id=").Append(this.subscriptionId.ToString(CultureInfo.InvariantCulture)).Append("|symbols=");
            this.subscriptionId++;
            for(int first = 0; first < symbols.Count; first += SymbolsPerRequest)
            {
                int count = Math.Min(SymbolsPerRequest, symbols.Count - first);
                StringBuilder line = new StringBuilder(prefix.ToString());
                for(int i = first; i < first + count; i++)
                {
                    line.Append(i == first ? string.Empty : ",").Append(symbols[i]);
                }

                line.Append("|snapshot=").Append(snapshot ? '1' : '0').Append("|is_last=").Append(first + count == symbols.Count ? '1' : '0');
                await this.WriteLineAsync(line.ToString(), ct).ConfigureAwait(false);
            }
        }

        private Task WriteLineAsync(string line, CancellationToken ct)
        {
            this.ThrowIfNotOpen();
            return this.WriteToConnectionAsync(line, ct);
        }

        /// <summary>
        /// Sends a control line. A send that fails or is canceled closes the session, as a failed read does: the gateway may hold part of the line, or part of a request split over several, so
        /// what it reads next is not known.
        /// </summary>
        private async Task WriteToConnectionAsync(string line, CancellationToken ct)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(line + "\n");
            try
            {
                await this.connection.WriteAsync(bytes, ct).ConfigureAwait(false);
                await this.connection.FlushAsync(ct).ConfigureAwait(false);
            }
            catch(Exception ex)
            {
                this.Close();
                ObjectDisposedException.ThrowIf(this.disposed, this);
                if(ex is OperationCanceledException)
                {
                    throw new OperationCanceledException("Sending to the live gateway was canceled, which closed the session.", ex, ct);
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
        private async ValueTask<T> ReadGuardedAsync<T>(Func<CancellationToken, ValueTask<T>> read, CancellationToken ct)
        {
            try
            {
                return await read(ct).ConfigureAwait(false);
            }
            catch(Exception ex) when(!(ex is DatabentoLiveException))
            {
                this.Close();
                ObjectDisposedException.ThrowIf(this.disposed, this);
                if(ex is TimeoutException)
                {
                    throw new DatabentoLiveException(
                        LiveFailureReason.HeartbeatTimeout,
                        "The live gateway sent nothing for " + this.SilenceTimeout + ", the heartbeat interval and 5 seconds, so the session is taken as dead.",
                        ex);
                }

                if(ex is OperationCanceledException)
                {
                    throw new OperationCanceledException("Reading the live session was canceled, which closed it.", ex, ct);
                }

                // a session closed by a failed send has its connection, or the decoder, disposed under the read
                if(ex is IOException || ex is ObjectDisposedException)
                {
                    throw new DatabentoLiveException(LiveFailureReason.ConnectionClosed, "The connection to the live gateway broke: " + ex.Message, ex);
                }

                // a record or a zstd frame cut short by the connection's end is the connection closing, not bad data
                if(ex is InvalidDataException && this.connectionRead != null && this.connectionRead.Ended)
                {
                    throw new DatabentoLiveException(LiveFailureReason.ConnectionClosed, "The live gateway closed the connection inside a record: " + ex.Message, ex);
                }

                throw;
            }
        }

        /// <summary>Runs a read of the session's stream that returns a task, as <see cref="StartAsync"/> reads the metadata, with the failures mapped as for the records.</summary>
        private async Task<T> ReadGuardedAsync<T>(Func<CancellationToken, Task<T>> read, CancellationToken ct)
        {
            return await this.ReadGuardedAsync(t => new ValueTask<T>(read(t)), ct).ConfigureAwait(false);
        }

        private void ThrowIfNotOpen()
        {
            ObjectDisposedException.ThrowIf(this.disposed, this);
            if(this.closed)
            {
                throw new InvalidOperationException("The live session is closed; a client holds one session.");
            }

            if(this.records == null)
            {
                throw new InvalidOperationException("Connect the client before using the session.");
            }
        }

        /// <summary>
        /// Closes the session; it may run on another thread than a read. The decoder is disposed here only when no enumeration of <see cref="ReadAllAsync"/> is under way, since it parses records
        /// in a pooled buffer its disposal returns; otherwise the enumeration disposes it as it ends, which the closed connection makes it do.
        /// </summary>
        private void Close()
        {
            bool disposeDecoder;
            lock(this.stateGate)
            {
                this.closed = true;
                disposeDecoder = !this.reading;
            }

            if(disposeDecoder)
            {
                this.decoder?.Dispose();
            }

            // the connection first, which ends a read in progress, so the decompressor under it can be disposed
            this.connection?.Dispose();
            this.records?.Dispose();
        }
    }
}
