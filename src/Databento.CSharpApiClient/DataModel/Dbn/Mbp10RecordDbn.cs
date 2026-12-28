using System;
using System.Collections.Generic;
using System.IO;

namespace Databento.CSharpApiClient.DataModel.Dbn
{
    /// <summary>
    /// A Market-by-Price depth-10 record deserialized from a DBN binary stream. Schema: <c>mbp-10</c> — rtype <c>Mbp10</c> (0x0A). Record body is 352 bytes (32-byte event + 10 × 32-byte level);
    /// total record = 368 bytes (length_byte = 92).
    /// </summary>
    public sealed class Mbp10RecordDbn : IMbp10Record
    {
        private const string TruncatedMessage = "Truncated DBN MBP-10 record.";

        /// <summary>
        /// DBN record-type discriminator (<see cref="RType.Mbp10"/>).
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
        /// Order price that triggered this event (display-scaled).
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
        /// Top 10 price levels resulting from this event (index 0 = best bid/ask).
        /// </summary>
        public Mbp1LevelDbn[] Levels { get; set; }

        /// <summary>
        /// Requested symbol this record belongs to, in the request's input symbology, from the symbol mappings in the stream's metadata;
        /// <see langword="null"/> when they do not map the record's instrument on its date. A record from the live gateway carries its contract's raw symbol instead, from the session's
        /// symbol-mapping records, such as <c>ESH7</c> for an <c>ES.FUT</c> subscription; <see langword="null"/> until a mapping names its instrument.
        /// </summary>
        public string Symbol { get; set; }

        /// <summary>
        /// Deserializes an MBP-10 record body from <paramref name="reader"/> using the already-parsed <paramref name="header"/>.
        /// </summary>
        /// <param name="header">Pre-read 16-byte record header.</param>
        /// <param name="reader">Reader positioned immediately after the header bytes.</param>
        public static Mbp10RecordDbn ReadFromBytes(DbnRecordHeader header, BinaryReader reader)
        {
            return Read(DbnRecordReader.AfterHeader(header, reader, TruncatedMessage));
        }

        /// <summary>
        /// Reads a whole record, its header first, from its bytes in place.
        /// </summary>
        /// <param name="recordBytes">The record's bytes, as many as its length byte gives.</param>
        internal static Mbp10RecordDbn Read(ReadOnlySpan<byte> recordBytes)
        {
            return Read(new DbnRecordReader(recordBytes, TruncatedMessage));
        }

        private static Mbp10RecordDbn Read(DbnRecordReader reader)
        {
            Mbp10RecordDbn record = new Mbp10RecordDbn();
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
            record.Levels = new Mbp1LevelDbn[10];
            for(int i = 0; i < 10; ++i)
            {
                record.Levels[i] = Mbp1LevelDbn.Read(reader.ReadBytes(Mbp1LevelDbn.SizeBytes, Mbp1LevelDbn.TruncatedMessage));
            }

            return record;
        }

        /// <summary>
        /// Writes this record, header first, in the 368-byte DBN layout <see cref="ReadFromBytes"/> reads. Undefined values are written as DBN's undefined values,
        /// and nothing is written when a value is refused.
        /// </summary>
        /// <param name="writer">Writer to write the record to.</param>
        /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
        /// <exception cref="ArgumentException">A value is one the record's DBN field cannot hold.</exception>
        public void WriteToBytes(BinaryWriter writer)
        {
            ArgumentNullException.ThrowIfNull(writer);
            DbnRecordWriter recordWriter = new DbnRecordWriter(stackalloc byte[368]);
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
            if(this.Levels == null || this.Levels.Length != 10)
            {
                throw DbnFieldWriter.Invalid("levels", this.Levels == null ? "null" : this.Levels.Length.ToString(System.Globalization.CultureInfo.InvariantCulture), "an MBP-10 record has 10 levels");
            }

            foreach(Mbp1LevelDbn level in this.Levels)
            {
                Mbp1LevelDbn.Required(level, "levels").Write(ref recordWriter);
            }

            recordWriter.WriteTo(writer);
        }

        DateTime? IRecord.TsEventUtc => UndefinedValues.Timestamp(this.TsEventUtc);

        double? IMbp10Record.Price => UndefinedValues.Price(this.Price);

        DateTime? IMbp10Record.TsReceivedUtc => UndefinedValues.Timestamp(this.TsReceivedUtc);

        IReadOnlyList<IBookLevel> IMbp10Record.Levels => (IReadOnlyList<IBookLevel>)this.Levels ?? Array.Empty<IBookLevel>();
    }
}
