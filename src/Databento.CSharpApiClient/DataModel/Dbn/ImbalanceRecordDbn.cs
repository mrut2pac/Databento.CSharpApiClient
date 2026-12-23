using System;
using System.IO;

namespace Databento.CSharpApiClient.DataModel.Dbn
{
    /// <summary>
    /// An auction imbalance message deserialized from a DBN binary stream. Schema: <c>imbalance</c> — rtype <c>Imbalance</c> (0x14). Record body is 96 bytes;
    /// total record = 112 bytes (length_byte = 28).
    /// </summary>
    public sealed class ImbalanceRecordDbn : IImbalanceRecord
    {
        private const string TruncatedMessage = "Truncated DBN Imbalance record.";

        /// <summary>DBN record-type discriminator (<see cref="RType.Imbalance"/>).</summary>
        public RType RecordType { get; set; }

        /// <summary>Publisher that sourced this imbalance message.</summary>
        public ushort PublisherId { get; set; }

        /// <summary>Databento numeric instrument identifier.</summary>
        public uint InstrumentId { get; set; }

        /// <summary>Event timestamp at the venue, in UTC.</summary>
        public DateTime TsEventUtc { get; set; }

        /// <summary>Timestamp when the gateway received this message, in UTC.</summary>
        public DateTime TsReceivedUtc { get; set; }

        /// <summary>Reference price used by the exchange (display-scaled).</summary>
        public double RefPrice { get; set; }

        /// <summary>Scheduled auction time; <see cref="DateTime.MinValue"/> when the venue doesn't set it. Use <see cref="AuctionTime"/>.</summary>
        [Obsolete("Reads an undefined auction time as DateTime.MinValue. Use AuctionTime, which is null then.")]
        public DateTime AuctionTimeUtc { get; set; }

        /// <summary>
        /// Scheduled time of the auction as the venue sends it; <see langword="null"/> when the venue doesn't set it (e.g. XNAS.ITCH). NYSE venues send the date with the exchange-local time,
        /// e.g. 16:00 for the close, although it reads as UTC.
        /// </summary>
        public DateTime? AuctionTime { get; set; }

        /// <summary>Continuous-book clearing price (display-scaled).</summary>
        public double ContinuousBookClearingPrice { get; set; }

        /// <summary>The earlier name of <see cref="ContinuousBookClearingPrice"/>.</summary>
        [Obsolete("Renamed to ContinuousBookClearingPrice.")]
        public double ContBookClrPrice
        {
            get => this.ContinuousBookClearingPrice;
            set => this.ContinuousBookClearingPrice = value;
        }

        /// <summary>Auction interest clearing price (display-scaled).</summary>
        public double AuctionInterestClearingPrice { get; set; }

        /// <summary>The earlier name of <see cref="AuctionInterestClearingPrice"/>.</summary>
        [Obsolete("Renamed to AuctionInterestClearingPrice.")]
        public double AuctInterestClrPrice
        {
            get => this.AuctionInterestClearingPrice;
            set => this.AuctionInterestClearingPrice = value;
        }

        /// <summary>SSR filling price (display-scaled).</summary>
        public double SsrFillingPrice { get; set; }

        /// <summary>Indicative match price (display-scaled).</summary>
        public double IndicativeMatchPrice { get; set; }

        /// <summary>The earlier name of <see cref="IndicativeMatchPrice"/>.</summary>
        [Obsolete("Renamed to IndicativeMatchPrice.")]
        public double IndMatchPrice
        {
            get => this.IndicativeMatchPrice;
            set => this.IndicativeMatchPrice = value;
        }

        /// <summary>Upper price collar (display-scaled).</summary>
        public double UpperCollar { get; set; }

        /// <summary>Lower price collar (display-scaled).</summary>
        public double LowerCollar { get; set; }

        /// <summary>Quantity of paired shares at the indicative match price.</summary>
        public uint PairedQty { get; set; }

        /// <summary>Total imbalance quantity (all unpaired shares).</summary>
        public uint TotalImbalanceQty { get; set; }

