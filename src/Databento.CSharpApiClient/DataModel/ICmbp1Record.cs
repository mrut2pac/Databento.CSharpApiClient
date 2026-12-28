using System;

namespace Databento.CSharpApiClient.DataModel
{
    /// <summary>
    /// An order book event with the consolidated best bid and offer across venues after it (<c>cmbp-1</c>). Implemented by <see cref="Json.Cmbp1RecordJson"/> and <see cref="Dbn.Cmbp1RecordDbn"/>.
    /// </summary>
    public interface ICmbp1Record : IRecord
    {
        /// <summary>
        /// Gets the price of the event; <see langword="null"/> when it has none.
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
        /// Gets the time Databento received the message, in UTC; <see langword="null"/> when undefined.
        /// </summary>
        DateTime? TsReceivedUtc { get; }

        /// <summary>
        /// Gets the nanoseconds between the venue sending the message and Databento receiving it.
        /// </summary>
        int TsInDelta { get; }

        /// <summary>
        /// Gets the best bid price; <see langword="null"/> when nobody is bidding.
        /// </summary>
        double? BidPrice { get; }

        /// <summary>
        /// Gets the best ask price; <see langword="null"/> when nobody is offering.
        /// </summary>
        double? AskPrice { get; }

        /// <summary>
        /// Gets the quantity bid at the best bid.
        /// </summary>
        uint BidSize { get; }

        /// <summary>
        /// Gets the quantity offered at the best ask.
        /// </summary>
        uint AskSize { get; }

        /// <summary>
        /// Gets the publisher of the best bid.
        /// </summary>
        ushort BidPublisherId { get; }

        /// <summary>
        /// Gets the publisher of the best ask.
        /// </summary>
        ushort AskPublisherId { get; }
    }
}
