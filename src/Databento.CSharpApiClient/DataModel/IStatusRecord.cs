using System;

namespace Databento.CSharpApiClient.DataModel
{
    /// <summary>
    /// A change of an instrument's trading status, such as a halt or the start of trading (<c>status</c>). Implemented by <see cref="Json.StatusRecordJson"/> and <see cref="Dbn.StatusRecordDbn"/>.
    /// </summary>
    public interface IStatusRecord : IRecord
    {
        /// <summary>
        /// Gets the time Databento received the message, in UTC; <see langword="null"/> when undefined.
        /// </summary>
        DateTime? TsReceivedUtc { get; }

        /// <summary>
        /// Gets the status action, as Databento numbers them.
        /// </summary>
        ushort Action { get; }

        /// <summary>
        /// Gets the reason for the status change, as Databento numbers them.
        /// </summary>
        ushort Reason { get; }

        /// <summary>
        /// Gets the trading event the change belongs to, as Databento numbers them.
        /// </summary>
        ushort TradingEvent { get; }

        /// <summary>
        /// Gets whether the instrument is trading; <see langword="null"/> when the venue doesn't say (<c>~</c>).
        /// </summary>
        bool? IsTrading { get; }

        /// <summary>
        /// Gets whether the instrument is quoting; <see langword="null"/> when the venue doesn't say (<c>~</c>).
        /// </summary>
        bool? IsQuoting { get; }

        /// <summary>
        /// Gets whether short selling is restricted; <see langword="null"/> when the venue doesn't say (<c>~</c>).
        /// </summary>
        bool? IsShortSellRestricted { get; }
    }
}
