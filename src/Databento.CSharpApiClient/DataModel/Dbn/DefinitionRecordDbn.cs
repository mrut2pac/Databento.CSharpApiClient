using System;
using System.Buffers.Binary;
using System.IO;
using System.Text;

namespace Databento.CSharpApiClient.DataModel.Dbn
{
    /// <summary>
    /// An instrument-definition record deserialized from a DBN binary stream. Schema: <c>definition</c> — rtype <c>InstrumentDef</c> (0x13). Decodes every field of DBN v1 (360-byte) and v3
    /// (520-byte) records, both of which the API serves; any other length is refused.
    /// </summary>
    /// <remarks>
    /// A venue that doesn't set an integer field sends the largest value of its type as "undefined"; an undefined price or <see cref="ContractMultiplier"/> reads as <see cref="double.NaN"/>.
    /// </remarks>
    public sealed class DefinitionRecordDbn : IDefinitionRecord
    {
        private const string TruncatedMessage = "Truncated DBN Definition record.";

        private const int V1RecordBytes = 360;

        private const int V3RecordBytes = 520;

        /// <summary>
        /// DBN record-type discriminator (<see cref="RType.InstrumentDef"/>).
        /// </summary>
        public RType RecordType { get; set; }

        /// <summary>
        /// Publisher that sourced this definition.
        /// </summary>
        public ushort PublisherId { get; set; }

        /// <summary>
        /// Databento numeric instrument identifier.
        /// </summary>
        public uint InstrumentId { get; set; }

        /// <summary>
        /// Event timestamp at the venue, in UTC.
        /// </summary>
        public DateTime TsEventUtc { get; set; }

        /// <summary>
        /// Timestamp when the gateway received this message, in UTC.
        /// </summary>
        public DateTime TsReceivedUtc { get; set; }

        /// <summary>
        /// Minimum allowed price increment (tick size), display-scaled.
        /// </summary>
        public double MinPriceIncrement { get; set; }

        /// <summary>
        /// Multiplier to convert the venue's raw price to a display price.
        /// </summary>
        public double DisplayFactor { get; set; }

        /// <summary>
        /// Contract expiry timestamp (UTC). <see langword="null"/> for non-expiring instruments.
        /// </summary>
        public DateTime? Expiration { get; set; }

        /// <summary>
        /// First trading date/time for this instrument (UTC).
        /// </summary>
        public DateTime? Activation { get; set; }

        /// <summary>
        /// Upper price limit (display-scaled).
        /// </summary>
        public double HighLimitPrice { get; set; }

        /// <summary>
        /// Lower price limit (display-scaled).
        /// </summary>
        public double LowLimitPrice { get; set; }

        /// <summary>
        /// Maximum price movement allowed between trades (display-scaled).
        /// </summary>
        public double MaxPriceVariation { get; set; }

        /// <summary>
        /// Contract unit-of-measure quantity (display-scaled).
        /// </summary>
        public double UnitOfMeasureQty { get; set; }

        /// <summary>
        /// Option strike price (display-scaled). <see cref="double.NaN"/> when undefined (e.g. non-option instruments).
        /// </summary>
        public double StrikePrice { get; set; }

        /// <summary>
        /// Venue-native symbol string.
        /// </summary>
        public string RawSymbol { get; set; }

        /// <summary>
        /// Exchange MIC code where this instrument trades.
        /// </summary>
        public string Exchange { get; set; }

        /// <summary>
        /// Underlying asset code (e.g. <c>"SPX"</c>).
        /// </summary>
        public string Asset { get; set; }

        /// <summary>
        /// CFI code (ISO 10962) classifying the instrument type.
        /// </summary>
        public string Cfi { get; set; }

        /// <summary>
        /// Exchange-specific security type code.
        /// </summary>
        public string SecurityType { get; set; }

        /// <summary>
        /// Single-character instrument class, as DBN's <c>InstrumentClass</c>: 'B' bond, 'C' call, 'F' future, 'I' index, 'K' stock, 'M' mixed spread, 'P' put, 'S' future spread,
        /// 'T' option spread, 'X' FX spot, 'Y' commodity spot. <see langword="null"/> when not set.
        /// </summary>
        public char? InstrumentClass { get; set; }

        /// <summary>
        /// Action that caused this definition message: 'A' add, 'M' modify, 'D' delete. <see langword="null"/> when not set.
        /// </summary>
        public char? Action { get; set; }

        /// <summary>
        /// Trading reference price (display-scaled); <see cref="double.NaN"/> when undefined, and in the DBN v3 layout, which has no such field.
        /// </summary>
        public double TradingReferencePrice { get; set; }

        /// <summary>
        /// Value of one <see cref="MinPriceIncrement"/> tick in the contract currency; <see cref="double.NaN"/> when undefined.
        /// </summary>
        public double MinPriceIncrementAmount { get; set; }

        /// <summary>
        /// Price ratio between the legs of a spread; <see cref="double.NaN"/> when undefined.
        /// </summary>
        public double PriceRatio { get; set; }

        /// <summary>
        /// Venue-defined bitmap of instrument eligibility attributes.
        /// </summary>
        public int InstrumentAttributeValue { get; set; }

        /// <summary>
        /// Instrument ID of the underlying instrument; 0 when there is none.
        /// </summary>
        public uint UnderlyingId { get; set; }

        /// <summary>
        /// The instrument ID the venue assigned (32 bits in the DBN v1 layout, 64 in v3).
        /// </summary>
        public ulong RawInstrumentId { get; set; }

