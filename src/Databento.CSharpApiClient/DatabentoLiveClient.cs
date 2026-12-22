using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

using Databento.CSharpApiClient.DataModel.Dbn;
using Databento.CSharpApiClient.Live;

namespace Databento.CSharpApiClient
{
    /// <summary>
    /// One session of Databento's Live API, after the official C++ client's <c>LiveBlocking</c>: <see cref="ConnectAsync"/> to a dataset's gateway, which authenticates, then
    /// <see cref="SubscribeAsync"/> as often as needed, <see cref="StartAsync"/>, and read the session's records, of every subscribed schema in one stream, with <see cref="ReadAllAsync"/>.
    /// Data records carry their contract's raw symbol, from the symbol-mapping records the gateway sends before them.
    /// </summary>
    /// <remarks>
    /// The client is thread-safe: subscriptions and the start from several threads are sent one at a time, also while <see cref="ReadAllAsync"/> is being read, and <see cref="Dispose"/> from
    /// another thread ends a read in progress; one enumeration of <see cref="ReadAllAsync"/> reads at a time. A session that fails, or whose reading is canceled, is closed; a closed or
    /// disposed client cannot be used again.
    /// </remarks>
    public sealed partial class DatabentoLiveClient : IDisposable, IAsyncDisposable
    {
        /// <summary>
        /// A subscription's start that asks for everything the gateway still holds, about the last 24 hours, sent as <c>start=0</c>: <see cref="DateTimeOffset.UnixEpoch"/>.
        /// </summary>
        public static readonly DateTimeOffset ReplayWindowStart = DateTimeOffset.UnixEpoch;

        /// <summary>The latest start nanoseconds since the epoch hold in a <see cref="long"/>, in April 2262.</summary>
        private static readonly DateTimeOffset LatestStart = DateTimeOffset.UnixEpoch.AddTicks(long.MaxValue / 100);

        private const int MinHeartbeatSeconds = 5;
        private const int MaxHeartbeatSeconds = 1800;
        private const int ApiKeyBucketLength = 5;
        private static readonly TimeSpan GatewayHeartbeatInterval = TimeSpan.FromSeconds(30);
        private static readonly TimeSpan HeartbeatGrace = TimeSpan.FromSeconds(5);

        // the handshake's keys the client reads, from lines of key=value pairs joined by '|'
        private const string CramKey = "cram";
        private const string ErrorKey = "error";
        private const string SuccessKey = "success";
        private const string SessionIdKey = "session_id";

        private readonly DatabentoLiveOptions options;
        private readonly Func<string, int, CancellationToken, Task<Stream>> connect;
        private readonly HashSet<string> subscribedSchemas = new HashSet<string>(StringComparer.Ordinal);
        private readonly object stateGate = new object();

        // one control request at a time: a subscription's lines, or start_session with its check, reach the gateway whole and in order
        private readonly SemaphoreSlim sending = new SemaphoreSlim(1, 1);
        private Stream connection;
        private LiveConnectionReadStream connectionRead;
        private Stream records;
        private LiveDbnDecoder decoder;
        private int subscriptionId;
        private bool reading;
        private bool closed;
        private bool disposed;

        /// <summary>
        /// Initializes a client with the given options, which are checked and copied here, so later changes to them do not reach it; it connects only when <see cref="ConnectAsync"/> is called.
        /// </summary>
        /// <param name="options">Authentication, gateway and session settings.</param>
        /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
        /// <exception cref="ArgumentException">The API key is missing or too short to be one, or the user agent holds a <c>|</c> or a line break.</exception>
        /// <exception cref="ArgumentOutOfRangeException">The heartbeat interval is not whole seconds from 5 to 1800, the port is not one, or a timeout is not positive.</exception>
        public DatabentoLiveClient(DatabentoLiveOptions options)
            : this(options, ConnectTcpAsync)
        {
        }

        /// <summary>
        /// Initializes a client that opens its connection with <paramref name="connect"/>, which the tests give a fake gateway's stream.
        /// </summary>
        internal DatabentoLiveClient(DatabentoLiveOptions options, Func<string, int, CancellationToken, Task<Stream>> connect)
        {
            ArgumentNullException.ThrowIfNull(options);

            // a copy, so options changed after this are neither used nor left unchecked
            this.options = new DatabentoLiveOptions
            {
                ApiKey = options.ApiKey,
                UserAgent = options.UserAgent,
                GatewayHost = options.GatewayHost,
                GatewayPort = options.GatewayPort,
                HeartbeatInterval = options.HeartbeatInterval,
                DeliverHeartbeats = options.DeliverHeartbeats,
                SlowReaderBehavior = options.SlowReaderBehavior,
                Compression = options.Compression,
                ConnectTimeout = options.ConnectTimeout,
                AuthTimeout = options.AuthTimeout,
            };
            this.connect = connect;
            ValidateOptions(this.options);
            this.SilenceTimeout = (this.options.HeartbeatInterval ?? GatewayHeartbeatInterval) + HeartbeatGrace;
        }

        /// <summary>Gets the dataset of the session, once <see cref="ConnectAsync"/> has been called.</summary>
        public string Dataset { get; private set; }

        /// <summary>Gets the session's ID, as the gateway gave it on authenticating.</summary>
        public string SessionId { get; private set; }

        /// <summary>
        /// Gets the DBN metadata the gateway sent on <see cref="StartAsync"/>. Its <see cref="DbnMetadata.Start"/> is the session's start for live subscriptions, and a replay's start for a
        /// replay: <see cref="DateTimeOffset.MinValue"/>, as DBN's 0 reads, for one from <see cref="ReplayWindowStart"/>.
        /// </summary>
        public DbnMetadata Metadata { get; private set; }

        /// <summary>Gets or sets how long reading may find nothing at all before the session is taken as dead: the heartbeat interval and 5 seconds; the tests shorten it.</summary>
        internal TimeSpan SilenceTimeout { get; set; }

        /// <summary>Closes the connection. A read in progress ends with <see cref="ObjectDisposedException"/>.</summary>
        public void Dispose()
        {
            this.disposed = true;
            this.Close();
        }

        /// <summary>Closes the connection, as <see cref="Dispose"/> does.</summary>
        public ValueTask DisposeAsync()
        {
            this.Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
