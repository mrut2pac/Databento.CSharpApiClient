using System;

namespace Databento.CSharpApiClient
{
    /// <summary>
    /// What <see cref="DatabentoLiveClient.Reconnected"/> tells of an automatic reconnect: how long the client was disconnected, and whether records were lost.
    /// </summary>
    public sealed class LiveReconnectedEventArgs : EventArgs
    {
        /// <summary>
        /// Initializes the event's data.
        /// </summary>
        /// <param name="failedAt">When the session before failed.</param>
        /// <param name="resumedAt">When the new session started.</param>
        /// <param name="attemptCount">Attempts made since a session last held.</param>
        /// <param name="isGapReplayed">Whether the gateway replays the records sent in between.</param>
        /// <param name="isSnapshotResent">Whether snapshots were asked for again.</param>
        public LiveReconnectedEventArgs(DateTimeOffset failedAt, DateTimeOffset resumedAt, int attemptCount, bool isGapReplayed, bool isSnapshotResent)
        {
            this.FailedAt = failedAt;
            this.ResumedAt = resumedAt;
            this.AttemptCount = attemptCount;
            this.IsGapReplayed = isGapReplayed;
            this.IsSnapshotResent = isSnapshotResent;
        }

        /// <summary>
        /// When the client found the session before failed, by this machine's clock. After a silent connection that is up to the heartbeat interval and 5 seconds later than the last record.
        /// </summary>
        public DateTimeOffset FailedAt { get; }

        /// <summary>
        /// When the new session started, by this machine's clock.
        /// </summary>
        public DateTimeOffset ResumedAt { get; }

        /// <summary>
        /// The attempts made so far, this one included, counted from the last session that held longer than <see cref="DatabentoLiveOptions.MaxReconnectDelay"/>.
        /// </summary>
        public int AttemptCount { get; }

        /// <summary>
        /// Whether the records sent while disconnected are replayed, before the live ones. <see langword="false"/> when they are lost: <see cref="DatabentoLiveOptions.ReconnectReplay"/> is
        /// <see cref="ReconnectReplay.None"/>, the outage was longer than 23 hours, or it refused the replay. Subscriptions made with a snapshot do not count.
        /// </summary>
        public bool IsGapReplayed { get; }

        /// <summary>
        /// Whether the gateway sends new snapshots, so the caller should reset its order books before the records that follow.
        /// </summary>
        public bool IsSnapshotResent { get; }
    }
}
