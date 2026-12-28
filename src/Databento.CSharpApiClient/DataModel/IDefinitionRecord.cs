using System;

namespace Databento.CSharpApiClient.DataModel
{
    /// <summary>
    /// An instrument's definition: its symbol, class, expiration, strike, tick size, limits and, for a multi-leg instrument, one of its legs (<c>definition</c>).
    /// Implemented by <see cref="Json.DefinitionRecordJson"/> and <see cref="Dbn.DefinitionRecordDbn"/>.
    /// </summary>
    /// <remarks>
    /// An undefined price, multiplier or timestamp reads as <see langword="null"/>, and so does an empty text or character code.
    /// An integer the venue doesn't set reads as the largest value of its type, as the venue sends it. The JSON encoding carries every field, but the API sends DBN definitions in two layouts:
    /// the <c>Leg*</c> fields exist only in the newer one, and <see cref="TradingReferencePrice"/>, <see cref="TradingReferenceDate"/>,
    /// <see cref="MdSecurityTradingStatus"/> and <see cref="SettlementPriceType"/> only in the older one. A DBN record reads a field its layout lacks as undefined,
    /// or as 0 or <see langword="null"/> where the field has no undefined value, so it can differ there from the JSON record of the same definition.
    /// </remarks>
    public interface IDefinitionRecord : IRecord
    {
        /// <summary>
        /// Gets the time Databento received the message, in UTC; <see langword="null"/> when undefined.
        /// </summary>
        DateTime? TsReceivedUtc { get; }

        /// <summary>
        /// Gets the minimum price increment (tick size); <see langword="null"/> when undefined.
        /// </summary>
        double? MinPriceIncrement { get; }

        /// <summary>
        /// Gets the multiplier that converts the venue's raw price to a display price; <see langword="null"/> when undefined.
        /// </summary>
        double? DisplayFactor { get; }

        /// <summary>
        /// Gets the expiration, in UTC; <see langword="null"/> for an instrument that doesn't expire.
        /// </summary>
        DateTime? Expiration { get; }

        /// <summary>
        /// Gets the time the instrument starts trading, in UTC; <see langword="null"/> when undefined.
        /// </summary>
        DateTime? Activation { get; }

        /// <summary>
        /// Gets the upper price limit; <see langword="null"/> when undefined.
        /// </summary>
        double? HighLimitPrice { get; }

        /// <summary>
        /// Gets the lower price limit; <see langword="null"/> when undefined.
        /// </summary>
        double? LowLimitPrice { get; }

        /// <summary>
        /// Gets the largest price move allowed between trades; <see langword="null"/> when undefined.
        /// </summary>
        double? MaxPriceVariation { get; }

        /// <summary>
        /// Gets the contract's unit-of-measure quantity; <see langword="null"/> when undefined.
        /// </summary>
        double? UnitOfMeasureQty { get; }

        /// <summary>
        /// Gets the option strike price; <see langword="null"/> when undefined, such as for an instrument that is not an option.
        /// </summary>
        double? StrikePrice { get; }

        /// <summary>
        /// Gets the venue's symbol of the instrument.
        /// </summary>
        string RawSymbol { get; }

        /// <summary>
        /// Gets the MIC code of the exchange the instrument trades on.
        /// </summary>
        string Exchange { get; }

        /// <summary>
        /// Gets the underlying asset code (e.g. <c>SPX</c>).
        /// </summary>
        string Asset { get; }

        /// <summary>
        /// Gets the ISO 10962 CFI code of the instrument.
        /// </summary>
        string Cfi { get; }

        /// <summary>
        /// Gets the venue's security type code.
        /// </summary>
        string SecurityType { get; }

        /// <summary>
        /// Gets the instrument class (e.g. <c>'C'</c> call, <c>'P'</c> put, <c>'F'</c> future).
        /// </summary>
        char? InstrumentClass { get; }

        /// <summary>
        /// Gets the action of the definition: <c>'A'</c> add, <c>'M'</c> modify, <c>'D'</c> delete.
        /// </summary>
        char? Action { get; }

