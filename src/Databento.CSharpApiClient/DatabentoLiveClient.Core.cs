using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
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

            if(options.ConnectTimeout <= TimeSpan.Zero || options.AuthenticationTimeout <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(options), "ConnectTimeout and AuthenticationTimeout must be positive.");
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

        /// <summary>
        /// A control value goes in a <c>|</c>-joined, line-ended message, so it cannot be empty or hold either.
        /// </summary>
        internal static void CheckControlValue(string value, string paramName)
        {
            ArgumentNullException.ThrowIfNull(value, paramName);
            if(string.IsNullOrWhiteSpace(value) || value.IndexOfAny(new[] { '|', '\n', '\r' }) >= 0)
            {
                throw new ArgumentException("The value is empty or holds a '|' or a line break, which the gateway's control messages cannot carry.", paramName);
            }
        }

        /// <summary>
        /// The gateway of a dataset, as Databento's clients derive it: <c>GLBX.MDP3</c> is at <c>glbx-mdp3.lsg.databento.com</c>.
        /// </summary>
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

        /// <summary>
        /// Checks what a subscribe or an unsubscribe request says before anything is sent.
        /// </summary>
        private static void CheckRequest(string schema, string stypeIn, IReadOnlyList<string> symbols)
        {
            CheckControlValue(schema, nameof(schema));
            CheckControlValue(stypeIn, nameof(stypeIn));
            ArgumentNullException.ThrowIfNull(symbols);
            if(symbols.Count == 0)
            {
                throw new ArgumentException("The request needs at least one symbol.", nameof(symbols));
            }

            foreach(string symbol in symbols)
            {
                CheckControlValue(symbol, nameof(symbols));
                if(symbol.Contains(',', StringComparison.Ordinal))
                {
                    throw new ArgumentException("A symbol cannot hold a ',', which separates the symbols of a request.", nameof(symbols));
                }
            }
        }

        /// <summary>
        /// Checks that a symbol has its symbology's format. The gateway closes the connection over one that does not, and with it ends every other subscription of the session; one that has the
        /// format and does not resolve only brings an error record.
        /// </summary>
        private static void CheckSymbolFormat(string symbol, string stypeIn)
        {
            if(string.Equals(symbol, DatabentoConstants.AllSymbols, StringComparison.Ordinal))
            {
                return;
            }

            // the formats are those the gateway's errors name; live, it took NQ.C.0 as it does NQ.c.0, and refused nq.fut
            bool isWellFormed = stypeIn switch
            {
                SymbolTypes.Parent => HasRootAndSuffix(symbol, DatabentoConstants.FutureParentSuffix) || HasRootAndSuffix(symbol, DatabentoConstants.OptionParentSuffix)
                    || HasRootAndSuffix(symbol, DatabentoConstants.SpotParentSuffix),
                SymbolTypes.Continuous => Regex.IsMatch(symbol, @"^.+\.[cnv]\.[0-9]+\z", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase),
                SymbolTypes.InstrumentId => uint.TryParse(symbol, NumberStyles.None, CultureInfo.InvariantCulture, out _),
                _ => true,
            };
            if(!isWellFormed)
            {
                throw new ArgumentException(
                    "\"" + symbol + "\" is not a symbol of " + stypeIn + ", and the gateway ends a session over one: a parent is ROOT.FUT, ROOT.OPT or ROOT.SPOT, a continuous symbol ROOT.c.0 "
                    + "(or n or v, and another rank), and an instrument ID a number.",
                    "symbols");
            }
        }

        private static bool HasRootAndSuffix(string symbol, string suffix)
        {
            return symbol.Length > suffix.Length && symbol.EndsWith(suffix, StringComparison.Ordinal);
        }

        private async Task<int> SendSubscriptionAsync(string schema, string stypeIn, IReadOnlyList<string> symbols, DateTimeOffset? start, bool requestSnapshot, CancellationToken cancellationToken)
        {
            ObjectDisposedException.ThrowIf(this.isDisposed, this);
            CheckRequest(schema, stypeIn, symbols);
            foreach(string symbol in symbols)
            {
                CheckSymbolFormat(symbol, stypeIn);
            }

            // a wait canceled here sends nothing, so the session is kept
            cancellationToken.ThrowIfCancellationRequested();
            await this.sendLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                return await this.SendSubscriptionLockedAsync(schema, stypeIn, symbols, start, requestSnapshot, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                this.sendLock.Release();
            }
        }

        /// <summary>
        /// Sends a subscription, under the send lock: its checks against the client's other subscriptions, its ID and its requests are one step.
        /// </summary>
        private async Task<int> SendSubscriptionLockedAsync(
            string schema,
            string stypeIn,
            IReadOnlyList<string> symbols,
            DateTimeOffset? start,
            bool requestSnapshot,
            CancellationToken cancellationToken)
        {
            LiveSession currentSession = this.OpenSession();
            cancellationToken.ThrowIfCancellationRequested();
            bool isTbbo = string.Equals(schema, Schema.Tbbo, StringComparison.Ordinal);
            bool isMbp1 = string.Equals(schema, Schema.Mbp1, StringComparison.Ordinal);
            string sameTypeSchema = isTbbo ? Schema.Mbp1 : Schema.Tbbo;
            if((isTbbo || isMbp1) && (this.IsSubscribed(sameTypeSchema) || currentSession.SubscribedSchemas.Contains(sameTypeSchema)))
            {
                throw new InvalidOperationException(
                    "A session cannot subscribe to both tbbo and mbp-1, nor to one after unsubscribing from the other: up to DBN version 3 their records have the same type and cannot be told apart.");
            }

            // sent all the same, it would end the session: the gateway answers "Can't set subscription start time after starting session" and closes the connection
            if(start.HasValue && currentSession.IsStarted)
            {
                throw new InvalidOperationException("The session has started, and the gateway ends a session that is then sent a subscription with a start: subscribe with one before StartAsync.");
            }

            // the gateway would take it, and send each record once and replay from the older start; but it changes nothing a caller could not ask for the first time, so it is taken as a mistake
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
                Symbols = Array.AsReadOnly(symbols.ToArray()),
                Start = start,
                IsMadeWithSnapshot = requestSnapshot,
                SubscribedAt = this.GetUtcNow(),
                SentStart = start,
                SentOnSession = currentSession,
            };
            if(!string.Equals(stypeIn, SymbolTypes.Parent, StringComparison.Ordinal))
            {
                foreach(string symbol in subscription.Symbols.Where(symbol => !string.Equals(symbol, DatabentoConstants.AllSymbols, StringComparison.Ordinal)))
                {
                    this.symbolMappings[symbol] = null;
                }
            }

            await SendSubscriptionLinesAsync(currentSession, subscription, start, requestSnapshot, cancellationToken).ConfigureAwait(false);

            // kept only once it was sent whole: the caller of one that failed got the exception, and sends it again if it wants to
            this.subscriptions.Add(subscription);
            this.PublishActiveSubscriptions();
            if(start.HasValue)
            {
                this.replayTracker?.ExpectReplay(subscription);
            }

            return subscription.Id;
        }

        /// <summary>
        /// Sends an unsubscribe request, under the send lock, then takes the symbols off the client's subscriptions, so a reconnect does not send them again. A symbol ends each subscription to
        /// it in the same symbology, and each one to another symbol that last resolved to it.
        /// </summary>
        private async Task SendUnsubscriptionLockedAsync(string schema, string stypeIn, IReadOnlyList<string> symbols, CancellationToken cancellationToken)
        {
            LiveSession currentSession = this.OpenSession();
            cancellationToken.ThrowIfCancellationRequested();
            bool isEverySymbol = symbols.Contains(DatabentoConstants.AllSymbols, StringComparer.Ordinal);
            HashSet<string> requestedSymbols = new HashSet<string>(symbols, StringComparer.Ordinal);
            HashSet<string> subscribedSymbols = new HashSet<string>(StringComparer.Ordinal);
            HashSet<string> sessionSymbols = new HashSet<string>(StringComparer.Ordinal);
            Dictionary<LiveSubscription, IReadOnlyList<string>> remainingSymbols = new Dictionary<LiveSubscription, IReadOnlyList<string>>();
            foreach(LiveSubscription subscription in this.subscriptions.Where(subscription => string.Equals(subscription.Schema, schema, StringComparison.Ordinal)))
            {
                List<string> keptSymbols = new List<string>();
                foreach(string symbol in subscription.Symbols)
                {
                    string removingSymbol = isEverySymbol ? DatabentoConstants.AllSymbols : this.RemovingSymbol(subscription, symbol, stypeIn, requestedSymbols);
                    if(removingSymbol == null)
                    {
                        keptSymbols.Add(symbol);
                        continue;
                    }

                    subscribedSymbols.Add(removingSymbol);
                    if(subscription.SentOnSession == currentSession)
                    {
                        sessionSymbols.Add(removingSymbol);
                    }
                }

                if(keptSymbols.Count < subscription.Symbols.Count)
                {
                    remainingSymbols.Add(subscription, keptSymbols.AsReadOnly());
                }
            }

            string unknownSymbol = symbols.FirstOrDefault(symbol => !subscribedSymbols.Contains(symbol));
            if(unknownSymbol != null)
            {
                throw new InvalidOperationException(
                    "The client has no subscription to " + unknownSymbol + " (" + stypeIn + ") in " + schema + " to remove. One made in another symbology is known by it only once its "
                    + "symbol-mapping record was read, and a parent's contracts are removed only with the parent.");
            }

            // after ReconnectAsync, a subscription not sent again yet is unknown to the gateway, so it only leaves the list
            string[] sentSymbols = symbols.Distinct(StringComparer.Ordinal).Where(sessionSymbols.Contains).ToArray();
            if(sentSymbols.Length > 0)
            {
                currentSession.HasUnsubscribed = true;
                await SendInChunksAsync(currentSession, "unsubscribe|schema=" + schema + "|stype_in=" + stypeIn, sentSymbols, string.Empty, cancellationToken).ConfigureAwait(false);
            }

            // only once it was sent whole: the caller of one that failed got the exception, and the subscriptions stay as they were
            foreach(KeyValuePair<LiveSubscription, IReadOnlyList<string>> entry in remainingSymbols)
            {
                entry.Key.Symbols = entry.Value;
            }

            this.replayTracker?.NoteUnsubscribed(schema);
            if(!currentSession.IsStarted)
            {
                this.replayTracker?.ForgetUnsubscribedReplays();
            }

            this.subscriptions.RemoveAll(subscription => subscription.Symbols.Count == 0);
            this.PublishActiveSubscriptions();
        }

        /// <summary>
        /// Takes a symbol off the client's list without telling the gateway, so it can be subscribed again while an earlier subscription of it still holds there. The gateway sends each record once
        /// all the same, and resolves a continuous symbol anew.
        /// </summary>
        internal async Task ForgetSymbolAsync(string stypeIn, string symbol, CancellationToken cancellationToken)
        {
            await this.sendLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                foreach(LiveSubscription subscription in this.subscriptions.Where(subscription => string.Equals(subscription.STypeIn, stypeIn, StringComparison.Ordinal)))
                {
                    if(subscription.Symbols.Contains(symbol, StringComparer.Ordinal))
                    {
                        subscription.Symbols = Array.AsReadOnly(subscription.Symbols.Where(kept => !string.Equals(kept, symbol, StringComparison.Ordinal)).ToArray());
                    }
                }

                this.subscriptions.RemoveAll(subscription => subscription.Symbols.Count == 0);
                this.PublishActiveSubscriptions();
            }
            finally
            {
                this.sendLock.Release();
            }
        }

        /// <summary>
        /// Which of the symbols to unsubscribe ends a subscription's symbol, or <see langword="null"/> if none does.
        /// </summary>
        private string RemovingSymbol(LiveSubscription subscription, string symbol, string stypeIn, HashSet<string> requestedSymbols)
        {
            if(string.Equals(subscription.STypeIn, stypeIn, StringComparison.Ordinal))
            {
                return requestedSymbols.Contains(symbol) ? symbol : null;
            }

            // the gateway takes a parent subscription off only as a parent, and nothing else as one; with a contract subscribed by both, each removal ends its own subscription and the contract's
            // records go on until both are removed, so the list agrees with the gateway although it reports the first removal as an error
            if(string.Equals(subscription.STypeIn, SymbolTypes.Parent, StringComparison.Ordinal) || string.Equals(stypeIn, SymbolTypes.Parent, StringComparison.Ordinal))
            {
                return null;
            }

            if(!this.symbolMappings.TryGetValue(symbol, out SymbolMappingRecordDbn mapping) || mapping == null)
            {
                return null;
            }

            bool isById = string.Equals(stypeIn, SymbolTypes.InstrumentId, StringComparison.Ordinal);
            string resolvedSymbol = isById ? mapping.InstrumentId.ToString(CultureInfo.InvariantCulture) : mapping.STypeOutSymbol;
            return resolvedSymbol != null && requestedSymbols.Contains(resolvedSymbol) ? resolvedSymbol : null;
        }

        /// <summary>
        /// Makes the list <see cref="ActiveSubscriptions"/> gives, under the send lock.
        /// </summary>
        private void PublishActiveSubscriptions()
        {
            this.activeSubscriptions = Array.AsReadOnly(
                this.subscriptions
                    .Select(subscription => new LiveSubscriptionInfo(
                        subscription.Id,
                        subscription.Schema,
                        subscription.STypeIn,
                        subscription.Symbols,
                        subscription.Start,
                        subscription.IsMadeWithSnapshot))
                    .ToArray());
        }

        private bool IsSubscribed(string schema)
        {
            return this.subscriptions.Exists(subscription => string.Equals(subscription.Schema, schema, StringComparison.Ordinal));
        }

        /// <summary>
        /// Sends a subscription's requests.
        /// </summary>
        private static async Task SendSubscriptionLinesAsync(LiveSession targetSession, LiveSubscription subscription, DateTimeOffset? start, bool requestSnapshot, CancellationToken cancellationToken)
        {
            StringBuilder prefix = new StringBuilder().Append("schema=").Append(subscription.Schema).Append("|stype_in=").Append(subscription.STypeIn);
            if(start.HasValue)
            {
                long nanoseconds = (start.Value - DateTimeOffset.UnixEpoch).Ticks * 100;
                prefix.Append("|start=").Append(nanoseconds.ToString(CultureInfo.InvariantCulture));
            }

            prefix.Append("|id=").Append(subscription.Id.ToString(CultureInfo.InvariantCulture));
            targetSession.SubscribedSchemas.Add(subscription.Schema);
            await SendInChunksAsync(targetSession, prefix.ToString(), subscription.Symbols, requestSnapshot ? "|snapshot=1" : "|snapshot=0", cancellationToken).ConfigureAwait(false);
        }

        /// <summary>
        /// Sends a request for the symbols in as many lines as it takes, 500 symbols in each, the last one marked so.
        /// </summary>
        private static async Task SendInChunksAsync(LiveSession targetSession, string prefix, IReadOnlyList<string> symbols, string suffix, CancellationToken cancellationToken)
        {
            for(int firstSymbolIndex = 0; firstSymbolIndex < symbols.Count; firstSymbolIndex += SymbolsPerRequest)
            {
                int requestSymbolCount = Math.Min(SymbolsPerRequest, symbols.Count - firstSymbolIndex);
                StringBuilder line = new StringBuilder(prefix).Append("|symbols=");
                for(int i = firstSymbolIndex; i < firstSymbolIndex + requestSymbolCount; ++i)
                {
                    line.Append(i == firstSymbolIndex ? string.Empty : ",").Append(symbols[i]);
                }

                line.Append(suffix).Append("|is_last=").Append(firstSymbolIndex + requestSymbolCount == symbols.Count ? '1' : '0');
                await targetSession.SendLineAsync(line.ToString(), cancellationToken).ConfigureAwait(false);
            }
        }

        /// <summary>
        /// The client's session, which must be connected and open.
        /// </summary>
        private LiveSession OpenSession()
        {
            ObjectDisposedException.ThrowIf(this.isDisposed, this);
            LiveSession currentSession = this.session ?? throw new InvalidOperationException("Connect the client before using the session.");
            currentSession.ThrowIfNotOpen();
            return currentSession;
        }

        /// <summary>
        /// Makes a session, puts it in the place of the client's last one and connects it, so a <see cref="Dispose"/> meanwhile closes it.
        /// </summary>
        private async Task<LiveSession> ConnectSessionAsync(CancellationToken cancellationToken)
        {
            LiveSession newSession;
            lock(this.stateLock)
            {
                ObjectDisposedException.ThrowIf(this.isDisposed, this);
                newSession = new LiveSession(this.options, () => this.SilenceTimeout, () => this.GetUtcNow());
                this.session = newSession;
            }

            this.replayTracker?.BeginSession();
            await newSession.ConnectAsync(this.openConnection, this.options.GatewayHost ?? GatewayHostOf(this.Dataset), this.Dataset, cancellationToken).ConfigureAwait(false);
            return newSession;
        }
    }
}