        /// <summary>
        /// Implied book depth the venue publishes.
        /// </summary>
        public int MarketDepthImplied { get; set; }

        /// <summary>
        /// Outright book depth the venue publishes.
        /// </summary>
        public int MarketDepth { get; set; }

        /// <summary>
        /// Venue market segment.
        /// </summary>
        public uint MarketSegmentId { get; set; }

        /// <summary>
        /// Maximum order size.
        /// </summary>
        public uint MaxTradeVolume { get; set; }

        /// <summary>
        /// Minimum lot size.
        /// </summary>
        public int MinLotSize { get; set; }

        /// <summary>
        /// Minimum lot size for a block trade.
        /// </summary>
        public int MinLotSizeBlock { get; set; }

        /// <summary>
        /// Minimum lot size for a round lot.
        /// </summary>
        public int MinLotSizeRoundLot { get; set; }

        /// <summary>
        /// Minimum order size.
        /// </summary>
        public uint MinTradeVolume { get; set; }

        /// <summary>
        /// Contract size multiplier, of the type given by <see cref="ContractMultiplierUnit"/>; <see cref="double.NaN"/> when undefined.
        /// </summary>
        public double ContractMultiplier { get; set; }

        /// <summary>
        /// Contracts that decay daily, for a decaying contract.
        /// </summary>
        public int DecayQuantity { get; set; }

        /// <summary>
        /// Contract size of each instrument before decay.
        /// </summary>
        public int OriginalContractSize { get; set; }

        /// <summary>
        /// Trading session date of <see cref="TradingReferencePrice"/>, in days since the UNIX epoch; 65535 when undefined, and in the DBN v3 layout.
        /// </summary>
        public ushort TradingReferenceDate { get; set; }

        /// <summary>
        /// Venue channel (application) ID.
        /// </summary>
        public short ApplId { get; set; }

        /// <summary>
        /// Calendar year of the contract maturity.
        /// </summary>
        public ushort MaturityYear { get; set; }

        /// <summary>
        /// Date decay starts, in days since the UNIX epoch.
        /// </summary>
        public ushort DecayStartDate { get; set; }

        /// <summary>
        /// Feed channel the instrument is published on.
        /// </summary>
        public ushort ChannelId { get; set; }

        /// <summary>
        /// Currency of the prices (e.g. <c>"USD"</c>).
        /// </summary>
        public string Currency { get; set; }

        /// <summary>
        /// Settlement currency, when it differs from <see cref="Currency"/>.
        /// </summary>
        public string SettlementCurrency { get; set; }

        /// <summary>
        /// Strategy type of a spread.
        /// </summary>
        public string SecuritySubType { get; set; }

        /// <summary>
        /// Product group code.
        /// </summary>
        public string Group { get; set; }

        /// <summary>
        /// Unit of measure of the underlying (e.g. <c>"USD"</c>, <c>"IPNT"</c>).
        /// </summary>
        public string UnitOfMeasure { get; set; }

        /// <summary>
        /// Underlying instrument symbol for derivatives.
        /// </summary>
        public string Underlying { get; set; }

        /// <summary>
        /// Currency of <see cref="StrikePrice"/>.
        /// </summary>
        public string StrikePriceCurrency { get; set; }

        /// <summary>
        /// Venue matching algorithm code.
        /// </summary>
        public char? MatchAlgorithm { get; set; }

        /// <summary>
        /// Trading status of the instrument; 255 when undefined, and in the DBN v3 layout.
        /// </summary>
        public byte MdSecurityTradingStatus { get; set; }

        /// <summary>
        /// Price denominator of the main fraction.
        /// </summary>
        public byte MainFraction { get; set; }

        /// <summary>
        /// Number of digits to the right of the tick mark, used for display.
        /// </summary>
        public byte PriceDisplayFormat { get; set; }

        /// <summary>
        /// Settlement price type; 255 when undefined, and in the DBN v3 layout.
        /// </summary>
        public byte SettlementPriceType { get; set; }

        /// <summary>
        /// Price denominator of the sub-fraction.
        /// </summary>
        public byte SubFraction { get; set; }

        /// <summary>
        /// Product complex of the instrument.
        /// </summary>
        public byte UnderlyingProduct { get; set; }

        /// <summary>
        /// Calendar month of the contract maturity.
        /// </summary>
        public byte MaturityMonth { get; set; }

        /// <summary>
        /// Calendar day of the contract maturity.
        /// </summary>
        public byte MaturityDay { get; set; }

        /// <summary>
        /// Calendar week of the contract maturity.
        /// </summary>
        public byte MaturityWeek { get; set; }

        /// <summary>
        /// 'Y' for a user-defined instrument, 'N' otherwise.
        /// </summary>
        public char? UserDefinedInstrument { get; set; }

        /// <summary>
        /// Type of <see cref="ContractMultiplier"/>.
        /// </summary>
        public sbyte ContractMultiplierUnit { get; set; }

        /// <summary>
        /// Schedule for delivering electricity.
        /// </summary>
        public sbyte FlowScheduleType { get; set; }

        /// <summary>
        /// Tick rule of the spread.
        /// </summary>
        public byte TickRule { get; set; }

        /// <summary>
        /// Number of legs of a multi-leg instrument; 0 for an outright. The <c>Leg*</c> properties are in the DBN v3 layout only, and keep their defaults
        /// (0, NaN or <see langword="null"/>) for a v1 record.
        /// </summary>
        public ushort LegCount { get; set; }

