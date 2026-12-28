using System;
using System.IO;

namespace Databento.CSharpApiClient.DataModel.Dbn
{
    /// <summary>
    /// A Market-by-Price depth-1 record deserialized from a DBN binary stream. Schema: <c>mbp-1</c> — rtype <c>Mbp1</c> (0x01). Each record captures a single order-book event
    /// (add/modify/delete/trade) plus the resulting best bid and offer.
    /// </summary>
    public sealed class Mbp1RecordDbn : IMbp1Record
    {
        private const string TruncatedMessage = "Truncated DBN MBP-1 record.";

        /// <summary>
        /// DBN record-type discriminator (<see cref="RType.Mbp1"/>).
        /// </summary>
        public RType RecordType { get; set; }

        /// <summary>
        /// Publisher that sourced this message.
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
        /// Order price (converted from nano-integer to double).
        /// </summary>
        public double Price { get; set; }

        /// <summary>
        /// Order quantity in lots.
        /// </summary>
        public uint Size { get; set; }

        /// <summary>
        /// Order-book action that triggered this update.
        /// </summary>
        public OrderBookAction Action { get; set; }

        /// <summary>
        /// Side of the triggering order.
        /// </summary>
        public TradeAggressor Side { get; set; }

        /// <summary>
        /// Message info flags.
        /// </summary>
        public MessageInfoBits Flags { get; set; }

        /// <summary>
        /// Price level at which the event occurred (0 = top of book).
        /// </summary>
        public byte Depth { get; set; }

        /// <summary>
        /// Timestamp when the gateway received this message, in UTC.
        /// </summary>
        public DateTime TsReceivedUtc { get; set; }

        /// <summary>
        /// Nanosecond latency delta from venue receipt to gateway receipt.
        /// </summary>
        public int TsInDelta { get; set; }

        /// <summary>
        /// Venue sequence number for ordering within the same nanosecond.
        /// </summary>
        public uint Sequence { get; set; }

        /// <summary>
        /// Best bid price after applying this event.
        /// </summary>
        public double BidPrice { get; set; }

        /// <summary>
        /// Best ask price after applying this event.
        /// </summary>
        public double AskPrice { get; set; }

        /// <summary>
        /// Quantity available at the best bid.
        /// </summary>
        public uint BidSize { get; set; }

        /// <summary>
        /// Quantity available at the best ask.
        /// </summary>
        public uint AskSize { get; set; }

        /// <summary>
        /// Number of orders resting at the best bid.
        /// </summary>
        public uint BidCount { get; set; }

        /// <summary>
        /// Number of orders resting at the best ask.
        /// </summary>
        public uint AskCount { get; set; }

        /// <summary>
        /// Requested symbol this record belongs to, in the request's input symbology, from the symbol mappings in the stream's metadata;
        /// <see langword="null"/> when they do not map the record's instrument on its date. A record from the live gateway carries its contract's raw symbol instead, from the session's
        /// symbol-mapping records, such as <c>ESH7</c> for an <c>ES.FUT</c> subscription; <see langword="null"/> until a mapping names its instrument.
        /// </summary>
        public string Symbol { get; set; }

        /// <summary>
        /// Deserializes an MBP-1 record body from <paramref name="reader"/> using the already-parsed <paramref name="header"/>.
        /// </summary>
        /// <param name="header">Pre-read 16-byte record header.</param>
        /// <param name="reader">Reader positioned immediately after the header bytes.</param>
        public static Mbp1RecordDbn ReadFromBytes(DbnRecordHeader header, BinaryReader reader)
        {
            return Read(DbnRecordReader.AfterHeader(header, reader, TruncatedMessage));
        }

        /// <summary>
        /// Reads a whole record, its header first, from its bytes in place.
        /// </summary>
        /// <param name="recordBytes">The record's bytes, as many as its length byte gives.</param>
        internal static Mbp1RecordDbn Read(ReadOnlySpan<byte> recordBytes)
        {
            return Read(new DbnRecordReader(recordBytes, TruncatedMessage));
        }

        private static Mbp1RecordDbn Read(DbnRecordReader reader)
        {
            Mbp1RecordDbn record = new Mbp1RecordDbn();
            record.RecordType = reader.RecordType;
            record.PublisherId = reader.PublisherId;
            record.InstrumentId = reader.InstrumentId;
            record.TsEventUtc = reader.TsEventUtc;
            record.Price = reader.ReadPrice();
            record.Size = reader.ReadUInt32();
            record.Action = (OrderBookAction)reader.ReadByte();
            record.Side = Utils.ReadSide(reader.ReadByte());
            record.Flags = (MessageInfoBits)reader.ReadByte();
            record.Depth = reader.ReadByte();
            record.TsReceivedUtc = reader.ReadTimestamp();
            record.TsInDelta = reader.ReadInt32();
            record.Sequence = reader.ReadUInt32();
            record.BidPrice = reader.ReadPrice();
            record.AskPrice = reader.ReadPrice();
            record.BidSize = reader.ReadUInt32();
            record.AskSize = reader.ReadUInt32();
            record.BidCount = reader.ReadUInt32();
            record.AskCount = reader.ReadUInt32();
            return record;
        }

        /// <summary>
        /// Writes this record, header first, in the 80-byte DBN layout <see cref="ReadFromBytes"/> reads. Undefined values are written as DBN's undefined values,
        /// and nothing is written when a value is refused.
        /// </summary>
        /// <param name="writer">Writer to write the record to.</param>
        /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
        /// <exception cref="ArgumentException">A value is one the record's DBN field cannot hold.</exception>
        public void WriteToBytes(BinaryWriter writer)
        {
            ArgumentNullException.ThrowIfNull(writer);
            DbnRecordWriter recordWriter = new DbnRecordWriter(stackalloc byte[80]);
            recordWriter.Header(this.RecordType, this.PublisherId, this.InstrumentId, this.TsEventUtc);
            recordWriter.WritePrice(this.Price, "price");
            recordWriter.WriteUInt32(this.Size);
            recordWriter.WriteByte((byte)this.Action);
            recordWriter.WriteSide(this.Side);
            recordWriter.WriteByte((byte)this.Flags);
            recordWriter.WriteByte(this.Depth);
            recordWriter.WriteTimestamp(this.TsReceivedUtc, "ts_recv");
            recordWriter.WriteInt32(this.TsInDelta);
            recordWriter.WriteUInt32(this.Sequence);
            recordWriter.WritePrice(this.BidPrice, "bid_px");
            recordWriter.WritePrice(this.AskPrice, "ask_px");
            recordWriter.WriteUInt32(this.BidSize);
            recordWriter.WriteUInt32(this.AskSize);
            recordWriter.WriteUInt32(this.BidCount);
            recordWriter.WriteUInt32(this.AskCount);
            recordWriter.WriteTo(writer);
        }

        DateTime? IRecord.TsEventUtc => UndefinedValues.Timestamp(this.TsEventUtc);

        double? IMbp1Record.Price => UndefinedValues.Price(this.Price);

        double? IMbp1Record.BidPrice => UndefinedValues.Price(this.BidPrice);

        double? IMbp1Record.AskPrice => UndefinedValues.Price(this.AskPrice);

        DateTime? IMbp1Record.TsReceivedUtc => UndefinedValues.Timestamp(this.TsReceivedUtc);
    }
}
