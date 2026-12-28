namespace Databento.CSharpApiClient
{
    /// <summary>
    /// Whether a reconnected live session asks again for the snapshot of the subscriptions made with one.
    /// </summary>
    public enum ReconnectSnapshot
    {
        /// <summary>
        /// The gateway sends a new snapshot of each order book, then live records, so the caller can rebuild its books.
        /// </summary>
        Resend = 0,

        /// <summary>
        /// The subscriptions go on with live records only.
        /// </summary>
        None = 1,
    }
}
