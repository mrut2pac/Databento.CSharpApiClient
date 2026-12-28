using System;

namespace Databento.CSharpApiClient.Exceptions
{
    /// <summary>
    /// Thrown by <see cref="DatabentoLiveClient"/> and the live quotes when a live session fails: the gateway refused it, went silent, closed the connection or broke the protocol. <see cref="Reason"/> says
    /// which, so a caller can tell a missing license, which retrying does not cure, from a dropped connection, which it may.
    /// </summary>
    public sealed class DatabentoLiveException : Exception
    {
        /// <summary>
        /// Initializes a new instance with the given reason and message.
        /// </summary>
        /// <param name="reason">Why the session failed.</param>
        /// <param name="message">Description of the failure, with the gateway's own message when it sent one.</param>
        public DatabentoLiveException(LiveFailureReason reason, string message)
            : base(message)
        {
            this.Reason = reason;
        }

        /// <summary>
        /// Initializes a new instance with the given reason, message and underlying cause.
        /// </summary>
        /// <param name="reason">Why the session failed.</param>
        /// <param name="message">Description of the failure.</param>
        /// <param name="innerException">The exception that triggered this failure, such as the connection's.</param>
        public DatabentoLiveException(LiveFailureReason reason, string message, Exception innerException)
            : base(message, innerException)
        {
            this.Reason = reason;
        }

        /// <summary>
        /// Why the session failed.
        /// </summary>
        public LiveFailureReason Reason { get; }
    }
}
