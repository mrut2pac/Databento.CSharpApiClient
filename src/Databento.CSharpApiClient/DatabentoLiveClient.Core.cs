using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Sockets;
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

        // the gateway closes connections that come faster, and asks for a second between them
        private static readonly TimeSpan LeastReconnectDelay = TimeSpan.FromSeconds(1);
        private static readonly TimeSpan LongestReconnectDelay = TimeSpan.FromDays(1);

        private static void ValidateOptions(DatabentoLiveOptions options)
        {
            if(string.IsNullOrWhiteSpace(options.ApiKey))
            {
                throw new ArgumentException("ApiKey needs to be specified, otherwise the gateway refuses the session.", nameof(options));
            }

            if(options.ApiKey.Length < LiveSession.ApiKeyBucketLength || options.ApiKey.IndexOfAny(new[] { '|', '\n', '\r' }) >= 0)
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

            if(options.MaxReconnectAttempts < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(options), options.MaxReconnectAttempts, "MaxReconnectAttempts must be at least 1.");
            }

            if(options.ReconnectBaseDelay < LeastReconnectDelay || options.MaxReconnectDelay < options.ReconnectBaseDelay || options.MaxReconnectDelay > LongestReconnectDelay)
            {
                throw new ArgumentOutOfRangeException(nameof(options), "ReconnectBaseDelay must be at least 1 second, and MaxReconnectDelay from it to 1 day.");
            }

            if(!Enum.IsDefined(options.ReconnectReplay) || !Enum.IsDefined(options.ReconnectSnapshot))
            {
                throw new ArgumentOutOfRangeException(nameof(options), "ReconnectReplay or ReconnectSnapshot is not one of its enum's values.");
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

        private static async Task<Stream> ConnectTcpAsync(string host, int port, CancellationToken cancellationToken)
        {
            Socket socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                await socket.ConnectAsync(host, port, cancellationToken).ConfigureAwait(false);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        }

        private async Task SendSubscriptionAsync(string schema, string stypeIn, IReadOnlyList<string> symbols, DateTimeOffset? start, bool requestSnapshot, CancellationToken cancellationToken)
        {
            ObjectDisposedException.ThrowIf(this.isDisposed, this);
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
            cancellationToken.ThrowIfCancellationRequested();
            await this.sendLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                await this.SendSubscriptionLockedAsync(schema, stypeIn, symbols, start, requestSnapshot, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                this.sendLock.Release();
            }
        }

        /// <summary>Sends a subscription, under the send lock: its checks against the client's other subscriptions, its ID and its requests are one step.</summary>
        private async Task SendSubscriptionLockedAsync(string schema, string stypeIn, IReadOnlyList<string> symbols, DateTimeOffset? start, bool requestSnapshot, CancellationToken cancellationToken)
        {
            LiveSession currentSession = this.OpenSession();
            cancellationToken.ThrowIfCancellationRequested();
            bool isTbbo = string.Equals(schema, Schema.Tbbo, StringComparison.Ordinal);
            bool isMbp1 = string.Equals(schema, Schema.Mbp1, StringComparison.Ordinal);
            if((isTbbo && this.IsSubscribed(Schema.Mbp1)) || (isMbp1 && this.IsSubscribed(Schema.Tbbo)))
            {
                throw new InvalidOperationException("A session cannot subscribe to both tbbo and mbp-1: up to DBN version 3 their records have the same type and cannot be told apart.");
            }

            if(start.HasValue && currentSession.IsStarted)
            {
                throw new InvalidOperationException("The session has started, and the gateway replays nothing for a subscription made after that: subscribe with a start before StartAsync.");
            }

            foreach(LiveSubscription existingSubscription in this.subscriptions)
            {
                if(string.Equals(existingSubscription.Schema, schema, StringComparison.Ordinal) && string.Equals(existingSubscription.STypeIn, stypeIn, StringComparison.Ordinal))
                {
                    string duplicateSymbol = existingSubscription.Symbols.Intersect(symbols, StringComparer.Ordinal).FirstOrDefault();
                    if(duplicateSymbol != null)
                    {
                        throw new InvalidOperationException("The client has subscribed to " + duplicateSymbol + " in " + schema + " already; after ReconnectAsync, ResubscribeAsync sends it again.");
                    }
                }
            }

            // set before sending, since the records may come at once after it; a send that fails closes the session, so it does not outlive a subscription not sent
            if(isTbbo)
            {
                currentSession.ReadMbp1RecordsAsTbbo();
            }

            LiveSubscription subscription = new LiveSubscription
            {
                Id = this.nextSubscriptionId++,
                Schema = schema,
                STypeIn = stypeIn,
                Symbols = symbols.ToArray(),
                Start = start,
                Snapshot = requestSnapshot,
                SubscribedAt = this.GetUtcNow(),
                SentStart = start,
                SentOnSession = currentSession,
            };
            await SendSubscriptionLinesAsync(currentSession, subscription, start, requestSnapshot, cancellationToken).ConfigureAwait(false);

            // kept only once it was sent whole: the caller of one that failed got the exception, and sends it again if it wants to
            this.subscriptions.Add(subscription);
            if(start.HasValue)
            {
                this.replayTracker?.ExpectReplay(subscription);
            }
        }

        private bool IsSubscribed(string schema)
        {
            return this.subscriptions.Exists(subscription => string.Equals(subscription.Schema, schema, StringComparison.Ordinal));
        }

        /// <summary>Sends a subscription's requests, 500 symbols in each, the last one marked so.</summary>
        private static async Task SendSubscriptionLinesAsync(LiveSession targetSession, LiveSubscription subscription, DateTimeOffset? start, bool requestSnapshot, CancellationToken cancellationToken)
        {
            StringBuilder prefix = new StringBuilder().Append("schema=").Append(subscription.Schema).Append("|stype_in=").Append(subscription.STypeIn);
            if(start.HasValue)
            {
                long nanoseconds = (start.Value - DateTimeOffset.UnixEpoch).Ticks * 100;
                prefix.Append("|start=").Append(nanoseconds.ToString(CultureInfo.InvariantCulture));
            }

            prefix.Append("|id=").Append(subscription.Id.ToString(CultureInfo.InvariantCulture)).Append("|symbols=");
            IReadOnlyList<string> symbols = subscription.Symbols;
            for(int firstSymbolIndex = 0; firstSymbolIndex < symbols.Count; firstSymbolIndex += SymbolsPerRequest)
            {
                int requestSymbolCount = Math.Min(SymbolsPerRequest, symbols.Count - firstSymbolIndex);
                StringBuilder line = new StringBuilder(prefix.ToString());
                for(int i = firstSymbolIndex; i < firstSymbolIndex + requestSymbolCount; i++)
                {
                    line.Append(i == firstSymbolIndex ? string.Empty : ",").Append(symbols[i]);
                }

                line.Append("|snapshot=").Append(requestSnapshot ? '1' : '0').Append("|is_last=").Append(firstSymbolIndex + requestSymbolCount == symbols.Count ? '1' : '0');
                await targetSession.SendLineAsync(line.ToString(), cancellationToken).ConfigureAwait(false);
            }
        }

        /// <summary>The client's session, which must be connected and open.</summary>
        private LiveSession OpenSession()
        {
            ObjectDisposedException.ThrowIf(this.isDisposed, this);
            LiveSession currentSession = this.session ?? throw new InvalidOperationException("Connect the client before using the session.");
            currentSession.ThrowIfNotOpen();
            return currentSession;
        }

        /// <summary>Makes a session, puts it in the place of the client's last one and connects it, so a <see cref="Dispose"/> meanwhile closes it.</summary>
        private async Task<LiveSession> ConnectSessionAsync(CancellationToken cancellationToken)
        {
            LiveSession newSession;
            lock(this.stateLock)
            {
                ObjectDisposedException.ThrowIf(this.isDisposed, this);
                newSession = new LiveSession(this.options, () => this.SilenceTimeout, () => this.GetUtcNow());
                this.session = newSession;
            }

            await newSession.ConnectAsync(this.openConnection, this.options.GatewayHost ?? GatewayHostOf(this.Dataset), this.Dataset, cancellationToken).ConfigureAwait(false);
            return newSession;
        }
    }
}