        /// <summary>
        /// Index of the leg this record describes, for a multi-leg instrument.
        /// </summary>
        public ushort LegIndex { get; set; }

        /// <summary>
        /// Instrument ID of the leg.
        /// </summary>
        public uint LegInstrumentId { get; set; }

        /// <summary>
        /// Raw symbol of the leg.
        /// </summary>
        public string LegRawSymbol { get; set; }

        /// <summary>
        /// Instrument class of the leg; <see langword="null"/> for an outright.
        /// </summary>
        public char? LegInstrumentClass { get; set; }

        /// <summary>
        /// Side of the leg: 'A', 'B' or 'N' (none).
        /// </summary>
        public char? LegSide { get; set; }

        /// <summary>
        /// Price of the leg (display-scaled); <see cref="double.NaN"/> when undefined.
        /// </summary>
        public double LegPrice { get; set; }

        /// <summary>
        /// Delta of the leg; <see cref="double.NaN"/> when undefined.
        /// </summary>
        public double LegDelta { get; set; }

        /// <summary>
        /// Numerator of the leg price ratio.
        /// </summary>
        public int LegRatioPriceNumerator { get; set; }

        /// <summary>
        /// Denominator of the leg price ratio.
        /// </summary>
        public int LegRatioPriceDenominator { get; set; }

        /// <summary>
        /// Numerator of the leg quantity ratio.
        /// </summary>
        public int LegRatioQtyNumerator { get; set; }

        /// <summary>
        /// Denominator of the leg quantity ratio.
        /// </summary>
        public int LegRatioQtyDenominator { get; set; }

        /// <summary>
        /// Instrument ID of the leg underlying.
        /// </summary>
        public uint LegUnderlyingId { get; set; }

        /// <summary>
        /// Requested symbol this record belongs to, in the request's input symbology, from the symbol mappings in the stream's metadata;
        /// <see langword="null"/> when they do not map the record's instrument on its date. A record from the live gateway carries its contract's raw symbol instead, from the session's
        /// symbol-mapping records, such as <c>ESH7</c> for an <c>ES.FUT</c> subscription; <see langword="null"/> until a mapping names its instrument.
        /// </summary>
        public string Symbol { get; set; }

        /// <summary>
        /// Deserializes a definition record body from <paramref name="reader"/> using the already-parsed <paramref name="header"/>, choosing the DBN v1 or v3 layout by record length.
        /// Consumes the whole body, so the reader is left at the next record.
        /// </summary>
        /// <param name="header">Pre-read 16-byte record header.</param>
        /// <param name="reader">Reader positioned immediately after the header bytes.</param>
        /// <exception cref="InvalidDataException">If the record is truncated or its length matches no supported DBN version.</exception>
        public static DefinitionRecordDbn ReadFromBytes(DbnRecordHeader header, BinaryReader reader)
        {
            // checked before the body is read, so an unknown or corrupt length never reaches the read
            CheckRecordLength(header.RecordLength);
            return Read(DbnRecordReader.AfterHeader(header, reader, TruncatedMessage));
        }

        /// <summary>
        /// Reads a whole record, its header first, from its bytes in place, in the DBN v1 or v3 layout by its length.
        /// </summary>
        /// <param name="recordBytes">The record's bytes, as many as its length byte gives.</param>
        internal static DefinitionRecordDbn Read(ReadOnlySpan<byte> recordBytes)
        {
            return Read(new DbnRecordReader(recordBytes, TruncatedMessage));
        }

        private static DefinitionRecordDbn Read(DbnRecordReader reader)
        {
            // the API serves several DBN versions and each lays the record out differently, so pick the layout by record length
            CheckRecordLength(reader.RecordLength);
            ReadOnlySpan<byte> body = reader.Body;
            if(body.Length < reader.RecordLength - DbnRecordHeader.SizeBytes)
            {
                throw new InvalidDataException(TruncatedMessage);
            }

            DefinitionRecordDbn record = new DefinitionRecordDbn();
            record.RecordType = reader.RecordType;
            record.PublisherId = reader.PublisherId;
            record.InstrumentId = reader.InstrumentId;
            record.TsEventUtc = reader.TsEventUtc;
            record.TsReceivedUtc     = Utils.FromUnixNs(BinaryPrimitives.ReadUInt64LittleEndian(body)).UtcDateTime;
            record.MinPriceIncrement = ReadPrice(body, 8);
            record.DisplayFactor     = ReadPrice(body, 16);
            record.Expiration        = ReadTimestamp(body, 24);
            record.Activation        = ReadTimestamp(body, 32);
            record.HighLimitPrice    = ReadPrice(body, 40);
            record.LowLimitPrice     = ReadPrice(body, 48);
            record.MaxPriceVariation = ReadPrice(body, 56);

            if(reader.RecordLength == V1RecordBytes)
            {
                ReadV1Fields(record, body);
            }
            else
            {
                ReadV3Fields(record, body);
            }

            return record;
        }

        private static void CheckRecordLength(int recordLength)
        {
            if(recordLength != V1RecordBytes && recordLength != V3RecordBytes)
            {
                throw new InvalidDataException(
                    $"Unsupported DBN Definition record length {recordLength}: only DBN v1 ({V1RecordBytes} bytes) and v3 ({V3RecordBytes} bytes) are decoded.");
            }
        }

