using System;
using System.IO;

namespace Databento.CSharpApiClient.DataModel.Dbn
{
    /// <summary>
    /// A consolidated market-by-price depth-1 record deserialized from a DBN binary stream. Schema: <c>cmbp-1</c> — rtype <c>Cmbp1</c> (0xB1). Binary layout is identical to TCBBO
    /// (<see cref="TcbboRecordDbn"/>); only the rtype differs. Record body is 64 bytes (32-byte event + 32-byte consolidated level); total record = 80 bytes (length_byte = 20).
    /// </summary>
    public sealed class Cmbp1RecordDbn : ICmbp1Record
    {
        private const string TruncatedMessage = "Truncated DBN CMBP-1 record.";

        /// <summary>DBN record-type discriminator (<see cref="RType.Cmbp1"/>).</summary>
        public RType RecordType { get; set; }

        /// <summary>Publisher that sourced this message.</summary>
        public ushort PublisherId { get; set; }

        /// <summary>Databento numeric instrument identifier.</summary>
        public uint InstrumentId { get; set; }

        /// <summary>Event timestamp at the venue, in UTC.</summary>
        public DateTime TsEventUtc { get; set; }

        /// <summary>Order price (display-scaled).</summary>
        public double Price { get; set; }

        /// <summary>Order quantity in lots.</summary>
        public uint Size { get; set; }

        /// <summary>Order-book action that triggered this update.</summary>
        public OrderBookAction Action { get; set; }

        /// <summary>Side of the triggering order.</summary>
        public TradeAggressor Side { get; set; }

        /// <summary>Message info flags.</summary>
        public MessageInfoBits Flags { get; set; }

        /// <summary>Always 0: the cmbp-1 record has no depth; DBN reserves this byte.</summary>
        [Obsolete("The cmbp-1 record has no depth, so this is always 0.")]
        public byte Depth { get; set; }

        /// <summary>Timestamp when the gateway received this message, in UTC.</summary>
        public DateTime TsReceivedUtc { get; set; }

        /// <summary>Nanosecond latency delta from venue receipt to gateway receipt.</summary>
        public int TsInDelta { get; set; }

        /// <summary>Always 0: the cmbp-1 record has no sequence; DBN reserves these bytes.</summary>
        [Obsolete("The cmbp-1 record has no sequence, so this is always 0.")]
        public uint Sequence { get; set; }

        /// <summary>Consolidated NBBO level after this event.</summary>
        public CbboLevelDbn Level { get; set; }

        /// <summary>
        /// Requested symbol this record belongs to, in the request's input symbology, from the symbol mappings in the stream's metadata;
        /// <see langword="null"/> when they do not map the record's instrument on its date. A record from the live gateway carries its contract's raw symbol instead, from the session's
        /// symbol-mapping records, such as <c>ESH7</c> for an <c>ES.FUT</c> subscription; <see langword="null"/> until a mapping names its instrument.
        /// </summary>
        public string Symbol { get; set; }

        /// <summary>
        /// Deserializes a CMBP-1 record body from <paramref name="reader"/> using the already-parsed <paramref name="header"/>.
        /// </summary>
        /// <param name="header">Pre-read 16-byte record header.</param>
        /// <param name="reader">Reader positioned immediately after the header bytes.</param>
        public static Cmbp1RecordDbn ReadFromBytes(DbnRecordHeader header, BinaryReader reader)
        {
            return Read(DbnRecordReader.AfterHeader(header, reader, TruncatedMessage));
        }

        /// <summary>Reads a whole record, its header first, from its bytes in place.</summary>
        /// <param name="recordBytes">The record's bytes, as many as its length byte gives.</param>
        internal static Cmbp1RecordDbn Read(ReadOnlySpan<byte> recordBytes)
        {
            return Read(new DbnRecordReader(recordBytes, TruncatedMessage));
        }

        private static Cmbp1RecordDbn Read(DbnRecordReader reader)
        {
            Cmbp1RecordDbn record = new Cmbp1RecordDbn();
            record.RecordType = reader.RecordType;
            record.PublisherId = reader.PublisherId;
            record.InstrumentId = reader.InstrumentId;
            record.TsEventUtc = reader.TsEventUtc;
            record.Price = reader.ReadPrice();
            record.Size = reader.ReadUInt32();
            record.Action = (OrderBookAction)reader.ReadByte();
            record.Side = Utils.ReadSide(reader.ReadByte());
            record.Flags = (MessageInfoBits)reader.ReadByte();
            reader.Skip(1); // reserved
            record.TsReceivedUtc = reader.ReadTimestamp();
            record.TsInDelta = reader.ReadInt32();
            reader.Skip(4); // reserved
            record.Level = CbboLevelDbn.Read(reader.ReadBytes(CbboLevelDbn.SizeBytes, CbboLevelDbn.TruncatedMessage));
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
            recordWriter.Skip(1); // reserved
            recordWriter.WriteTimestamp(this.TsReceivedUtc, "ts_recv");
            recordWriter.WriteInt32(this.TsInDelta);
            recordWriter.Skip(4); // reserved
            CbboLevelDbn.Required(this.Level, "level").Write(ref recordWriter);
            recordWriter.WriteTo(writer);
        }

        DateTime? IRecord.TsEventUtc => UndefinedValues.Timestamp(this.TsEventUtc);

        double? ICmbp1Record.Price => UndefinedValues.Price(this.Price);

        DateTime? ICmbp1Record.TsReceivedUtc => UndefinedValues.Timestamp(this.TsReceivedUtc);

        double? ICmbp1Record.BidPrice => UndefinedValues.Price(this.Level?.BidPrice);

        double? ICmbp1Record.AskPrice => UndefinedValues.Price(this.Level?.AskPrice);

        uint ICmbp1Record.BidSize => this.Level?.BidSize ?? 0;

        uint ICmbp1Record.AskSize => this.Level?.AskSize ?? 0;

        ushort ICmbp1Record.BidPublisherId => this.Level?.BidPublisherId ?? 0;

        ushort ICmbp1Record.AskPublisherId => this.Level?.AskPublisherId ?? 0;
    }
}
