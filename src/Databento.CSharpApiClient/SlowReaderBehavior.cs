using System;

namespace Databento.CSharpApiClient
{
    /// <summary>
    /// What the live gateway does when a session reads its records more slowly than the gateway sends them.
    /// </summary>
    public enum SlowReaderBehavior
    {
        /// <summary>
        /// The gateway sends a slow-reader warning, a system record, and keeps every record, which can leave the session further and further behind.
        /// </summary>
        Warn = 0,

        /// <summary>
        /// The gateway skips records to catch up, and says so with an error record; the gateway's default.
        /// It skips only mbp-1, mbp-10, cmbp-1 and the bbo and cbbo schemas, and keeps every record of the others.
        /// </summary>
        Skip = 1,
    }

    /// <summary>
    /// The gateway's own names of the <see cref="SlowReaderBehavior"/> values.
    /// </summary>
    internal static class SlowReaderBehaviorValues
    {
        /// <summary>
        /// Gives the value's name as the gateway's <c>slow_reader_behavior</c> parameter takes it.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="behavior"/> is not a <see cref="SlowReaderBehavior"/>.</exception>
        public static string ToGatewayValue(this SlowReaderBehavior behavior)
        {
            return behavior switch
            {
                SlowReaderBehavior.Warn => "warn",
                SlowReaderBehavior.Skip => "skip",
                _ => throw new ArgumentOutOfRangeException(nameof(behavior), behavior, "SlowReaderBehavior is not a SlowReaderBehavior."),
            };
        }
    }
}
