using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

using Databento.CSharpApiClient.DataModel.Dbn;
using Databento.CSharpApiClient.Live;

namespace Databento.CSharpApiClient
{
    /// <summary>
    /// A client of Databento's Live API, one session at a time, after the official C++ client's <c>LiveBlocking</c>: <see cref="ConnectAsync"/> to a dataset's gateway, which authenticates, then
    /// <see cref="SubscribeAsync"/> as often as needed, <see cref="StartAsync"/>, and read the session's records, of every subscribed schema in one stream, with <see cref="ReadAllAsync"/>.
    /// Data records carry their contract's raw symbol, from the symbol-mapping records the gateway sends before them.
    /// </summary>
    /// <remarks>
    /// The client is thread-safe: subscriptions and the start from several threads are sent one at a time, also while <see cref="ReadAllAsync"/> is being read, and <see cref="Dispose"/> from
    /// another thread ends a read in progress; one enumeration of <see cref="ReadAllAsync"/> reads at a time. A session that fails, or whose reading is canceled, is closed. The client then
    /// opens another by <see cref="ReconnectAsync"/>, or by itself after a dropped connection when <see cref="DatabentoLiveOptions.AutoReconnect"/> is set; a disposed client cannot be used again.
    /// </remarks>
    public sealed partial class DatabentoLiveClient : IDisposable, IAsyncDisposable
    {
        /// <summary>
        /// A subscription's start that asks for everything the gateway still holds, about the last 24 hours, sent as <c>start=0</c>: <see cref="DateTimeOffset.UnixEpoch"/>.
        /// </summary>
        public static readonly DateTimeOffset ReplayWindowStart = DateTimeOffset.UnixEpoch;

        /// <summary>
        /// The latest start nanoseconds since the epoch hold in a <see cref="long"/>, in April 2262.
        /// </summary>
        private static readonly DateTimeOffset LatestStart = DateTimeOffset.UnixEpoch.AddTicks(long.MaxValue / 100);

        private const int MinHeartbeatSeconds = 5;
        private const int MaxHeartbeatSeconds = 1800;
        private static readonly TimeSpan GatewayHeartbeatInterval = TimeSpan.FromSeconds(30);
        private static readonly TimeSpan HeartbeatGrace = TimeSpan.FromSeconds(5);

        private readonly DatabentoLiveOptions options;
        private readonly Func<string, int, CancellationToken, Task<Stream>> openConnection;
        private readonly List<LiveSubscription> subscriptions = new List<LiveSubscription>();
        private readonly object stateLock = new object();

        // one control request at a time: a subscription's lines, or start_session with its check, reach the gateway whole and in order
        private readonly SemaphoreSlim sendLock = new SemaphoreSlim(1, 1);
        private LiveSession session;
        private int nextSubscriptionId;

        // what each symbol subscribed by itself, not as a parent, last resolved to, or null until its mapping was read; the reader sets it while a caller may be unsubscribing
        private readonly ConcurrentDictionary<string, SymbolMappingRecordDbn> symbolMappings = new ConcurrentDictionary<string, SymbolMappingRecordDbn>(StringComparer.Ordinal);

        // what ActiveSubscriptions gives: made anew whenever the subscriptions change and never changed itself, so any thread can read it
        private volatile IReadOnlyList<LiveSubscriptionInfo> activeSubscriptions = Array.Empty<LiveSubscriptionInfo>();
        private bool isReading;
        private bool isDisposed;

        /// <summary>
        /// Initializes a client with the given options, which are checked and copied here, so later changes to them do not reach it; it connects only when <see cref="ConnectAsync"/> is called.
        /// </summary>
        /// <param name="options">Authentication, gateway and session settings.</param>
        /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
        /// <exception cref="ArgumentException">The API key is missing or too short to be one, or the user agent holds a <c>|</c> or a line break.</exception>
        /// <exception cref="ArgumentOutOfRangeException">
        /// The heartbeat interval is not whole seconds from 5 to 1800, the port is not one, a timeout is not positive, or a reconnect setting is out of its range.
        /// </exception>
        public DatabentoLiveClient(DatabentoLiveOptions options)
            : this(options, ConnectTcpAsync)
        {
        }

        /// <summary>
        /// Initializes a client that opens its connection with <paramref name="openConnection"/>, which the tests give a fake gateway's stream.
        /// </summary>
        internal DatabentoLiveClient(DatabentoLiveOptions options, Func<string, int, CancellationToken, Task<Stream>> openConnection)
        {
            ArgumentNullException.ThrowIfNull(options);

            // a copy, so options changed after this are neither used nor left unchecked
            this.options = options.Clone();
            this.openConnection = openConnection;
            ValidateOptions(this.options);
            this.replayTracker = this.options.ReconnectReplay == ReconnectReplay.FromLastRecord ? new LiveReplayTracker() : null;
            this.SilenceTimeout = (this.options.HeartbeatInterval ?? GatewayHeartbeatInterval) + HeartbeatGrace;
        }

        /// <summary>
        /// Gets the dataset of the session, once <see cref="ConnectAsync"/> has been called.
        /// </summary>
        public string Dataset { get; private set; }

        /// <summary>
        /// Gets the session's ID, as the gateway gave it on authenticating; <see langword="null"/> before, and while a reconnect has not authenticated yet.
        /// </summary>
        public string SessionId => this.session?.SessionId;

        /// <summary>
        /// Gets the DBN metadata the gateway sent on <see cref="StartAsync"/>. Its <see cref="DbnMetadata.Start"/> is the session's start for live subscriptions, and a replay's start for a
        /// replay: <see cref="DateTimeOffset.MinValue"/>, as DBN's 0 reads, for one from <see cref="ReplayWindowStart"/>.
        /// </summary>
        public DbnMetadata Metadata { get; private set; }

        /// <summary>
        /// Gets the subscriptions a reconnect sends again, in the order they were made, without what was unsubscribed since. Each call gives the list as it then is, which later changes leave
        /// alone, so any thread may read it.
        /// </summary>
        public IReadOnlyList<LiveSubscriptionInfo> ActiveSubscriptions => this.activeSubscriptions;

        /// <summary>
        /// Gets the client's last session, open or closed, or <see langword="null"/> before it connects; the quote feed asks it how it ended.
        /// </summary>
        internal LiveSession LastSession => this.session;

        /// <summary>
        /// Gets or sets how long reading may find nothing at all before the session is taken as dead: the heartbeat interval and 5 seconds; the tests shorten it.
        /// </summary>
        internal TimeSpan SilenceTimeout { get; set; }

        /// <summary>
        /// Gets or sets the client's clock, which the tests replace.
        /// </summary>
        internal Func<DateTimeOffset> GetUtcNow { get; set; } = () => DateTimeOffset.UtcNow;

        /// <summary>
        /// Closes the connection. A read in progress ends with <see cref="ObjectDisposedException"/>.
        /// </summary>
        public void Dispose()
        {
            LiveSession currentSession;
            lock(this.stateLock)
            {
                this.isDisposed = true;
                currentSession = this.session;
            }

            this.disposeCancellation.Cancel();
            currentSession?.Dispose();
        }

        /// <summary>
        /// Closes the connection, as <see cref="Dispose"/> does.
        /// </summary>
        public ValueTask DisposeAsync()
        {
            this.Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
