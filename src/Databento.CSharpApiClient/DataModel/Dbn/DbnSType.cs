namespace Databento.CSharpApiClient.DataModel.Dbn
{
    /// <summary>
    /// DBN symbol-type discriminator used in <see cref="DbnMetadata"/> (<c>stype_in</c> / <c>stype_out</c>), with DBN's own names and values (<c>SType</c> in the DBN source).
    /// The text form each member's summary gives is the one a request names it by, as <see cref="SymbolTypes"/> holds the ones the API takes.
    /// </summary>
    public enum DbnSType : byte
    {
        /// <summary>
        /// No symbol type: DBN's null (0xFF), as the metadata of a stream without one carries it.
        /// </summary>
        Null = 0xFF,

        /// <summary>
        /// Databento's numeric instrument ID (<c>instrument_id</c>).
        /// </summary>
        InstrumentId = 0,

        /// <summary>
        /// The venue's own symbol (<c>raw_symbol</c>).
        /// </summary>
        RawSymbol = 1,

        /// <summary>
        /// A deprecated symbology, kept for reading old data (<c>smart</c>); <see cref="Continuous"/> and <see cref="Parent"/> replace it.
        /// </summary>
        Smart = 2,

        /// <summary>
        /// A continuous contract, such as <c>ES.c.0</c> (<c>continuous</c>).
        /// </summary>
        Continuous = 3,

        /// <summary>
        /// A parent symbol, standing for every instrument under it, such as <c>ES.FUT</c> (<c>parent</c>).
        /// </summary>
        Parent = 4,

        /// <summary>
        /// The symbol in Nasdaq Integrated's suffix convention (<c>nasdaq_symbol</c>).
        /// </summary>
        NasdaqSymbol = 5,

        /// <summary>
        /// The symbol in CMS's suffix convention (<c>cms_symbol</c>).
        /// </summary>
        CmsSymbol = 6,

        /// <summary>
        /// An International Securities Identification Number, ISO 6166 (<c>isin</c>).
        /// </summary>
        Isin = 7,

        /// <summary>
        /// A US national security identifier (<c>us_code</c>).
        /// </summary>
        UsCode = 8,

        /// <summary>
        /// A Bloomberg composite global ID (<c>bbg_comp_id</c>).
        /// </summary>
        BbgCompId = 9,

        /// <summary>
        /// A Bloomberg composite ticker (<c>bbg_comp_ticker</c>).
        /// </summary>
        BbgCompTicker = 10,

        /// <summary>
        /// A Financial Instrument Global Identifier, FIGI (<c>figi</c>).
        /// </summary>
        Figi = 11,

        /// <summary>
        /// A FIGI ticker (<c>figi_ticker</c>).
        /// </summary>
        FigiTicker = 12,

        /// <summary>
        /// Databento's listing ID (<c>listing_id</c>).
        /// </summary>
        ListingId = 13,

        /// <summary>
        /// Databento's issuer ID (<c>issuer_id</c>).
        /// </summary>
        IssuerId = 14,

        /// <summary>
        /// Databento's security ID (<c>security_id</c>).
        /// </summary>
        SecurityId = 15,
    }
}