        /// <summary>Market-order imbalance quantity.</summary>
        public uint MarketImbalanceQty { get; set; }

        /// <summary>Quantity of unpaired shares at the current reference price.</summary>
        public uint UnpairedQty { get; set; }

        /// <summary>Auction type code (exchange-defined character).</summary>
        public char AuctionType { get; set; }

        /// <summary>Side of the imbalance ('B' = buy-side, 'S' = sell-side, 'N' = no imbalance).</summary>
        public char Side { get; set; }

        /// <summary>Auction status code.</summary>
        public byte AuctionStatus { get; set; }

        /// <summary>Freeze status indicator.</summary>
        public byte FreezeStatus { get; set; }

        /// <summary>Number of auction extensions that have occurred.</summary>
        public byte NumExtensions { get; set; }

        /// <summary>Side of the unpaired quantity at the current reference price.</summary>
        public char UnpairedSide { get; set; }

        /// <summary>Significant-imbalance indicator (exchange-defined character).</summary>
        public char SignificantImbalance { get; set; }

        /// <summary>
        /// Requested symbol this record belongs to, in the request's input symbology, from the symbol mappings in the stream's metadata;
        /// <see langword="null"/> when they do not map the record's instrument on its date. A record from the live gateway carries its contract's raw symbol instead, from the session's
        /// symbol-mapping records, such as <c>ESH7</c> for an <c>ES.FUT</c> subscription; <see langword="null"/> until a mapping names its instrument.
        /// </summary>
        public string Symbol { get; set; }

        /// <summary>
        /// Deserializes an imbalance record body from <paramref name="reader"/> using the already-parsed <paramref name="header"/>.
        /// </summary>
        /// <param name="header">Pre-read 16-byte record header.</param>
        /// <param name="reader">Reader positioned immediately after the header bytes.</param>
        public static ImbalanceRecordDbn ReadFromBytes(DbnRecordHeader header, BinaryReader reader)
        {
            return Read(DbnRecordReader.AfterHeader(header, reader, TruncatedMessage));
        }

        /// <summary>Reads a whole record, its header first, from its bytes in place.</summary>
        /// <param name="recordBytes">The record's bytes, as many as its length byte gives.</param>
        internal static ImbalanceRecordDbn Read(ReadOnlySpan<byte> recordBytes)
        {
            return Read(new DbnRecordReader(recordBytes, TruncatedMessage));
        }

        private static ImbalanceRecordDbn Read(DbnRecordReader reader)
        {
            ImbalanceRecordDbn record = new ImbalanceRecordDbn();
            record.RecordType = reader.RecordType;
            record.PublisherId = reader.PublisherId;
            record.InstrumentId = reader.InstrumentId;
            record.TsEventUtc = reader.TsEventUtc;
            record.TsReceivedUtc = reader.ReadTimestamp();
            record.RefPrice = reader.ReadPrice();
            ulong auctionTimeNanoseconds = reader.ReadUInt64();
            record.AuctionTime = auctionTimeNanoseconds == 0 || auctionTimeNanoseconds == DatabentoConstants.UndefinedTimestamp ? null : Utils.FromUnixNs(auctionTimeNanoseconds).UtcDateTime;
#pragma warning disable CS0618 // kept filled for existing callers
            record.AuctionTimeUtc = Utils.FromUnixNs(auctionTimeNanoseconds).UtcDateTime;
#pragma warning restore CS0618
            record.ContinuousBookClearingPrice = reader.ReadPrice();
            record.AuctionInterestClearingPrice = reader.ReadPrice();
            record.SsrFillingPrice = reader.ReadPrice();
            record.IndicativeMatchPrice = reader.ReadPrice();
            record.UpperCollar = reader.ReadPrice();
            record.LowerCollar = reader.ReadPrice();
            record.PairedQty = reader.ReadUInt32();
            record.TotalImbalanceQty = reader.ReadUInt32();
            record.MarketImbalanceQty = reader.ReadUInt32();
            record.UnpairedQty = reader.ReadUInt32();
            record.AuctionType = (char)reader.ReadByte();
            record.Side = (char)reader.ReadByte();
            record.AuctionStatus = reader.ReadByte();
            record.FreezeStatus = reader.ReadByte();
            record.NumExtensions = reader.ReadByte();
            record.UnpairedSide = (char)reader.ReadByte();
            record.SignificantImbalance = (char)reader.ReadByte();
            reader.Skip(1); // reserved
            return record;
        }