        /// <summary>
        /// Gets the trading reference price; <see langword="null"/> when undefined, and in the newer layout.
        /// </summary>
        double? TradingReferencePrice { get; }

        /// <summary>
        /// Gets the value of one <see cref="MinPriceIncrement"/> tick in the contract currency; <see langword="null"/> when undefined.
        /// </summary>
        double? MinPriceIncrementAmount { get; }

        /// <summary>
        /// Gets the price ratio between the legs of a spread; <see langword="null"/> when undefined.
        /// </summary>
        double? PriceRatio { get; }

        /// <summary>
        /// Gets the venue's bitmap of instrument eligibility attributes.
        /// </summary>
        int InstrumentAttributeValue { get; }

        /// <summary>
        /// Gets the instrument ID of the underlying; 0 when there is none.
        /// </summary>
        uint UnderlyingId { get; }

        /// <summary>
        /// Gets the instrument ID the venue assigned.
        /// </summary>
        ulong RawInstrumentId { get; }

        /// <summary>
        /// Gets the implied book depth the venue publishes.
        /// </summary>
        int MarketDepthImplied { get; }

        /// <summary>
        /// Gets the outright book depth the venue publishes.
        /// </summary>
        int MarketDepth { get; }

        /// <summary>
        /// Gets the venue's market segment.
        /// </summary>
        uint MarketSegmentId { get; }

        /// <summary>
        /// Gets the largest order size.
        /// </summary>
        uint MaxTradeVolume { get; }

        /// <summary>
        /// Gets the minimum lot size.
        /// </summary>
        int MinLotSize { get; }

        /// <summary>
        /// Gets the minimum lot size of a block trade.
        /// </summary>
        int MinLotSizeBlock { get; }

        /// <summary>
        /// Gets the minimum lot size of a round lot.
        /// </summary>
        int MinLotSizeRoundLot { get; }

        /// <summary>
        /// Gets the smallest order size.
        /// </summary>
        uint MinTradeVolume { get; }

        /// <summary>
        /// Gets the contract size multiplier, of the type <see cref="ContractMultiplierUnit"/> gives; <see langword="null"/> when undefined.
        /// </summary>
        double? ContractMultiplier { get; }

        /// <summary>
        /// Gets the contracts that decay daily, for a decaying contract.
        /// </summary>
        int DecayQuantity { get; }

        /// <summary>
        /// Gets the contract size of each instrument before decay.
        /// </summary>
        int OriginalContractSize { get; }

        /// <summary>
        /// Gets the session date of <see cref="TradingReferencePrice"/>, in days since the UNIX epoch; 65535 when undefined, and in the newer layout.
        /// </summary>
        ushort TradingReferenceDate { get; }

        /// <summary>
        /// Gets the venue's channel (application) ID.
        /// </summary>
        short ApplId { get; }

        /// <summary>
        /// Gets the calendar year of the contract maturity.
        /// </summary>
        ushort MaturityYear { get; }

        /// <summary>
        /// Gets the date decay starts, in days since the UNIX epoch.
        /// </summary>
        ushort DecayStartDate { get; }

        /// <summary>
        /// Gets the feed channel the instrument is published on.
        /// </summary>
        ushort ChannelId { get; }

        /// <summary>
        /// Gets the currency of the prices (e.g. <c>USD</c>).
        /// </summary>
        string Currency { get; }

        /// <summary>
        /// Gets the settlement currency, when it differs from <see cref="Currency"/>.
        /// </summary>
        string SettlementCurrency { get; }

        /// <summary>
        /// Gets the strategy type of a spread.
        /// </summary>
        string SecuritySubType { get; }

        /// <summary>
        /// Gets the product group code.
        /// </summary>
        string Group { get; }

        /// <summary>
        /// Gets the unit of measure of the underlying.
        /// </summary>
        string UnitOfMeasure { get; }

        /// <summary>
        /// Gets the symbol of the underlying, for a derivative.
        /// </summary>
        string Underlying { get; }