        // Body offsets (after the 16-byte header) of the DBN v1 layout; trading_reference_price sits in the i64 block, strike_price after the strings
        private static void ReadV1Fields(DefinitionRecordDbn record, ReadOnlySpan<byte> body)
        {
            record.UnitOfMeasureQty = ReadPrice(body, 72);
            record.StrikePrice = ReadPrice(body, 312);
            record.RawSymbol = ReadAscii(body, 184, 22);
            record.Exchange = ReadAscii(body, 227, 5);
            record.Asset = ReadAscii(body, 232, 7);
            record.Cfi = ReadAscii(body, 239, 7);
            record.SecurityType = ReadAscii(body, 246, 7);
            record.InstrumentClass = ReadChar(body, 309);
            record.Action = ReadChar(body, 333);
            record.TradingReferencePrice = ReadPrice(body, 64);
            record.MinPriceIncrementAmount = ReadPrice(body, 80);
            record.PriceRatio = ReadPrice(body, 88);
            record.InstrumentAttributeValue = BinaryPrimitives.ReadInt32LittleEndian(body.Slice(96));
            record.UnderlyingId = BinaryPrimitives.ReadUInt32LittleEndian(body.Slice(100));
            record.RawInstrumentId = BinaryPrimitives.ReadUInt32LittleEndian(body.Slice(104));
            record.MarketDepthImplied = BinaryPrimitives.ReadInt32LittleEndian(body.Slice(108));
            record.MarketDepth = BinaryPrimitives.ReadInt32LittleEndian(body.Slice(112));
            record.MarketSegmentId = BinaryPrimitives.ReadUInt32LittleEndian(body.Slice(116));
            record.MaxTradeVolume = BinaryPrimitives.ReadUInt32LittleEndian(body.Slice(120));
            record.MinLotSize = BinaryPrimitives.ReadInt32LittleEndian(body.Slice(124));
            record.MinLotSizeBlock = BinaryPrimitives.ReadInt32LittleEndian(body.Slice(128));
            record.MinLotSizeRoundLot = BinaryPrimitives.ReadInt32LittleEndian(body.Slice(132));
            record.MinTradeVolume = BinaryPrimitives.ReadUInt32LittleEndian(body.Slice(136));
            record.ContractMultiplier = ReadUndefinedInt32(body, 144);
            record.DecayQuantity = BinaryPrimitives.ReadInt32LittleEndian(body.Slice(148));
            record.OriginalContractSize = BinaryPrimitives.ReadInt32LittleEndian(body.Slice(152));
            record.TradingReferenceDate = BinaryPrimitives.ReadUInt16LittleEndian(body.Slice(160));
            record.ApplId = BinaryPrimitives.ReadInt16LittleEndian(body.Slice(162));
            record.MaturityYear = BinaryPrimitives.ReadUInt16LittleEndian(body.Slice(164));
            record.DecayStartDate = BinaryPrimitives.ReadUInt16LittleEndian(body.Slice(166));
            record.ChannelId = BinaryPrimitives.ReadUInt16LittleEndian(body.Slice(168));
            record.Currency = ReadAscii(body, 170, 4);
            record.SettlementCurrency = ReadAscii(body, 174, 4);
            record.SecuritySubType = ReadAscii(body, 178, 6);
            record.Group = ReadAscii(body, 206, 21);
            record.UnitOfMeasure = ReadAscii(body, 253, 31);
            record.Underlying = ReadAscii(body, 284, 21);
            record.StrikePriceCurrency = ReadAscii(body, 305, 4);
            record.MatchAlgorithm = ReadChar(body, 326);
            record.MdSecurityTradingStatus = body[327];
            record.MainFraction = body[328];
            record.PriceDisplayFormat = body[329];
            record.SettlementPriceType = body[330];
            record.SubFraction = body[331];
            record.UnderlyingProduct = body[332];
            record.MaturityMonth = body[334];
            record.MaturityDay = body[335];
            record.MaturityWeek = body[336];
            record.UserDefinedInstrument = ReadChar(body, 337);
            record.ContractMultiplierUnit = (sbyte)body[338];
            record.FlowScheduleType = (sbyte)body[339];
            record.TickRule = body[340];
            record.LegPrice = double.NaN;
            record.LegDelta = double.NaN;
        }

