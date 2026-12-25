using System;

namespace Databento.CSharpApiClient
{
    /// <summary>What <see cref="DatabentoLiveQuoteFeed.ConnectionStatusChanged"/> tells of a connection lost or made.</summary>
    public sealed class LiveConnectionStatusChangedEventArgs : EventArgs
    {
        /// <summary>
        /// Initializes the event's data.
        /// </summary>
        /// <param name="status">The new status.</param>
        /// <param name="failure">What ended the connection, or <see langword="null"/> when it was made.</param>
        /// <param name="lastHeardAt">When the gateway was last heard from.</param>
        public LiveConnectionStatusChangedEventArgs(LiveConnectionStatus status, Exception failure, DateTimeOffset? lastHeardAt)
        {
            this.Status = status;
            this.Failure = failure;
            this.LastHeardAt = lastHeardAt;
        }

        /// <summary>Gets the new status.</summary>
        public LiveConnectionStatus Status { get; }

        /// <summary>Gets what ended the connection; <see langword="null"/> for <see cref="LiveConnectionStatus.Connected"/>.</summary>
        public Exception Failure { get; }

        /// <summary>
        /// Gets when the session was last heard from, by this machine's clock: the lost one's, or for <see cref="LiveConnectionStatus.Connected"/> that of the session before.
        /// <see langword="null"/> if nothing was ever read.
        /// </summary>
        public DateTimeOffset? LastHeardAt { get; }
    }
}
