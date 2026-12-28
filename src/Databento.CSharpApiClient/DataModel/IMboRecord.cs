using System;

namespace Databento.CSharpApiClient.DataModel
{
    /// <summary>
    /// One order book event for one order: an add, cancel, modify, clear, trade or fill (<c>mbo</c>). Implemented by <see cref="Json.MboRecordJson"/> and <see cref="Dbn.MboRecordDbn"/>.
    /// </summary>
    public interface IMboRecord : IRecord
    {
        /// <summary>
        /// Gets the order ID the venue assigned.
        /// </summary>
        ulong OrderId { get; }

        /// <summary>
        /// Gets the order price; <see langword="null"/> when the event has none, such as a book clear.
        /// </summary>
        double? Price { get; }

        /// <summary>
        /// Gets the order quantity.
        /// </summary>
        uint Size { get; }

        /// <summary>
        /// Gets the message info flags.
        /// </summary>
        MessageInfoBits Flags { get; }

        /// <summary>
        /// Gets the channel the event was published on.
        /// </summary>
        ushort ChannelId { get; }

        /// <summary>
        /// Gets the order book action of the event.
        /// </summary>
        OrderBookAction Action { get; }

        /// <summary>
        /// Gets the side of the order.
        /// </summary>
        TradeAggressor Side { get; }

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
    }
}
