using System;

namespace Databento.CSharpApiClient
{
    /// <summary>
    /// What <see cref="DatabentoLiveQuoteSource.ConnectionStatusChanged"/> tells of a connection lost or made.
    /// </summary>
    public sealed class LiveConnectionStatusChangedEventArgs : EventArgs
    {
        /// <summary>
        /// Initializes the event's data.
        /// </summary>
        /// <param name="status">The new status.</param>
        /// <param name="failure">What ended the connection, or <see langword="null"/> when it was made.</param>
        /// <param name="lastHeardAt">When the gateway was last heard from.</param>
        /// <param name="isReconnecting">Whether the feed goes on to reconnect by itself.</param>
        public LiveConnectionStatusChangedEventArgs(LiveConnectionStatus status, Exception failure, DateTimeOffset? lastHeardAt, bool isReconnecting)
        {
            this.Status = status;
            this.Failure = failure;
            this.LastHeardAt = lastHeardAt;
            this.IsReconnecting = isReconnecting;
        }

        /// <summary>
        /// Gets the new status.
        /// </summary>
        public LiveConnectionStatus Status { get; }

        /// <summary>
        /// Gets what ended the connection; <see langword="null"/> for <see cref="LiveConnectionStatus.Connected"/>.
        /// </summary>
        public Exception Failure { get; }

        /// <summary>
        /// Gets when the session was last heard from, by this machine's clock: the lost one's, or for <see cref="LiveConnectionStatus.Connected"/> that of the session before.
        /// <see langword="null"/> if nothing was ever read.
        /// </summary>
        public DateTimeOffset? LastHeardAt { get; }

        /// <summary>
        /// Gets whether the feed goes on to reconnect by itself. <see langword="false"/> with <see cref="LiveConnectionStatus.Disconnected"/> means that it stays disconnected until
        /// <see cref="DatabentoLiveQuoteSource.ReconnectAsync"/> is called.
        /// </summary>
        public bool IsReconnecting { get; }
    }
}