        // Body offsets of the DBN v3 layout: no trading reference fields, strike_price moved up, wider symbols, and the leg fields
        private static void ReadV3Fields(DefinitionRecordDbn record, ReadOnlySpan<byte> body)
        {
            record.UnitOfMeasureQty = ReadPrice(body, 64);
            record.StrikePrice = ReadPrice(body, 88);
            record.RawSymbol = ReadAscii(body, 222, 71);
            record.Exchange = ReadAscii(body, 314, 5);
            record.Asset = ReadAscii(body, 319, 11);
            record.Cfi = ReadAscii(body, 330, 7);
            record.SecurityType = ReadAscii(body, 337, 7);
            record.InstrumentClass = ReadChar(body, 471);
            record.Action = ReadChar(body, 477);
            record.TradingReferencePrice = double.NaN;
            record.MinPriceIncrementAmount = ReadPrice(body, 72);
            record.PriceRatio = ReadPrice(body, 80);
            record.InstrumentAttributeValue = BinaryPrimitives.ReadInt32LittleEndian(body.Slice(120));
            record.UnderlyingId = BinaryPrimitives.ReadUInt32LittleEndian(body.Slice(124));
            record.RawInstrumentId = BinaryPrimitives.ReadUInt64LittleEndian(body.Slice(96));
            record.MarketDepthImplied = BinaryPrimitives.ReadInt32LittleEndian(body.Slice(128));
            record.MarketDepth = BinaryPrimitives.ReadInt32LittleEndian(body.Slice(132));
            record.MarketSegmentId = BinaryPrimitives.ReadUInt32LittleEndian(body.Slice(136));
            record.MaxTradeVolume = BinaryPrimitives.ReadUInt32LittleEndian(body.Slice(140));
            record.MinLotSize = BinaryPrimitives.ReadInt32LittleEndian(body.Slice(144));
            record.MinLotSizeBlock = BinaryPrimitives.ReadInt32LittleEndian(body.Slice(148));
            record.MinLotSizeRoundLot = BinaryPrimitives.ReadInt32LittleEndian(body.Slice(152));
            record.MinTradeVolume = BinaryPrimitives.ReadUInt32LittleEndian(body.Slice(156));
            record.ContractMultiplier = ReadUndefinedInt32(body, 160);
            record.DecayQuantity = BinaryPrimitives.ReadInt32LittleEndian(body.Slice(164));
            record.OriginalContractSize = BinaryPrimitives.ReadInt32LittleEndian(body.Slice(168));
            record.TradingReferenceDate = ushort.MaxValue;
            record.ApplId = BinaryPrimitives.ReadInt16LittleEndian(body.Slice(196));
            record.MaturityYear = BinaryPrimitives.ReadUInt16LittleEndian(body.Slice(198));
            record.DecayStartDate = BinaryPrimitives.ReadUInt16LittleEndian(body.Slice(200));
            record.ChannelId = BinaryPrimitives.ReadUInt16LittleEndian(body.Slice(202));
            record.Currency = ReadAscii(body, 208, 4);
            record.SettlementCurrency = ReadAscii(body, 212, 4);
            record.SecuritySubType = ReadAscii(body, 216, 6);
            record.Group = ReadAscii(body, 293, 21);
            record.UnitOfMeasure = ReadAscii(body, 344, 31);
            record.Underlying = ReadAscii(body, 375, 21);
            record.StrikePriceCurrency = ReadAscii(body, 396, 4);
            record.MatchAlgorithm = ReadChar(body, 472);
            record.MdSecurityTradingStatus = byte.MaxValue;
            record.MainFraction = body[473];
            record.PriceDisplayFormat = body[474];
            record.SettlementPriceType = byte.MaxValue;
            record.SubFraction = body[475];
            record.UnderlyingProduct = body[476];
            record.MaturityMonth = body[478];
            record.MaturityDay = body[479];
            record.MaturityWeek = body[480];
            record.UserDefinedInstrument = ReadChar(body, 481);
            record.ContractMultiplierUnit = (sbyte)body[482];
            record.FlowScheduleType = (sbyte)body[483];
            record.TickRule = body[484];
            record.LegCount = BinaryPrimitives.ReadUInt16LittleEndian(body.Slice(204));
            record.LegIndex = BinaryPrimitives.ReadUInt16LittleEndian(body.Slice(206));
            record.LegInstrumentId = BinaryPrimitives.ReadUInt32LittleEndian(body.Slice(172));
            record.LegRawSymbol = ReadAscii(body, 400, 71);
            record.LegInstrumentClass = ReadChar(body, 485);
            record.LegSide = ReadChar(body, 486);
            record.LegPrice = ReadPrice(body, 104);
            record.LegDelta = ReadPrice(body, 112);
            record.LegRatioPriceNumerator = BinaryPrimitives.ReadInt32LittleEndian(body.Slice(176));
            record.LegRatioPriceDenominator = BinaryPrimitives.ReadInt32LittleEndian(body.Slice(180));
            record.LegRatioQtyNumerator = BinaryPrimitives.ReadInt32LittleEndian(body.Slice(184));
            record.LegRatioQtyDenominator = BinaryPrimitives.ReadInt32LittleEndian(body.Slice(188));
            record.LegUnderlyingId = BinaryPrimitives.ReadUInt32LittleEndian(body.Slice(192));
        }

        /// <summary>
        /// Writes this record, header first, in the layout <see cref="ReadFromBytes"/> reads for the DBN version: 360 bytes in v1, 520 in v3. Each layout writes only the fields it has,
        /// so the <c>Leg*</c> fields are not written in v1, nor the trading reference fields, <see cref="MdSecurityTradingStatus"/> and <see cref="SettlementPriceType"/> in v3.
        /// Nothing is written when a value is refused.
        /// </summary>
        /// <param name="writer">Writer to write the record to.</param>
        /// <param name="dbnVersion">DBN version of the stream: 1 or 3.</param>
        /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="dbnVersion"/> is not 1, 2 or 3.</exception>
        /// <exception cref="NotSupportedException"><paramref name="dbnVersion"/> is 2, whose definition layout the reader does not read either.</exception>
        /// <exception cref="ArgumentException">A value is one the record's DBN field cannot hold, such as a raw instrument ID beyond 32 bits in v1.</exception>
        public void WriteToBytes(BinaryWriter writer, byte dbnVersion)
        {
            ArgumentNullException.ThrowIfNull(writer);
            ArgumentOutOfRangeException.ThrowIfZero(dbnVersion);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(dbnVersion, (byte)3);
            if(dbnVersion == 2)
            {
                throw new NotSupportedException($"DBN v2 definition records (400 bytes) are not written, as they are not read: only DBN v1 ({V1RecordBytes} bytes) and v3 ({V3RecordBytes} bytes).");
            }

            DbnRecordWriter recordWriter = new DbnRecordWriter(new byte[dbnVersion == 1 ? V1RecordBytes : V3RecordBytes]);
            recordWriter.Header(this.RecordType, this.PublisherId, this.InstrumentId, this.TsEventUtc);
            recordWriter.WriteTimestamp(this.TsReceivedUtc, "ts_recv");
            recordWriter.WritePrice(this.MinPriceIncrement, "min_price_increment");
            recordWriter.WritePrice(this.DisplayFactor, "display_factor");
            recordWriter.WriteTimestamp(this.Expiration, "expiration");
            recordWriter.WriteTimestamp(this.Activation, "activation");
            recordWriter.WritePrice(this.HighLimitPrice, "high_limit_price");
            recordWriter.WritePrice(this.LowLimitPrice, "low_limit_price");
            recordWriter.WritePrice(this.MaxPriceVariation, "max_price_variation");
            if(dbnVersion == 1)
            {
                this.WriteV1Fields(ref recordWriter);
            }
            else
            {
                this.WriteV3Fields(ref recordWriter);
            }

            recordWriter.WriteTo(writer);
        }