        /// <summary>
        /// Gets the currency of <see cref="StrikePrice"/>.
        /// </summary>
        string StrikePriceCurrency { get; }

        /// <summary>
        /// Gets the venue's matching algorithm code.
        /// </summary>
        char? MatchAlgorithm { get; }

        /// <summary>
        /// Gets the trading status of the instrument; 255 when undefined, and in the newer layout.
        /// </summary>
        byte MdSecurityTradingStatus { get; }

        /// <summary>
        /// Gets the price denominator of the main fraction.
        /// </summary>
        byte MainFraction { get; }

        /// <summary>
        /// Gets the number of digits to the right of the tick mark, for display.
        /// </summary>
        byte PriceDisplayFormat { get; }

        /// <summary>
        /// Gets the settlement price type; 255 when undefined, and in the newer layout.
        /// </summary>
        byte SettlementPriceType { get; }

        /// <summary>
        /// Gets the price denominator of the sub-fraction.
        /// </summary>
        byte SubFraction { get; }

        /// <summary>
        /// Gets the product complex of the instrument.
        /// </summary>
        byte UnderlyingProduct { get; }

        /// <summary>
        /// Gets the calendar month of the contract maturity.
        /// </summary>
        byte MaturityMonth { get; }

        /// <summary>
        /// Gets the calendar day of the contract maturity.
        /// </summary>
        byte MaturityDay { get; }

        /// <summary>
        /// Gets the calendar week of the contract maturity.
        /// </summary>
        byte MaturityWeek { get; }

        /// <summary>
        /// Gets <c>'Y'</c> for a user-defined instrument, <c>'N'</c> otherwise.
        /// </summary>
        char? UserDefinedInstrument { get; }

        /// <summary>
        /// Gets the type of <see cref="ContractMultiplier"/>.
        /// </summary>
        sbyte ContractMultiplierUnit { get; }

        /// <summary>
        /// Gets the schedule for delivering electricity.
        /// </summary>
        sbyte FlowScheduleType { get; }

        /// <summary>
        /// Gets the tick rule of the spread.
        /// </summary>
        byte TickRule { get; }

        /// <summary>
        /// Gets the number of legs of a multi-leg instrument; 0 for an outright, and in the older layout.
        /// </summary>
        ushort LegCount { get; }

        /// <summary>
        /// Gets the index of the leg this record describes, for a multi-leg instrument.
        /// </summary>
        ushort LegIndex { get; }

        /// <summary>
        /// Gets the instrument ID of the leg.
        /// </summary>
        uint LegInstrumentId { get; }

        /// <summary>
        /// Gets the raw symbol of the leg.
        /// </summary>
        string LegRawSymbol { get; }

        /// <summary>
        /// Gets the instrument class of the leg.
        /// </summary>
        char? LegInstrumentClass { get; }

        /// <summary>
        /// Gets the side of the leg: <c>'A'</c>, <c>'B'</c> or <c>'N'</c> (none).
        /// </summary>
        char? LegSide { get; }

        /// <summary>
        /// Gets the price of the leg; <see langword="null"/> when undefined.
        /// </summary>
        double? LegPrice { get; }

        /// <summary>
        /// Gets the delta of the leg; <see langword="null"/> when undefined.
        /// </summary>
        double? LegDelta { get; }

        /// <summary>
        /// Gets the numerator of the leg's price ratio.
        /// </summary>
        int LegRatioPriceNumerator { get; }

        /// <summary>
        /// Gets the denominator of the leg's price ratio.
        /// </summary>
        int LegRatioPriceDenominator { get; }

        /// <summary>
        /// Gets the numerator of the leg's quantity ratio.
        /// </summary>
        int LegRatioQtyNumerator { get; }

        /// <summary>
        /// Gets the denominator of the leg's quantity ratio.
        /// </summary>
        int LegRatioQtyDenominator { get; }

        /// <summary>
        /// Gets the instrument ID of the leg's underlying.
        /// </summary>
        uint LegUnderlyingId { get; }
    }
}
