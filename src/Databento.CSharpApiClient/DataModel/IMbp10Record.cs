using System;
using System.Collections.Generic;

namespace Databento.CSharpApiClient.DataModel
{
    /// <summary>
    /// A venue's order book event with the top ten price levels after the event (<c>mbp-10</c>). Implemented by <see cref="Json.Mbp10RecordJson"/> and <see cref="Dbn.Mbp10RecordDbn"/>.
    /// </summary>
    public interface IMbp10Record : IRecord
    {
        /// <summary>
        /// Gets the price of the event; <see langword="null"/> when it has none, such as a book clear.
        /// </summary>
        double? Price { get; }

        /// <summary>
        /// Gets the quantity of the event.
        /// </summary>
        uint Size { get; }

        /// <summary>
        /// Gets the order book action of the event.
        /// </summary>
        OrderBookAction Action { get; }

        /// <summary>
        /// Gets the side of the event.
        /// </summary>
        TradeAggressor Side { get; }

        /// <summary>
        /// Gets the message info flags.
        /// </summary>
        MessageInfoBits Flags { get; }

        /// <summary>
        /// Gets the book level the event changed.
        /// </summary>
        byte Depth { get; }

        /// <summary>
        /// Gets the time Databento received the message, in UTC; <see langword="null"/> when undefined.
        /// </summary>
        DateTime? TsReceivedUtc { get; }

        /// <summary>
        /// Gets the nanoseconds between the venue sending the message and Databento receiving it.
        /// </summary>
        int TsInDelta { get; }

        /// <summary>
        /// Gets the venue's message sequence number.
        /// </summary>
        uint Sequence { get; }

        /// <summary>
        /// Gets the book's price levels after the event, the best first: ten in a record the API sends, empty, never <see langword="null"/>, when the record holds none.
        /// </summary>
        IReadOnlyList<IBookLevel> Levels { get; }
    }
}