        // the body offsets ReadV1Fields reads
        private void WriteV1Fields(ref DbnRecordWriter recordWriter)
        {
            if(this.RawInstrumentId > uint.MaxValue)
            {
                throw DbnFieldWriter.Invalid("raw_instrument_id", this.RawInstrumentId, "DBN v1 definitions hold a 32-bit raw instrument ID");
            }

            recordWriter.Seek(64);
            recordWriter.WritePrice(this.TradingReferencePrice, "trading_reference_price");
            recordWriter.WritePrice(this.UnitOfMeasureQty, "unit_of_measure_qty");
            recordWriter.WritePrice(this.MinPriceIncrementAmount, "min_price_increment_amount");
            recordWriter.WritePrice(this.PriceRatio, "price_ratio");
            recordWriter.WriteInt32(this.InstrumentAttributeValue);
            recordWriter.WriteUInt32(this.UnderlyingId);
            recordWriter.WriteUInt32((uint)this.RawInstrumentId);
            recordWriter.WriteInt32(this.MarketDepthImplied);
            recordWriter.WriteInt32(this.MarketDepth);
            recordWriter.WriteUInt32(this.MarketSegmentId);
            recordWriter.WriteUInt32(this.MaxTradeVolume);
            recordWriter.WriteInt32(this.MinLotSize);
            recordWriter.WriteInt32(this.MinLotSizeBlock);
            recordWriter.WriteInt32(this.MinLotSizeRoundLot);
            recordWriter.WriteUInt32(this.MinTradeVolume);
            recordWriter.Skip(4); // reserved
            recordWriter.WriteInt32(WriteUndefinedInt32(this.ContractMultiplier, "contract_multiplier"));
            recordWriter.WriteInt32(this.DecayQuantity);
            recordWriter.WriteInt32(this.OriginalContractSize);
            recordWriter.Skip(4); // reserved
            recordWriter.WriteUInt16(this.TradingReferenceDate);
            recordWriter.WriteInt16(this.ApplId);
            recordWriter.WriteUInt16(this.MaturityYear);
            recordWriter.WriteUInt16(this.DecayStartDate);
            recordWriter.WriteUInt16(this.ChannelId);
            recordWriter.WriteCString(this.Currency, 4, "currency");
            recordWriter.WriteCString(this.SettlementCurrency, 4, "settl_currency");
            recordWriter.WriteCString(this.SecuritySubType, 6, "secsubtype");
            recordWriter.WriteCString(this.RawSymbol, 22, "raw_symbol");
            recordWriter.WriteCString(this.Group, 21, "group");
            recordWriter.WriteCString(this.Exchange, 5, "exchange");
            recordWriter.WriteCString(this.Asset, 7, "asset");
            recordWriter.WriteCString(this.Cfi, 7, "cfi");
            recordWriter.WriteCString(this.SecurityType, 7, "security_type");
            recordWriter.WriteCString(this.UnitOfMeasure, 31, "unit_of_measure");
            recordWriter.WriteCString(this.Underlying, 21, "underlying");
            recordWriter.WriteCString(this.StrikePriceCurrency, 4, "strike_price_currency");
            recordWriter.WriteByte(DbnFieldWriter.Char(this.InstrumentClass, "instrument_class"));
            recordWriter.Skip(2); // reserved
            recordWriter.WritePrice(this.StrikePrice, "strike_price");
            recordWriter.Skip(6); // reserved
            recordWriter.WriteByte(DbnFieldWriter.Char(this.MatchAlgorithm, "match_algorithm"));
            recordWriter.WriteByte(this.MdSecurityTradingStatus);
            recordWriter.WriteByte(this.MainFraction);
            recordWriter.WriteByte(this.PriceDisplayFormat);
            recordWriter.WriteByte(this.SettlementPriceType);
            recordWriter.WriteByte(this.SubFraction);
            recordWriter.WriteByte(this.UnderlyingProduct);
            recordWriter.WriteByte(DbnFieldWriter.Char(this.Action, "security_update_action"));
            recordWriter.WriteByte(this.MaturityMonth);
            recordWriter.WriteByte(this.MaturityDay);
            recordWriter.WriteByte(this.MaturityWeek);
            recordWriter.WriteByte(DbnFieldWriter.Char(this.UserDefinedInstrument, "user_defined_instrument"));
            recordWriter.WriteByte((byte)this.ContractMultiplierUnit);
            recordWriter.WriteByte((byte)this.FlowScheduleType);
            recordWriter.WriteByte(this.TickRule);
        }

