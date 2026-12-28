namespace Databento.CSharpApiClient
{
    /// <summary>
    /// Whether a reconnected live session asks the gateway for the records sent while it was disconnected.
    /// </summary>
    public enum ReconnectReplay
    {
        /// <summary>
        /// The subscriptions go on with live records only, and those sent while disconnected are lost.
        /// </summary>
        None = 0,

        /// <summary>
        /// Each subscription made without a snapshot replays from its schema's last record, and the records already read are left out, so the caller reads each one once.
        /// For outages up to 23 hours. A record that comes more than a second behind another instrument's of its schema may still be missed, and so may a bar that began over 23 hours ago.
        /// </summary>
        FromLastRecord = 1,
    }
}
