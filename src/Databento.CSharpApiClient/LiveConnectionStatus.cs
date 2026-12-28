namespace Databento.CSharpApiClient
{
    /// <summary>
    /// Whether a <see cref="DatabentoLiveQuoteFeed"/> or a <see cref="DatabentoLiveQuoteStream"/> is connected to the gateway.
    /// </summary>
    public enum LiveConnectionStatus
    {
        /// <summary>
        /// The feed has no session: it has not connected yet, or lost its connection.
        /// </summary>
        Disconnected = 0,

        /// <summary>
        /// The feed has a session. After a loss, the totals are being worked out again.
        /// </summary>
        Connected = 1,
    }
}