        // the body offsets ReadV3Fields reads
        private void WriteV3Fields(ref DbnRecordWriter recordWriter)
        {
            recordWriter.Seek(64);
            recordWriter.WritePrice(this.UnitOfMeasureQty, "unit_of_measure_qty");
            recordWriter.WritePrice(this.MinPriceIncrementAmount, "min_price_increment_amount");
            recordWriter.WritePrice(this.PriceRatio, "price_ratio");
            recordWriter.WritePrice(this.StrikePrice, "strike_price");
            recordWriter.WriteUInt64(this.RawInstrumentId);
            recordWriter.WritePrice(this.LegPrice, "leg_price");
            recordWriter.WritePrice(this.LegDelta, "leg_delta");
            recordWriter.WriteInt32(this.InstrumentAttributeValue);
            recordWriter.WriteUInt32(this.UnderlyingId);
            recordWriter.WriteInt32(this.MarketDepthImplied);
            recordWriter.WriteInt32(this.MarketDepth);
            recordWriter.WriteUInt32(this.MarketSegmentId);
            recordWriter.WriteUInt32(this.MaxTradeVolume);
            recordWriter.WriteInt32(this.MinLotSize);
            recordWriter.WriteInt32(this.MinLotSizeBlock);
            recordWriter.WriteInt32(this.MinLotSizeRoundLot);
            recordWriter.WriteUInt32(this.MinTradeVolume);
            recordWriter.WriteInt32(WriteUndefinedInt32(this.ContractMultiplier, "contract_multiplier"));
            recordWriter.WriteInt32(this.DecayQuantity);
            recordWriter.WriteInt32(this.OriginalContractSize);
            recordWriter.WriteUInt32(this.LegInstrumentId);
            recordWriter.WriteInt32(this.LegRatioPriceNumerator);
            recordWriter.WriteInt32(this.LegRatioPriceDenominator);
            recordWriter.WriteInt32(this.LegRatioQtyNumerator);
            recordWriter.WriteInt32(this.LegRatioQtyDenominator);
            recordWriter.WriteUInt32(this.LegUnderlyingId);
            recordWriter.WriteInt16(this.ApplId);
            recordWriter.WriteUInt16(this.MaturityYear);
            recordWriter.WriteUInt16(this.DecayStartDate);
            recordWriter.WriteUInt16(this.ChannelId);
            recordWriter.WriteUInt16(this.LegCount);
            recordWriter.WriteUInt16(this.LegIndex);
            recordWriter.WriteCString(this.Currency, 4, "currency");
            recordWriter.WriteCString(this.SettlementCurrency, 4, "settl_currency");
            recordWriter.WriteCString(this.SecuritySubType, 6, "secsubtype");
            recordWriter.WriteCString(this.RawSymbol, 71, "raw_symbol");
            recordWriter.WriteCString(this.Group, 21, "group");
            recordWriter.WriteCString(this.Exchange, 5, "exchange");
            recordWriter.WriteCString(this.Asset, 11, "asset");
            recordWriter.WriteCString(this.Cfi, 7, "cfi");
            recordWriter.WriteCString(this.SecurityType, 7, "security_type");
            recordWriter.WriteCString(this.UnitOfMeasure, 31, "unit_of_measure");
            recordWriter.WriteCString(this.Underlying, 21, "underlying");
            recordWriter.WriteCString(this.StrikePriceCurrency, 4, "strike_price_currency");
            recordWriter.WriteCString(this.LegRawSymbol, 71, "leg_raw_symbol");
            recordWriter.WriteByte(DbnFieldWriter.Char(this.InstrumentClass, "instrument_class"));
            recordWriter.WriteByte(DbnFieldWriter.Char(this.MatchAlgorithm, "match_algorithm"));
            recordWriter.WriteByte(this.MainFraction);
            recordWriter.WriteByte(this.PriceDisplayFormat);
            recordWriter.WriteByte(this.SubFraction);
            recordWriter.WriteByte(this.UnderlyingProduct);
            recordWriter.WriteByte(DbnFieldWriter.Char(this.Action, "security_update_action"));
            recordWriter.WriteByte(this.MaturityMonth);
            recordWriter.WriteByte(this.MaturityDay);
            recordWriter.WriteByte(this.MaturityWeek);
            recordWriter.WriteByte(DbnFieldWriter.Char(this.UserDefinedInstrument, "user_defined_instrument"));
            recordWriter.WriteByte((byte)this.ContractMultiplierUnit);
            recordWriter.WriteByte((byte)this.FlowScheduleType);
            recordWriter.WriteByte(this.TickRule);
            recordWriter.WriteByte(DbnFieldWriter.Char(this.LegInstrumentClass, "leg_instrument_class"));
            recordWriter.WriteByte(DbnFieldWriter.Char(this.LegSide, "leg_side"));
        }

        // the reverse of ReadUndefinedInt32: NaN is int.MaxValue, DBN's undefined value, and anything else a whole 32-bit number
        private static int WriteUndefinedInt32(double value, string field)
        {
            if(double.IsNaN(value))
            {
                return int.MaxValue;
            }

            if(value != Math.Floor(value) || value < int.MinValue || value > int.MaxValue)
            {
                throw DbnFieldWriter.Invalid(field, value, "the field holds a whole 32-bit number");
            }

            return (int)value;
        }