        /// <summary>
        /// Writes this record, header first, in the 112-byte DBN layout <see cref="ReadFromBytes"/> reads. Undefined values are written as DBN's undefined values,
        /// and nothing is written when a value is refused.
        /// </summary>
        /// <param name="writer">Writer to write the record to.</param>
        /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
        /// <exception cref="ArgumentException">A value is one the record's DBN field cannot hold.</exception>
        public void WriteToBytes(BinaryWriter writer)
        {
            ArgumentNullException.ThrowIfNull(writer);
            DbnRecordWriter recordWriter = new DbnRecordWriter(stackalloc byte[112]);
            recordWriter.Header(this.RecordType, this.PublisherId, this.InstrumentId, this.TsEventUtc);
            recordWriter.WriteTimestamp(this.TsReceivedUtc, "ts_recv");
            recordWriter.WritePrice(this.RefPrice, "ref_price");
            recordWriter.WriteTimestamp(this.AuctionTime, "auction_time");
            recordWriter.WritePrice(this.ContinuousBookClearingPrice, "cont_book_clr_price");
            recordWriter.WritePrice(this.AuctionInterestClearingPrice, "auct_interest_clr_price");
            recordWriter.WritePrice(this.SsrFillingPrice, "ssr_filling_price");
            recordWriter.WritePrice(this.IndicativeMatchPrice, "ind_match_price");
            recordWriter.WritePrice(this.UpperCollar, "upper_collar");
            recordWriter.WritePrice(this.LowerCollar, "lower_collar");
            recordWriter.WriteUInt32(this.PairedQty);
            recordWriter.WriteUInt32(this.TotalImbalanceQty);
            recordWriter.WriteUInt32(this.MarketImbalanceQty);
            recordWriter.WriteUInt32(this.UnpairedQty);
            recordWriter.WriteByte(DbnFieldWriter.Char(this.AuctionType, "auction_type"));
            recordWriter.WriteByte(DbnFieldWriter.Char(this.Side, "side"));
            recordWriter.WriteByte(this.AuctionStatus);
            recordWriter.WriteByte(this.FreezeStatus);
            recordWriter.WriteByte(this.NumExtensions);
            recordWriter.WriteByte(DbnFieldWriter.Char(this.UnpairedSide, "unpaired_side"));
            recordWriter.WriteByte(DbnFieldWriter.Char(this.SignificantImbalance, "significant_imbalance"));
            recordWriter.WriteTo(writer);
        }

        DateTime? IRecord.TsEventUtc => UndefinedValues.Timestamp(this.TsEventUtc);

        DateTime? IImbalanceRecord.TsReceivedUtc => UndefinedValues.Timestamp(this.TsReceivedUtc);

        DateTime? IImbalanceRecord.AuctionTime => UndefinedValues.Timestamp(this.AuctionTime);

        double? IImbalanceRecord.RefPrice => UndefinedValues.Price(this.RefPrice);

        double? IImbalanceRecord.ContinuousBookClearingPrice => UndefinedValues.Price(this.ContinuousBookClearingPrice);

        double? IImbalanceRecord.AuctionInterestClearingPrice => UndefinedValues.Price(this.AuctionInterestClearingPrice);

        double? IImbalanceRecord.SsrFillingPrice => UndefinedValues.Price(this.SsrFillingPrice);

        double? IImbalanceRecord.IndicativeMatchPrice => UndefinedValues.Price(this.IndicativeMatchPrice);

        double? IImbalanceRecord.UpperCollar => UndefinedValues.Price(this.UpperCollar);

        double? IImbalanceRecord.LowerCollar => UndefinedValues.Price(this.LowerCollar);
    }
}
