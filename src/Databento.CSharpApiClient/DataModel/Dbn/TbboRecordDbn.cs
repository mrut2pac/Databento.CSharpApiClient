using System;
using System.IO;

namespace Databento.CSharpApiClient.DataModel.Dbn
{
    /// <summary>
    /// A trade-plus-venue-BBO record deserialized from a DBN binary stream. Schema: <c>tbbo</c> — rtype <c>Mbp1</c> (0x01) up to DBN version 3, <c>Tbbo</c> (0xC5) from version 4.
    /// Binary layout is identical to MBP-1 (<see cref="Mbp1RecordDbn"/>). Record body is 64 bytes; total record = 80 bytes (length_byte = 20).
    /// </summary>
    public sealed class TbboRecordDbn : ITbboRecord
    {
        private const string TruncatedMessage = "Truncated DBN TBBO record.";

        /// <summary>
        /// DBN record-type discriminator: <see cref="RType.Mbp1"/> up to DBN version 3, <see cref="RType.Tbbo"/> from version 4.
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
        /// Trade price (display-scaled).
        /// </summary>
        public double Price { get; set; }

        /// <summary>
        /// Trade quantity in lots.
        /// </summary>
        public uint Size { get; set; }

        /// <summary>
        /// Order-book action (typically Trade).
        /// </summary>
        public OrderBookAction Action { get; set; }

        /// <summary>
        /// Aggressor side of the trade.
        /// </summary>
        public TradeAggressor Side { get; set; }

        /// <summary>
        /// Message info flags.
        /// </summary>
        public MessageInfoBits Flags { get; set; }

        /// <summary>
        /// Price level at which the trade occurred.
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
        /// The venue's best bid and offer just before the trade.
        /// </summary>
        public Mbp1LevelDbn Level { get; set; }

        /// <summary>
        /// Requested symbol this record belongs to, in the request's input symbology, from the symbol mappings in the stream's metadata;
        /// <see langword="null"/> when they do not map the record's instrument on its date. A record from the live gateway carries its contract's raw symbol instead, from the session's
        /// symbol-mapping records, such as <c>ESH7</c> for an <c>ES.FUT</c> subscription; <see langword="null"/> until a mapping names its instrument.
        /// </summary>
        public string Symbol { get; set; }

        /// <summary>
        /// Deserializes a TBBO record body from <paramref name="reader"/> using the already-parsed <paramref name="header"/>.
        /// </summary>
        /// <param name="header">Pre-read 16-byte record header.</param>
        /// <param name="reader">Reader positioned immediately after the header bytes.</param>
        public static TbboRecordDbn ReadFromBytes(DbnRecordHeader header, BinaryReader reader)
        {
            return Read(DbnRecordReader.AfterHeader(header, reader, TruncatedMessage));
        }

        /// <summary>
        /// Reads a whole record, its header first, from its bytes in place.
        /// </summary>
        /// <param name="recordBytes">The record's bytes, as many as its length byte gives.</param>
        internal static TbboRecordDbn Read(ReadOnlySpan<byte> recordBytes)
        {
            return Read(new DbnRecordReader(recordBytes, TruncatedMessage));
        }

        private static TbboRecordDbn Read(DbnRecordReader reader)
        {
            TbboRecordDbn record = new TbboRecordDbn();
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
            record.Level = Mbp1LevelDbn.Read(reader.ReadBytes(Mbp1LevelDbn.SizeBytes, Mbp1LevelDbn.TruncatedMessage));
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
            Mbp1LevelDbn.Required(this.Level, "level").Write(ref recordWriter);
            recordWriter.WriteTo(writer);
        }

        DateTime? IRecord.TsEventUtc => UndefinedValues.Timestamp(this.TsEventUtc);

        double? ITbboRecord.Price => UndefinedValues.Price(this.Price);

        DateTime? ITbboRecord.TsReceivedUtc => UndefinedValues.Timestamp(this.TsReceivedUtc);

        double? ITbboRecord.BidPrice => UndefinedValues.Price(this.Level?.BidPrice);

        double? ITbboRecord.AskPrice => UndefinedValues.Price(this.Level?.AskPrice);

        uint ITbboRecord.BidSize => this.Level?.BidSize ?? 0;

        uint ITbboRecord.AskSize => this.Level?.AskSize ?? 0;

        uint ITbboRecord.BidCount => this.Level?.BidCount ?? 0;

        uint ITbboRecord.AskCount => this.Level?.AskCount ?? 0;
    }
}
