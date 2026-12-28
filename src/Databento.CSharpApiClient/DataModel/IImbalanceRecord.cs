using System;

namespace Databento.CSharpApiClient.DataModel
{
    /// <summary>
    /// An auction imbalance a venue publishes before an opening or closing auction (<c>imbalance</c>). Implemented by <see cref="Json.ImbalanceRecordJson"/> and <see cref="Dbn.ImbalanceRecordDbn"/>.
    /// A character code the venue doesn't set reads as <c>'\0'</c>.
    /// </summary>
    public interface IImbalanceRecord : IRecord
    {
        /// <summary>
        /// Gets the time Databento received the message, in UTC; <see langword="null"/> when undefined.
        /// </summary>
        DateTime? TsReceivedUtc { get; }

        /// <summary>
        /// Gets the reference price the quantities are given at; <see langword="null"/> when the venue sent none.
        /// </summary>
        double? RefPrice { get; }

        /// <summary>
        /// Gets the scheduled auction time as the venue sends it; <see langword="null"/> when the venue doesn't set it. NYSE venues send the exchange-local time, e.g. 16:00 for the close,
        /// although it reads as UTC.
        /// </summary>
        DateTime? AuctionTime { get; }

        /// <summary>
        /// Gets the price the continuous book would clear at; <see langword="null"/> when the venue sent none.
        /// </summary>
        double? ContinuousBookClearingPrice { get; }

        /// <summary>
        /// Gets the price auction interest alone would clear at; <see langword="null"/> when the venue sent none.
        /// </summary>
        double? AuctionInterestClearingPrice { get; }

        /// <summary>
        /// Gets the short-sale-restriction filling price; <see langword="null"/> when the venue sent none.
        /// </summary>
        double? SsrFillingPrice { get; }

        /// <summary>
        /// Gets the indicative match price; <see langword="null"/> when the venue sent none.
        /// </summary>
        double? IndicativeMatchPrice { get; }

        /// <summary>
        /// Gets the auction's upper price collar; <see langword="null"/> when the venue sent none.
        /// </summary>
        double? UpperCollar { get; }

        /// <summary>
        /// Gets the auction's lower price collar; <see langword="null"/> when the venue sent none.
        /// </summary>
        double? LowerCollar { get; }

        /// <summary>
        /// Gets the quantity paired at the reference price.
        /// </summary>
        uint PairedQty { get; }

        /// <summary>
        /// Gets the total imbalance quantity at the reference price.
        /// </summary>
        uint TotalImbalanceQty { get; }

        /// <summary>
        /// Gets the market order imbalance quantity at the reference price.
        /// </summary>
        uint MarketImbalanceQty { get; }

        /// <summary>
        /// Gets the quantity left unpaired at the reference price.
        /// </summary>
        uint UnpairedQty { get; }

        /// <summary>
        /// Gets the venue's auction type code.
        /// </summary>
        char AuctionType { get; }

        /// <summary>
        /// Gets the side of the imbalance, as the venue codes it (e.g. <c>'N'</c> for no imbalance).
        /// </summary>
        char Side { get; }

        /// <summary>
        /// Gets the venue's auction status code.
        /// </summary>
        byte AuctionStatus { get; }

        /// <summary>
        /// Gets the venue's freeze status code.
        /// </summary>
        byte FreezeStatus { get; }

        /// <summary>
        /// Gets the number of times the auction has been extended.
        /// </summary>
        byte NumExtensions { get; }

        /// <summary>
        /// Gets the side of the unpaired quantity.
        /// </summary>
        char UnpairedSide { get; }

        /// <summary>
        /// Gets the venue's significant imbalance code.
        /// </summary>
        char SignificantImbalance { get; }
    }
}
