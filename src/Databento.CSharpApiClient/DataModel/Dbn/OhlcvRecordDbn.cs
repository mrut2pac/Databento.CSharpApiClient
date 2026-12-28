using System;
using System.IO;

namespace Databento.CSharpApiClient.DataModel.Dbn
{
    /// <summary>
    /// An OHLCV bar record deserialized from a DBN binary stream. Covers schemas <c>ohlcv-1s</c>, <c>ohlcv-1m</c>, <c>ohlcv-1h</c>, <c>ohlcv-1d</c>, and <c>ohlcv-eod</c>. Record body is 40 bytes;
    /// total record = 56 bytes (length_byte = 14).
    /// </summary>
    public sealed class OhlcvRecordDbn : IOhlcvRecord
    {
        private const string TruncatedMessage = "Truncated DBN OHLCV record.";

        /// <summary>
        /// DBN record-type discriminator (one of the <c>Ohlcv*</c> RType values).
        /// </summary>
        public RType RecordType { get; set; }

        /// <summary>
        /// Publisher that sourced this bar.
        /// </summary>
        public ushort PublisherId { get; set; }

        /// <summary>
        /// Databento numeric instrument identifier.
        /// </summary>
        public uint InstrumentId { get; set; }

        /// <summary>
        /// Timestamp of the bar's open (start of interval), in UTC.
        /// </summary>
        public DateTime TsEventUtc { get; set; }

        /// <summary>
        /// Open price of the bar interval (display-scaled).
        /// </summary>
        public double Open { get; set; }

        /// <summary>
        /// Highest traded price within the bar interval (display-scaled).
        /// </summary>
        public double High { get; set; }

        /// <summary>
        /// Lowest traded price within the bar interval (display-scaled).
        /// </summary>
        public double Low { get; set; }

        /// <summary>
        /// Close price of the bar interval (display-scaled).
        /// </summary>
        public double Close { get; set; }

        /// <summary>
        /// Total traded volume within the bar interval (in lots).
        /// </summary>
        public ulong Volume { get; set; }

        /// <summary>
        /// Requested symbol this record belongs to, in the request's input symbology, from the symbol mappings in the stream's metadata;
        /// <see langword="null"/> when they do not map the record's instrument on its date. A record from the live gateway carries its contract's raw symbol instead, from the session's
        /// symbol-mapping records, such as <c>ESH7</c> for an <c>ES.FUT</c> subscription; <see langword="null"/> until a mapping names its instrument.
        /// </summary>
        public string Symbol { get; set; }

        /// <summary>
        /// Deserializes an OHLCV record body from <paramref name="reader"/> using the already-parsed <paramref name="header"/>.
        /// </summary>
        /// <param name="header">Pre-read 16-byte record header.</param>
        /// <param name="reader">Reader positioned immediately after the header bytes.</param>
        public static OhlcvRecordDbn ReadFromBytes(DbnRecordHeader header, BinaryReader reader)
        {
            return Read(DbnRecordReader.AfterHeader(header, reader, TruncatedMessage));
        }

        /// <summary>
        /// Reads a whole record, its header first, from its bytes in place.
        /// </summary>
        /// <param name="recordBytes">The record's bytes, as many as its length byte gives.</param>
        internal static OhlcvRecordDbn Read(ReadOnlySpan<byte> recordBytes)
        {
            return Read(new DbnRecordReader(recordBytes, TruncatedMessage));
        }

        private static OhlcvRecordDbn Read(DbnRecordReader reader)
        {
            OhlcvRecordDbn record = new OhlcvRecordDbn();
            record.RecordType = reader.RecordType;
            record.PublisherId = reader.PublisherId;
            record.InstrumentId = reader.InstrumentId;
            record.TsEventUtc = reader.TsEventUtc;
            record.Open = reader.ReadPrice();
            record.High = reader.ReadPrice();
            record.Low = reader.ReadPrice();
            record.Close = reader.ReadPrice();
            record.Volume = reader.ReadUInt64();
            return record;
        }

        /// <summary>
        /// Writes this record, header first, in the 56-byte DBN layout <see cref="ReadFromBytes"/> reads. Undefined values are written as DBN's undefined values,
        /// and nothing is written when a value is refused.
        /// </summary>
        /// <param name="writer">Writer to write the record to.</param>
        /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
        /// <exception cref="ArgumentException">A value is one the record's DBN field cannot hold.</exception>
        public void WriteToBytes(BinaryWriter writer)
        {
            ArgumentNullException.ThrowIfNull(writer);
            DbnRecordWriter recordWriter = new DbnRecordWriter(stackalloc byte[56]);
            recordWriter.Header(this.RecordType, this.PublisherId, this.InstrumentId, this.TsEventUtc);
            recordWriter.WritePrice(this.Open, "open");
            recordWriter.WritePrice(this.High, "high");
            recordWriter.WritePrice(this.Low, "low");
            recordWriter.WritePrice(this.Close, "close");
            recordWriter.WriteUInt64(this.Volume);
            recordWriter.WriteTo(writer);
        }

        DateTime? IRecord.TsEventUtc => UndefinedValues.Timestamp(this.TsEventUtc);
    }
}
