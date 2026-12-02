using System;
using System.IO;

namespace Databento.CSharpApiClient.DataModel.Dbn
{
    /// <summary>
    /// An exchange trading-status message deserialized from a DBN binary stream.
    /// Schema: <c>status</c> — rtype <c>Status</c> (0x12).
    /// Record body is 24 bytes; total record = 40 bytes (length_byte = 10).
    /// </summary>
    public sealed class StatusRecordDbn : IStatusRecord
    {
        private const string TruncatedMessage = "Truncated DBN Status record.";

        /// <summary>DBN record-type discriminator (<see cref="RType.Status"/>).</summary>
        public RType RecordType { get; set; }

        /// <summary>Publisher that sourced this status message.</summary>
        public ushort PublisherId { get; set; }

        /// <summary>Databento numeric instrument identifier.</summary>
        public uint InstrumentId { get; set; }

        /// <summary>Event timestamp at the venue, in UTC.</summary>
        public DateTime TsEventUtc { get; set; }

        /// <summary>Timestamp when the gateway received this message, in UTC.</summary>
        public DateTime TsReceivedUtc { get; set; }

        /// <summary>
        /// Trading-status action code, as Databento's <c>StatusAction</c> numbering. Common values: 0=None, 1=PreOpen, 2=PreCross,
        /// 3=Quoting, 4=Cross, 5=Rotation, 6=NewPriceIndication, 7=Trading, 8=Halt, 9=Pause, 10=Suspend, 11=PreClose,
        /// 12=Close, 13=PostClose, 14=SsrChange, 15=NotAvailableForTrading.
        /// </summary>
        public ushort Action { get; set; }

        /// <summary>
        /// Reason code for the status change. Exchange-defined; varies by venue.
        /// </summary>
        public ushort Reason { get; set; }

        /// <summary>
        /// Exchange-specific trading event code that triggered this status.
        /// </summary>
        public ushort TradingEvent { get; set; }

        /// <summary><see langword="true"/> if trading is currently active for this instrument; "not available" (<c>~</c>) decodes as <see langword="false"/>.</summary>
        public bool IsTrading { get; set; }

        /// <summary><see langword="true"/> if quoting is currently permitted for this instrument.</summary>
        public bool IsQuoting { get; set; }

        /// <summary><see langword="true"/> if short-sell restrictions are in effect.</summary>
        public bool IsShortSellRestricted { get; set; }

        /// <summary>
        /// Requested symbol this record belongs to, in the request's input symbology, from the symbol mappings in the stream's
        /// metadata; <see langword="null"/> when they do not map the record's instrument on its date.
        /// </summary>
        public string Symbol { get; set; }

        /// <summary>
        /// Deserialises a status record body from <paramref name="reader"/> using the
        /// already-parsed <paramref name="header"/>.
        /// </summary>
        /// <param name="header">Pre-read 16-byte record header.</param>
        /// <param name="reader">Reader positioned immediately after the header bytes.</param>
        public static StatusRecordDbn ReadFromBytes(DbnRecordHeader header, BinaryReader reader)
        {
            return Read(DbnRecordReader.AfterHeader(header, reader, TruncatedMessage));
        }

        /// <summary>Reads a whole record, its header first, from its bytes in place.</summary>
        /// <param name="record">The record's bytes, as many as its length byte gives.</param>
        internal static StatusRecordDbn Read(ReadOnlySpan<byte> record)
        {
            return Read(new DbnRecordReader(record, TruncatedMessage));
        }

        private static StatusRecordDbn Read(DbnRecordReader reader)
        {
            StatusRecordDbn record = new StatusRecordDbn();
            record.RecordType = reader.RecordType;
            record.PublisherId = reader.PublisherId;
            record.InstrumentId = reader.InstrumentId;
            record.TsEventUtc = reader.TsEventUtc;
            record.TsReceivedUtc = reader.ReadTimestamp();
            record.Action = reader.ReadUInt16();
            record.Reason = reader.ReadUInt16();
            record.TradingEvent = reader.ReadUInt16();
            record.IsTrading = reader.ReadByte() == (byte)'Y';
            record.IsQuoting = reader.ReadByte() == (byte)'Y';
            record.IsShortSellRestricted = reader.ReadByte() == (byte)'Y';
            return record;
        }

        /// <summary>
        /// Writes this record, header first, in the 40-byte DBN layout <see cref="ReadFromBytes"/> reads, the three flags as
        /// <c>'Y'</c> or <c>'N'</c>. A flag DBN sent as <c>'~'</c> (not available) was read as <see langword="false"/>, so it is
        /// written as <c>'N'</c>. Nothing is written when a value is refused.
        /// </summary>
        /// <param name="writer">Writer to write the record to.</param>
        /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
        /// <exception cref="ArgumentException">A value is one the record's DBN field cannot hold.</exception>
        public void WriteToBytes(BinaryWriter writer)
        {
            ArgumentNullException.ThrowIfNull(writer);
            DbnRecordWriter record = new DbnRecordWriter(stackalloc byte[40]);
            record.Header(this.RecordType, this.PublisherId, this.InstrumentId, this.TsEventUtc);
            record.WriteTimestamp(this.TsReceivedUtc, "ts_recv");
            record.WriteUInt16(this.Action);
            record.WriteUInt16(this.Reason);
            record.WriteUInt16(this.TradingEvent);
            record.WriteByte(this.IsTrading ? (byte)'Y' : (byte)'N');
            record.WriteByte(this.IsQuoting ? (byte)'Y' : (byte)'N');
            record.WriteByte(this.IsShortSellRestricted ? (byte)'Y' : (byte)'N');
            record.WriteTo(writer);
        }

        DateTime? IRecord.TsEventUtc => UndefinedValues.Timestamp(this.TsEventUtc);

        DateTime? IStatusRecord.TsReceivedUtc => UndefinedValues.Timestamp(this.TsReceivedUtc);
    }
}
