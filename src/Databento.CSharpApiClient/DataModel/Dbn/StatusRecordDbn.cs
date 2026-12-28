using System;
using System.IO;

namespace Databento.CSharpApiClient.DataModel.Dbn
{
    /// <summary>
    /// An exchange trading-status message deserialized from a DBN binary stream. Schema: <c>status</c> — rtype <c>Status</c> (0x12). Record body is 24 bytes;
    /// total record = 40 bytes (length_byte = 10).
    /// </summary>
    public sealed class StatusRecordDbn : IStatusRecord
    {
        private const string TruncatedMessage = "Truncated DBN Status record.";

        /// <summary>
        /// DBN record-type discriminator (<see cref="RType.Status"/>).
        /// </summary>
        public RType RecordType { get; set; }

        /// <summary>
        /// Publisher that sourced this status message.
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
        /// Trading-status action code, as Databento's <c>StatusAction</c> numbering. Common values: 0=None, 1=PreOpen, 2=PreCross, 3=Quoting, 4=Cross, 5=Rotation, 6=NewPriceIndication, 7=Trading,
        /// 8=Halt, 9=Pause, 10=Suspend, 11=PreClose, 12=Close, 13=PostClose, 14=SsrChange, 15=NotAvailableForTrading.
        /// </summary>
        public ushort Action { get; set; }

        /// <summary>
        /// Reason for the status change, as Databento's <c>StatusReason</c> numbering, the same for every venue (<c>0</c> = none, <c>1</c> = scheduled, <c>50</c> = LULD pause, ...).
        /// </summary>
        public ushort Reason { get; set; }

        /// <summary>
        /// Further detail on the trading event, as Databento's <c>TradingEvent</c> numbering: 0=None, 1=NoCancel, 2=ChangeTradingSession, 3=ImpliedMatchingOn, 4=ImpliedMatchingOff.
        /// </summary>
        public ushort TradingEvent { get; set; }

        /// <summary>
        /// Whether trading is currently active for this instrument, from <c>Y</c> or <c>N</c>; <see langword="null"/> when not available (<c>~</c>).
        /// </summary>
        public bool? IsTrading { get; set; }

        /// <summary>
        /// Whether quoting is currently permitted for this instrument, from <c>Y</c> or <c>N</c>; <see langword="null"/> when not available (<c>~</c>).
        /// </summary>
        public bool? IsQuoting { get; set; }

        /// <summary>
        /// Whether short-sell restrictions are in effect, from <c>Y</c> or <c>N</c>; <see langword="null"/> when not available (<c>~</c>).
        /// </summary>
        public bool? IsShortSellRestricted { get; set; }

        /// <summary>
        /// Requested symbol this record belongs to, in the request's input symbology, from the symbol mappings in the stream's metadata;
        /// <see langword="null"/> when they do not map the record's instrument on its date. A record from the live gateway carries its contract's raw symbol instead, from the session's
        /// symbol-mapping records, such as <c>ESH7</c> for an <c>ES.FUT</c> subscription; <see langword="null"/> until a mapping names its instrument.
        /// </summary>
        public string Symbol { get; set; }

        /// <summary>
        /// Deserializes a status record body from <paramref name="reader"/> using the already-parsed <paramref name="header"/>.
        /// </summary>
        /// <param name="header">Pre-read 16-byte record header.</param>
        /// <param name="reader">Reader positioned immediately after the header bytes.</param>
        public static StatusRecordDbn ReadFromBytes(DbnRecordHeader header, BinaryReader reader)
        {
            return Read(DbnRecordReader.AfterHeader(header, reader, TruncatedMessage));
        }

        /// <summary>
        /// Reads a whole record, its header first, from its bytes in place.
        /// </summary>
        /// <param name="recordBytes">The record's bytes, as many as its length byte gives.</param>
        internal static StatusRecordDbn Read(ReadOnlySpan<byte> recordBytes)
        {
            return Read(new DbnRecordReader(recordBytes, TruncatedMessage));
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
            record.IsTrading = ReadFlag(reader.ReadByte());
            record.IsQuoting = ReadFlag(reader.ReadByte());
            record.IsShortSellRestricted = ReadFlag(reader.ReadByte());
            return record;
        }

        /// <summary>
        /// Writes this record, header first, in the 40-byte DBN layout <see cref="ReadFromBytes"/> reads, the three flags as <c>'Y'</c> or <c>'N'</c>, and <c>'~'</c> (not available) when
        /// <see langword="null"/>. Nothing is written when a value is refused.
        /// </summary>
        /// <param name="writer">Writer to write the record to.</param>
        /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
        /// <exception cref="ArgumentException">A value is one the record's DBN field cannot hold.</exception>
        public void WriteToBytes(BinaryWriter writer)
        {
            ArgumentNullException.ThrowIfNull(writer);
            DbnRecordWriter recordWriter = new DbnRecordWriter(stackalloc byte[40]);
            recordWriter.Header(this.RecordType, this.PublisherId, this.InstrumentId, this.TsEventUtc);
            recordWriter.WriteTimestamp(this.TsReceivedUtc, "ts_recv");
            recordWriter.WriteUInt16(this.Action);
            recordWriter.WriteUInt16(this.Reason);
            recordWriter.WriteUInt16(this.TradingEvent);
            recordWriter.WriteByte(ToFlagByte(this.IsTrading));
            recordWriter.WriteByte(ToFlagByte(this.IsQuoting));
            recordWriter.WriteByte(ToFlagByte(this.IsShortSellRestricted));
            recordWriter.WriteTo(writer);
        }

        // a flag byte: Y, N or ~ (not available); any other byte reads as not available too
        private static bool? ReadFlag(byte flag)
        {
            return flag switch
            {
                (byte)'Y' => true,
                (byte)'N' => false,
                _ => null,
            };
        }

        private static byte ToFlagByte(bool? flag)
        {
            return flag switch
            {
                true => (byte)'Y',
                false => (byte)'N',
                null => (byte)'~',
            };
        }

        DateTime? IRecord.TsEventUtc => UndefinedValues.Timestamp(this.TsEventUtc);

        DateTime? IStatusRecord.TsReceivedUtc => UndefinedValues.Timestamp(this.TsReceivedUtc);
    }
}