        private static double ReadUndefinedInt32(ReadOnlySpan<byte> body, int offset)
        {
            int value = BinaryPrimitives.ReadInt32LittleEndian(body.Slice(offset));
            return value == int.MaxValue ? double.NaN : value;
        }

        private static double ReadPrice(ReadOnlySpan<byte> body, int offset)
        {
            // DBN is little-endian whatever the host is, as the BinaryReader-based decoders read it
            return Utils.NanoToDouble(BinaryPrimitives.ReadInt64LittleEndian(body.Slice(offset)));
        }

        private static DateTime? ReadTimestamp(ReadOnlySpan<byte> body, int offset)
        {
            // 0 and u64::MAX (DBN's undefined timestamp) both mean "not set"
            ulong unixNanoseconds = BinaryPrimitives.ReadUInt64LittleEndian(body.Slice(offset));
            return unixNanoseconds == 0 || unixNanoseconds == DatabentoConstants.UndefinedTimestamp ? (DateTime?)null : Utils.FromUnixNs(unixNanoseconds).UtcDateTime;
        }

        private static string ReadAscii(ReadOnlySpan<byte> body, int offset, int width)
        {
            int nulIndex = body.Slice(offset, width).IndexOf((byte)0);
            int textEnd = nulIndex < 0 ? offset + width : offset + nulIndex;

            while(textEnd > offset && body[textEnd - 1] == (byte)' ')
            {
                --textEnd;
            }

            return textEnd == offset ? string.Empty : Encoding.ASCII.GetString(body.Slice(offset, textEnd - offset));
        }

        private static char? ReadChar(ReadOnlySpan<byte> body, int offset)
        {
            byte code = body[offset];
            return code == 0 ? (char?)null : (char)code;
        }

        DateTime? IRecord.TsEventUtc => UndefinedValues.Timestamp(this.TsEventUtc);

        DateTime? IDefinitionRecord.TsReceivedUtc => UndefinedValues.Timestamp(this.TsReceivedUtc);

        DateTime? IDefinitionRecord.Expiration => UndefinedValues.Timestamp(this.Expiration);

        DateTime? IDefinitionRecord.Activation => UndefinedValues.Timestamp(this.Activation);

        double? IDefinitionRecord.MinPriceIncrement => UndefinedValues.Price(this.MinPriceIncrement);

        double? IDefinitionRecord.DisplayFactor => UndefinedValues.Price(this.DisplayFactor);

        double? IDefinitionRecord.HighLimitPrice => UndefinedValues.Price(this.HighLimitPrice);

        double? IDefinitionRecord.LowLimitPrice => UndefinedValues.Price(this.LowLimitPrice);

        double? IDefinitionRecord.MaxPriceVariation => UndefinedValues.Price(this.MaxPriceVariation);

        double? IDefinitionRecord.UnitOfMeasureQty => UndefinedValues.Price(this.UnitOfMeasureQty);

        double? IDefinitionRecord.StrikePrice => UndefinedValues.Price(this.StrikePrice);

        double? IDefinitionRecord.TradingReferencePrice => UndefinedValues.Price(this.TradingReferencePrice);

        double? IDefinitionRecord.MinPriceIncrementAmount => UndefinedValues.Price(this.MinPriceIncrementAmount);

        double? IDefinitionRecord.PriceRatio => UndefinedValues.Price(this.PriceRatio);

        double? IDefinitionRecord.ContractMultiplier => UndefinedValues.Price(this.ContractMultiplier);

        double? IDefinitionRecord.LegPrice => UndefinedValues.Price(this.LegPrice);

        double? IDefinitionRecord.LegDelta => UndefinedValues.Price(this.LegDelta);

        string IDefinitionRecord.RawSymbol => UndefinedValues.Text(this.RawSymbol);

        string IDefinitionRecord.Exchange => UndefinedValues.Text(this.Exchange);

        string IDefinitionRecord.Asset => UndefinedValues.Text(this.Asset);

        string IDefinitionRecord.Cfi => UndefinedValues.Text(this.Cfi);

        string IDefinitionRecord.SecurityType => UndefinedValues.Text(this.SecurityType);

        string IDefinitionRecord.Currency => UndefinedValues.Text(this.Currency);

        string IDefinitionRecord.SettlementCurrency => UndefinedValues.Text(this.SettlementCurrency);

        string IDefinitionRecord.SecuritySubType => UndefinedValues.Text(this.SecuritySubType);

        string IDefinitionRecord.Group => UndefinedValues.Text(this.Group);

        string IDefinitionRecord.UnitOfMeasure => UndefinedValues.Text(this.UnitOfMeasure);

        string IDefinitionRecord.Underlying => UndefinedValues.Text(this.Underlying);

        string IDefinitionRecord.StrikePriceCurrency => UndefinedValues.Text(this.StrikePriceCurrency);

        string IDefinitionRecord.LegRawSymbol => UndefinedValues.Text(this.LegRawSymbol);

        char? IDefinitionRecord.InstrumentClass => UndefinedValues.Character(this.InstrumentClass);

        char? IDefinitionRecord.Action => UndefinedValues.Character(this.Action);

        char? IDefinitionRecord.MatchAlgorithm => UndefinedValues.Character(this.MatchAlgorithm);

        char? IDefinitionRecord.UserDefinedInstrument => UndefinedValues.Character(this.UserDefinedInstrument);

        char? IDefinitionRecord.LegInstrumentClass => UndefinedValues.Character(this.LegInstrumentClass);

        char? IDefinitionRecord.LegSide => UndefinedValues.Character(this.LegSide);
    }
}
