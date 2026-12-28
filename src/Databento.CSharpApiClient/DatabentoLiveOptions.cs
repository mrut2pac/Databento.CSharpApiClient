using System;

namespace Databento.CSharpApiClient
{
    /// <summary>
    /// Configuration options of the live client, <see cref="DatabentoLiveClient"/>, passed at construction time, when they are checked.
    /// </summary>
    public sealed class DatabentoLiveOptions
    {
        /// <summary>
        /// Databento API key the session authenticates with. Required.
        /// </summary>
        public string ApiKey { get; set; }

        /// <summary>
        /// Name the client gives the gateway, sent as <c>client=</c> in the authentication request. Defaults to <c>DatabentoLiveClient/1.0</c>.
        /// </summary>
        public string UserAgent { get; set; } = DatabentoConstants.DefaultLiveUserAgent;

        /// <summary>
        /// Host of the Live Subscription Gateway; <see langword="null"/> (the default) derives it from the dataset as Databento's clients do: <c>GLBX.MDP3</c> connects to
        /// <c>glbx-mdp3.lsg.databento.com</c>.
        /// </summary>
        public string GatewayHost { get; set; }

        /// <summary>
        /// TCP port of the Live Subscription Gateway. Defaults to 13000.
        /// </summary>
        public int GatewayPort { get; set; } = 13000;

        /// <summary>
        /// How often the gateway sends a heartbeat when it has nothing else to send, sent as <c>heartbeat_interval_s</c>: whole seconds from 5 to 1800. Default: <see langword="null"/>, the
        /// gateway's own, 30 seconds. A session that reads nothing at all for this long and 5 seconds more is taken as dead, and reading it fails with
        /// <see cref="Exceptions.LiveFailureReason.HeartbeatTimeout"/>.
        /// </summary>
        public TimeSpan? HeartbeatInterval { get; set; }

        /// <summary>
        /// Whether heartbeat system records are given to the caller. Default: <see langword="false"/>, so they are read and dropped; other system records are always given.
        /// </summary>
        public bool DeliverHeartbeats { get; set; }

        /// <summary>
        /// What the gateway does when the client reads more slowly than it sends, sent as <c>slow_reader_behavior</c> only when set. Default: <see langword="null"/>, the gateway's own,
        /// which skips records of mbp-1, mbp-10, cmbp-1 and the bbo and cbbo schemas to catch up, and says so with an error record; set <see cref="SlowReaderBehavior.Warn"/> to keep every record.
        /// </summary>
        public SlowReaderBehavior? SlowReaderBehavior { get; set; }

        /// <summary>
        /// The compression the session's data is asked for in, sent as <c>compression=</c>: with <see cref="DataCompression.Zstd"/> the gateway compresses everything after the handshake, the
        /// metadata and the records, and the client decompresses it as it reads. Default: <see cref="DataCompression.None"/>.
        /// </summary>
        public DataCompression Compression { get; set; } = DataCompression.None;

        /// <summary>
        /// Longest wait for the TCP connection to the gateway. Default: 10 seconds.
        /// </summary>
        public TimeSpan ConnectTimeout { get; set; } = TimeSpan.FromSeconds(10);

        /// <summary>
        /// Longest wait for the whole authentication, from the gateway's greeting to its reply. Default: 30 seconds.
        /// </summary>
        public TimeSpan AuthenticationTimeout { get; set; } = TimeSpan.FromSeconds(30);

        /// <summary>
        /// Whether <see cref="DatabentoLiveClient.ReadAllAsync"/> connects again by itself when the connection drops or goes silent, sends the subscriptions again and reads on, raising
        /// <see cref="DatabentoLiveClient.Reconnected"/>. Default: <see langword="false"/>, so the failure is thrown. A session the gateway ended with an error is not retried.
        /// </summary>
        public bool AutoReconnect { get; set; }

        /// <summary>
        /// Most attempts to connect again before the last failure is thrown, counted anew once a session has held longer than <see cref="MaxReconnectDelay"/>.
        /// Default: 60, about half an hour at the default delays, which outlasts the gateways' weekly restart.
        /// </summary>
        public int MaxReconnectAttempts { get; set; } = 60;

        /// <summary>
        /// Wait before the first attempt to connect again, doubled for each one after it. Default: 1 second, also the least, since the gateway refuses connections that come too fast.
        /// Up to a quarter more is added at random, so that clients dropped together do not come back together.
        /// </summary>
        public TimeSpan ReconnectBaseDelay { get; set; } = TimeSpan.FromSeconds(1);

        /// <summary>
        /// Longest wait before an attempt to connect again, before the random part is added. Default: 30 seconds.
        /// </summary>
        public TimeSpan MaxReconnectDelay { get; set; } = TimeSpan.FromSeconds(30);

        /// <summary>
        /// Whether the records sent while disconnected are replayed after a reconnect, automatic or by <see cref="DatabentoLiveClient.ResubscribeAsync"/>.
        /// Default: <see cref="ReconnectReplay.None"/>, so they are lost.
        /// </summary>
        public ReconnectReplay ReconnectReplay { get; set; } = ReconnectReplay.None;

        /// <summary>
        /// Whether subscriptions made with a snapshot ask for a new one after a reconnect, automatic or by <see cref="DatabentoLiveClient.ResubscribeAsync"/>.
        /// Default: <see cref="ReconnectSnapshot.Resend"/>.
        /// </summary>
        public ReconnectSnapshot ReconnectSnapshot { get; set; } = ReconnectSnapshot.Resend;

        /// <summary>
        /// A copy of these options, which a client keeps, so changes made to these after the client was built do not reach it. Every property is copied, those added later too; a shallow copy is
        /// a whole one while every property is immutable, which a mutable one added later would need a deep copy for.
        /// </summary>
        internal DatabentoLiveOptions Clone()
        {
            return (DatabentoLiveOptions)this.MemberwiseClone();
        }
    }
}
