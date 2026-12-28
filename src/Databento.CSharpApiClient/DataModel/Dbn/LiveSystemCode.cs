namespace Databento.CSharpApiClient.DataModel.Dbn
{
    /// <summary>
    /// What a live gateway's system record (<see cref="SystemRecordDbn"/>) reports, with DBN's own names and values (<c>SystemCode</c> in the DBN source). DBN's unset code (255) has no member:
    /// the record's <see cref="SystemRecordDbn.Code"/> is <see langword="null"/> for it.
    /// </summary>
    public enum LiveSystemCode : byte
    {
        /// <summary>
        /// Sent when no other record was, to show the connection is still open.
        /// </summary>
        Heartbeat = 0,

        /// <summary>
        /// The gateway accepted a subscription request.
        /// </summary>
        SubscriptionAck = 1,

        /// <summary>
        /// The gateway found the session falling behind real time.
        /// </summary>
        SlowReaderWarning = 2,

        /// <summary>
        /// A replay subscription caught up with real-time data.
        /// </summary>
        ReplayCompleted = 3,

        /// <summary>
        /// Every record of an interval-based schema, such as <c>ohlcv-1s</c>, was sent for the interval ending at the record's <c>ts_event</c>.
        /// </summary>
        EndOfInterval = 4,

        /// <summary>
        /// The gateway processed an unsubscribe request: the symbols removed send nothing after it. Those it could not remove were reported before it, each in a
        /// <see cref="LiveErrorCode.SymbolResolutionFailed"/> error record.
        /// </summary>
        UnsubscribeAck = 5,
    }
}
