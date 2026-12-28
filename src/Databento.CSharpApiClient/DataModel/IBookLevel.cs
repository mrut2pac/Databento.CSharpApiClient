namespace Databento.CSharpApiClient.DataModel
{
    /// <summary>
    /// One price level of a venue's order book, its bid and ask side, as <see cref="IMbp10Record.Levels"/> holds them.
    /// Implemented by <see cref="Json.Mbp1LevelJson"/> and <see cref="Dbn.Mbp1LevelDbn"/>.
    /// </summary>
    public interface IBookLevel
    {
        /// <summary>
        /// Gets the bid price; <see langword="null"/> when nobody is bidding at this level.
        /// </summary>
        double? BidPrice { get; }

        /// <summary>
        /// Gets the ask price; <see langword="null"/> when nobody is offering at this level.
        /// </summary>
        double? AskPrice { get; }

        /// <summary>
        /// Gets the quantity bid at this level.
        /// </summary>
        uint BidSize { get; }

        /// <summary>
        /// Gets the quantity offered at this level.
        /// </summary>
        uint AskSize { get; }

        /// <summary>
        /// Gets the number of bid orders at this level.
        /// </summary>
        uint BidCount { get; }

        /// <summary>
        /// Gets the number of ask orders at this level.
        /// </summary>
        uint AskCount { get; }
    }
}
