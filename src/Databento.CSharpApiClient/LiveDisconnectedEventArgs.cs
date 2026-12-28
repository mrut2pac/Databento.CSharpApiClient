using System;

namespace Databento.CSharpApiClient
{
    /// <summary>
    /// What <see cref="DatabentoLiveClient.Disconnected"/> tells of a session that failed.
    /// </summary>
    public sealed class LiveDisconnectedEventArgs : EventArgs
    {
        /// <summary>
        /// Initializes the event's data.
        /// </summary>
        /// <param name="failure">What ended the session.</param>
        /// <param name="lastHeardAt">When the gateway was last heard from.</param>
        /// <param name="isReconnecting">Whether the client reconnects by itself.</param>
        public LiveDisconnectedEventArgs(Exception failure, DateTimeOffset? lastHeardAt, bool isReconnecting)
        {
            this.Failure = failure;
            this.LastHeardAt = lastHeardAt;
            this.IsReconnecting = isReconnecting;
        }

        /// <summary>
        /// Gets what ended the session, which reading throws unless the client reconnects.
        /// </summary>
        public Exception Failure { get; }

        /// <summary>
        /// Gets when the session was last heard from, by this machine's clock, or <see langword="null"/> if nothing was read from it.
        /// </summary>
        public DateTimeOffset? LastHeardAt { get; }

        /// <summary>
        /// Gets whether the client now tries to reconnect (<see cref="DatabentoLiveOptions.AutoReconnect"/>). <see cref="DatabentoLiveClient.Reconnected"/> follows if it does; if its attempts run
        /// out, reading throws the last one's failure.
        /// </summary>
        public bool IsReconnecting { get; }
    }
}
