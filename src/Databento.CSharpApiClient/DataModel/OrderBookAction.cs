namespace Databento.CSharpApiClient.DataModel
{
    /// <summary>
    /// Order-book action codes as published in DBN messages, with DBN's own names and values (<c>Action</c> in the DBN source). The underlying byte value equals the ASCII character sent.
    /// </summary>
    public enum OrderBookAction : byte
    {
#pragma warning disable IDE0055
        /// <summary>
        /// The client's own value, not DBN's: a JSON record without an action, or with one DBN does not define.
        /// </summary>
        Unknown =    0,

        /// <summary>
        /// A new order was added to the book ('A').
        /// </summary>
        Add =        (byte)'A',

        /// <summary>
        /// An existing order was modified ('M').
        /// </summary>
        Modify =     (byte)'M',

        /// <summary>
        /// The order book was cleared ('R').
        /// </summary>
        Clear =      (byte)'R',

        /// <summary>
        /// An order was fully or partially filled ('F').
        /// </summary>
        Fill =       (byte)'F',

        /// <summary>
        /// A trade occurred ('T').
        /// </summary>
        Trade =      (byte)'T',

        /// <summary>
        /// An order was canceled, in whole or in part ('C').
        /// </summary>
        Cancel =     (byte)'C',

        /// <summary>
        /// No action: the record carries state without changing the book ('N').
        /// </summary>
        None =       (byte)'N',
    }
}
