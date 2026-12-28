namespace Databento.CSharpApiClient.Exceptions
{
    /// <summary>
    /// Why a live session failed, as <see cref="DatabentoLiveException.Reason"/> gives it.
    /// </summary>
    public enum LiveFailureReason
    {
        /// <summary>
        /// The account's license does not cover what was asked: the gateway refused the login for a dataset without a live license, or sent a "Not authorized for" error record for a schema
        /// the license does not cover, then closed the connection. Retrying does not help.
        /// </summary>
        LicenseRequired = 1,

        /// <summary>
        /// The gateway refused the authentication for another reason, such as a wrong or deactivated API key.
        /// </summary>
        AuthenticationFailed = 2,

        /// <summary>
        /// Nothing at all was read for the heartbeat interval and 5 seconds more, so the session is taken as dead.
        /// </summary>
        HeartbeatTimeout = 3,

        /// <summary>
        /// The connection ended or broke, during the handshake or while reading; after a fatal error record the message names the record's.
        /// </summary>
        ConnectionClosed = 4,

        /// <summary>
        /// The gateway sent something the protocol does not allow, such as an authentication reply without a <c>success</c> key.
        /// </summary>
        GatewayError = 5,

        /// <summary>
        /// The gateway does not know a symbol given to <see cref="DatabentoLiveQuoteSource.SubscribeQuotesAsync"/>. The session goes on. <see cref="DatabentoLiveClient"/> gives an
        /// <see cref="DataModel.Dbn.ErrorRecordDbn"/> instead.
        /// </summary>
        SymbolNotResolved = 6,
    }
}
