using System;
using System.IO;

namespace Databento.CSharpApiClient.DataModel.Dbn
{
    /// <summary>
    /// A venue-local Best Bid and Offer snapshot record deserialized from a DBN binary stream. Covers schemas <c>bbo-1s</c> (rtype <c>Bbo1S</c> = 0xC3) and <c>bbo-1m</c> (rtype <c>Bbo1M</c> = 0xC4).
    /// Record body is 64 bytes; total record = 80 bytes (length_byte = 20).
    /// </summary>
    public sealed class BboRecordDbn : IBboRecord
    {
        private const string TruncatedMessage = "Truncated DBN BBO record.";

        /// <summary>
        /// DBN record-type discriminator (<see cref="RType.Bbo1S"/> or <see cref="RType.Bbo1M"/>).
        /// </summary>
        public RType RecordType { get; set; }

        /// <summary>
        /// Publisher that sourced this snapshot.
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
        /// Reference price at the time of the snapshot (display-scaled).
        /// </summary>
        public double Price { get; set; }

        /// <summary>
        /// Reference size in lots at the time of the snapshot.
        /// </summary>
        public uint Size { get; set; }

        /// <summary>
        /// Side of the reference order.
        /// </summary>
        public TradeAggressor Side { get; set; }

        /// <summary>
        /// Message info flags.
        /// </summary>
        public MessageInfoBits Flags { get; set; }

        /// <summary>
        /// Timestamp when the gateway received this message, in UTC.
        /// </summary>
        public DateTime TsReceivedUtc { get; set; }

        /// <summary>
        /// Venue sequence number for ordering within the same nanosecond.
        /// </summary>
        public uint Sequence { get; set; }

        /// <summary>
        /// Best bid and ask price level at the time of the snapshot.
        /// </summary>
        public Mbp1LevelDbn Level { get; set; }

        /// <summary>
        /// Requested symbol this record belongs to, in the request's input symbology, from the symbol mappings in the stream's metadata;
        /// <see langword="null"/> when they do not map the record's instrument on its date. A record from the live gateway carries its contract's raw symbol instead, from the session's
        /// symbol-mapping records, such as <c>ESH7</c> for an <c>ES.FUT</c> subscription; <see langword="null"/> until a mapping names its instrument.
        /// </summary>
        public string Symbol { get; set; }

        /// <summary>
        /// Deserializes a BBO record body from <paramref name="reader"/> using the already-parsed <paramref name="header"/>.
        /// </summary>
        /// <param name="header">Pre-read 16-byte record header.</param>
        /// <param name="reader">Reader positioned immediately after the header bytes.</param>
        public static BboRecordDbn ReadFromBytes(DbnRecordHeader header, BinaryReader reader)
        {
            return Read(DbnRecordReader.AfterHeader(header, reader, TruncatedMessage));
        }

        /// <summary>
        /// Reads a whole record, its header first, from its bytes in place.
        /// </summary>
        /// <param name="recordBytes">The record's bytes, as many as its length byte gives.</param>
        internal static BboRecordDbn Read(ReadOnlySpan<byte> recordBytes)
        {
            return Read(new DbnRecordReader(recordBytes, TruncatedMessage));
        }

        private static BboRecordDbn Read(DbnRecordReader reader)
        {
            BboRecordDbn record = new BboRecordDbn();
            record.RecordType = reader.RecordType;
            record.PublisherId = reader.PublisherId;
            record.InstrumentId = reader.InstrumentId;
            record.TsEventUtc = reader.TsEventUtc;
            record.Price = reader.ReadPrice();
            record.Size = reader.ReadUInt32();
            reader.Skip(1); // reserved (action slot)
            record.Side = Utils.ReadSide(reader.ReadByte());
            record.Flags = (MessageInfoBits)reader.ReadByte();
            reader.Skip(1); // reserved (depth slot)
            record.TsReceivedUtc = reader.ReadTimestamp();
            reader.Skip(4); // reserved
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
            recordWriter.Skip(1); // reserved (action slot)
            recordWriter.WriteSide(this.Side);
            recordWriter.WriteByte((byte)this.Flags);
            recordWriter.Skip(1); // reserved (depth slot)
            recordWriter.WriteTimestamp(this.TsReceivedUtc, "ts_recv");
            recordWriter.Skip(4); // reserved
            recordWriter.WriteUInt32(this.Sequence);
            Mbp1LevelDbn.Required(this.Level, "level").Write(ref recordWriter);
            recordWriter.WriteTo(writer);
        }

        DateTime? IRecord.TsEventUtc => UndefinedValues.Timestamp(this.TsEventUtc);

        double? IBboRecord.Price => UndefinedValues.Price(this.Price);

        double? IBboRecord.BidPrice => UndefinedValues.Price(this.Level?.BidPrice);

        double? IBboRecord.AskPrice => UndefinedValues.Price(this.Level?.AskPrice);

        uint IBboRecord.BidSize => this.Level?.BidSize ?? 0;

        uint IBboRecord.AskSize => this.Level?.AskSize ?? 0;

        uint IBboRecord.BidCount => this.Level?.BidCount ?? 0;

        uint IBboRecord.AskCount => this.Level?.AskCount ?? 0;

        DateTime? IBboRecord.TsReceivedUtc => UndefinedValues.Timestamp(this.TsReceivedUtc);
    }
}
