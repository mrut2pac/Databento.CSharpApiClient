namespace Databento.CSharpApiClient
{
    /// <summary>
    /// Values of Databento's APIs that several parts of the library use, and its callers may need. Datasets, schemas and symbologies have classes of their own: <see cref="Datasets"/>,
    /// <see cref="DataModel.Schema"/> and <see cref="DataModel.SymbolTypes"/>.
    /// </summary>
    public static class DatabentoConstants
    {
        /// <summary>
        /// The symbol that stands for every symbol of a dataset, given as the only one of a request.
        /// </summary>
        public const string AllSymbols = "ALL_SYMBOLS";

        /// <summary>
        /// What a parent symbol of futures ends with, such as <c>ES.FUT</c>.
        /// </summary>
        public const string FutureParentSuffix = ".FUT";

        /// <summary>
        /// What a parent symbol of options ends with, such as <c>SPY.OPT</c>.
        /// </summary>
        public const string OptionParentSuffix = ".OPT";

        /// <summary>
        /// What a parent symbol of spot instruments ends with, after the root as in the other two.
        /// </summary>
        public const string SpotParentSuffix = ".SPOT";

        /// <summary>
        /// The historical API's method that returns records.
        /// </summary>
        internal const string TimeseriesGetRange = "timeseries.get_range";

        /// <summary>
        /// The <c>User-Agent</c> of the historical clients when the options name none.
        /// </summary>
        internal const string DefaultHistoricalUserAgent = "DatabentoClient/1.0";

        /// <summary>
        /// The name the live client gives the gateway when the options name none.
        /// </summary>
        internal const string DefaultLiveUserAgent = "DatabentoLiveClient/1.0";

        /// <summary>
        /// Says that a request without symbols is refused, as one silently meaning the whole dataset would be a costly surprise.
        /// </summary>
        internal const string SymbolRequired = "At least one symbol is required. Pass \"" + AllSymbols + "\" explicitly to request the whole dataset.";

        /// <summary>
        /// DBN's price of a field that has none, in its units of 1e-9.
        /// </summary>
        internal const long UndefinedPrice = long.MaxValue;

        /// <summary>
        /// DBN's timestamp of a field that has none, in nanoseconds.
        /// </summary>
        internal const ulong UndefinedTimestamp = ulong.MaxValue;

        /// <summary>
        /// DBN's code of a system or error record that names none.
        /// </summary>
        internal const byte UnsetRecordCode = 255;
    }
}
