namespace Databento.CSharpApiClient.DataModel.Dbn
{
    /// <summary>
    /// What a live gateway's error record (<see cref="ErrorRecordDbn"/>) reports, with DBN's own names and values (<c>ErrorCode</c> in the DBN source). DBN's unset code (255) has no member:
    /// the record's <see cref="ErrorRecordDbn.Code"/> is <see langword="null"/> for it, as the gateway sends it for a schema the license does not cover.
    /// </summary>
    public enum LiveErrorCode : byte
    {
        /// <summary>
        /// Authentication failed.
        /// </summary>
        AuthFailed = 1,

        /// <summary>
        /// The user account or API key was deactivated.
        /// </summary>
        ApiKeyDeactivated = 2,

        /// <summary>
        /// The user has more connections open than allowed.
        /// </summary>
        ConnectionLimitExceeded = 3,

        /// <summary>
        /// A symbol of a subscription failed to resolve, or one to unsubscribe could not be removed: it does not resolve, is not subscribed, or another active subscription uses it. The session goes
        /// on, and so do the request's other symbols. Only for a symbol without its symbology's format, which the live client refuses to send, does the gateway close the connection.
        /// </summary>
        SymbolResolutionFailed = 4,

        /// <summary>
        /// A subscription request was refused for a reason other than symbol resolution, such as a start time outside the replay window or one given after the session started; the
        /// gateway then closes the connection. It is also sent for an unsubscribe request to a schema with no active subscription, after which the session goes on.
        /// </summary>
        InvalidSubscription = 5,

        /// <summary>
        /// An error occurred in the gateway.
        /// </summary>
        InternalError = 6,

        /// <summary>
        /// The gateway skipped records of a slow reader so it could catch up.
        /// </summary>
        SkippedRecordsAfterSlowReading = 7,

        /// <summary>
        /// The data for a replay subscription is no longer kept, and the schema does not allow skipping records.
        /// </summary>
        ReplayDataAgedOut = 8,
    }
}
