using System;

using Databento.CSharpApiClient.Exceptions;

namespace Databento.CSharpApiClient.Live
{
    /// <summary>
    /// Which failures of a live session are worth another attempt, and how long to wait before it.
    /// </summary>
    internal static class LiveRetryPolicy
    {
        /// <summary>
        /// Whether a started session's failure is one to reconnect after: the connection dropped or went silent, and not because the gateway ended the session with an error.
        /// </summary>
        public static bool IsConnectionLoss(LiveSession failedSession, Exception failure)
        {
            return !failedSession.EndedByError
                && failure is DatabentoLiveException live
                && (live.Reason == LiveFailureReason.ConnectionClosed || live.Reason == LiveFailureReason.HeartbeatTimeout);
        }

        /// <summary>
        /// Whether an attempt's failure is worth another attempt. A refused login or a missing license is not: connecting again brings the same answer.
        /// </summary>
        public static bool IsRetriable(Exception failure)
        {
            return failure is TimeoutException
                || (failure is DatabentoLiveException live
                    && (live.Reason == LiveFailureReason.ConnectionClosed || live.Reason == LiveFailureReason.HeartbeatTimeout || live.Reason == LiveFailureReason.GatewayError));
        }

        /// <summary>
        /// The wait before an attempt, the first being 1: the base delay doubled each time up to the maximum, and up to a quarter more at random.
        /// </summary>
        public static TimeSpan DelayBeforeAttempt(DatabentoLiveOptions options, int attempt)
        {
            double doubledMilliseconds = options.ReconnectBaseDelay.TotalMilliseconds * Math.Pow(2, attempt - 1);
            double cappedMilliseconds = Math.Min(doubledMilliseconds, options.MaxReconnectDelay.TotalMilliseconds);
            return TimeSpan.FromMilliseconds(cappedMilliseconds * (1 + (Random.Shared.NextDouble() / 4)));
        }

        /// <summary>
        /// Whether a failed session held longer than the longest delay, so the attempts are counted anew. A silent session is closed only after the silence was waited out, which is no time it held.
        /// </summary>
        public static bool HasHeld(LiveSession failedSession, Exception failure, TimeSpan silenceTimeout, DatabentoLiveOptions options)
        {
            TimeSpan silentTime = failure is DatabentoLiveException live && live.Reason == LiveFailureReason.HeartbeatTimeout ? silenceTimeout : TimeSpan.Zero;
            return failedSession.ClosedAt - failedSession.StartedAt - silentTime > options.MaxReconnectDelay;
        }
    }
}
