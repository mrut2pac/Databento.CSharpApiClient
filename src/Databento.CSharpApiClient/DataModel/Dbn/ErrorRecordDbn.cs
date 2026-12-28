using System;
using System.IO;

namespace Databento.CSharpApiClient.DataModel.Dbn
{
    /// <summary>
    /// An error record deserialized from a DBN binary stream, as the live gateway sends one for a refused subscription, a symbol that failed to resolve and the like: rtype <c>Error</c> (0x15).
    /// The record is 320 bytes in DBN v2 and v3 (a 302-byte message, a code and an is-last flag) and 80 bytes in v1 (a 64-byte message only).
    /// </summary>
    public sealed class ErrorRecordDbn : IRecord
    {
        private const string TruncatedMessage = "Truncated DBN Error record.";

        private const int V2RecordBytes = 320;

        private const int V1RecordBytes = 80;

        private const int V2MessageBytes = 302;

        private const int V1MessageBytes = 64;

        /// <summary>
        /// DBN record-type discriminator (<see cref="RType.Error"/>).
        /// </summary>
        public RType RecordType { get; set; }

        /// <summary>
        /// Publisher identifier; 0 for the gateway's own records.
        /// </summary>
        public ushort PublisherId { get; set; }

        /// <summary>
        /// Databento numeric instrument identifier; 0 for the gateway's own records.
        /// </summary>
        public uint InstrumentId { get; set; }

        /// <summary>
        /// Event timestamp of the record, in UTC.
        /// </summary>
        public DateTime TsEventUtc { get; set; }

        /// <summary>
        /// The gateway's message, such as <c>Failed to resolve symbol: ZZZZ9</c>.
        /// </summary>
        public string Message { get; set; }

        /// <summary>
        /// What the record reports; <see langword="null"/> when the code is unset (255), as the gateway sends it for a schema the license does not cover, and in DBN v1, which does not carry it.
        /// A code byte DBN does not define reads as that number, which no member names.
        /// </summary>
        public LiveErrorCode? Code { get; set; }

        /// <summary>
        /// Whether this is the last record of a message the gateway split over several; <see langword="null"/> in DBN v1, which does not carry it.
        /// </summary>
        public bool? IsLast { get; set; }

        /// <summary>
        /// <see langword="null"/> as read: an error record belongs to no instrument's symbol.
        /// </summary>
        public string Symbol { get; set; }

        /// <summary>
        /// Deserializes an error record body from <paramref name="reader"/> using the already-parsed <paramref name="header"/>, in the layout its record length gives.
        /// </summary>
        /// <param name="header">Pre-read 16-byte record header.</param>
        /// <param name="reader">Reader positioned immediately after the header bytes.</param>
        public static ErrorRecordDbn ReadFromBytes(DbnRecordHeader header, BinaryReader reader)
        {
            return Read(DbnRecordReader.AfterHeader(header, reader, TruncatedMessage));
        }

        /// <summary>
        /// Reads a whole record, its header first, from its bytes in place.
        /// </summary>
        /// <param name="recordBytes">The record's bytes, as many as its length byte gives.</param>
        internal static ErrorRecordDbn Read(ReadOnlySpan<byte> recordBytes)
        {
            return Read(new DbnRecordReader(recordBytes, TruncatedMessage));
        }

        private static ErrorRecordDbn Read(DbnRecordReader reader)
        {
            ErrorRecordDbn record = new ErrorRecordDbn();
            record.RecordType = reader.RecordType;
            record.PublisherId = reader.PublisherId;
            record.InstrumentId = reader.InstrumentId;
            record.TsEventUtc = reader.TsEventUtc;
            DbnRecordReader.CheckLength(reader.RecordLength, V1RecordBytes, V2RecordBytes, "Error");
            if(reader.RecordLength == V2RecordBytes)
            {
                record.Message = reader.ReadCString(V2MessageBytes);
                byte code = reader.ReadByte();
                record.Code = code == DatabentoConstants.UnsetRecordCode ? null : (LiveErrorCode)code;
                record.IsLast = reader.ReadByte() != 0;
            }
            else
            {
                record.Message = reader.ReadCString(V1MessageBytes);
            }

            return record;
        }

        /// <summary>
        /// Writes this record, header first, in the layout <see cref="ReadFromBytes"/> reads for the DBN version: 320 bytes in v2 and v3, 80 bytes in v1, which leaves out the code and the
        /// is-last flag. An unset code is written as 255 and an unset is-last flag as 0. Nothing is written when a value is refused.
        /// </summary>
        /// <param name="writer">Writer to write the record to.</param>
        /// <param name="dbnVersion">DBN version of the stream: 1, 2 or 3.</param>
        /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="dbnVersion"/> is not 1, 2 or 3.</exception>
        /// <exception cref="ArgumentException">A value is one the record's DBN field cannot hold, such as a message longer than the version's field.</exception>
        public void WriteToBytes(BinaryWriter writer, byte dbnVersion)
        {
            ArgumentNullException.ThrowIfNull(writer);
            ArgumentOutOfRangeException.ThrowIfZero(dbnVersion);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(dbnVersion, (byte)3);

            bool isVersion1 = dbnVersion == 1;
            DbnRecordWriter recordWriter = new DbnRecordWriter(stackalloc byte[isVersion1 ? V1RecordBytes : V2RecordBytes]);
            recordWriter.Header(this.RecordType, this.PublisherId, this.InstrumentId, this.TsEventUtc);
            if(isVersion1)
            {
                recordWriter.WriteCString(this.Message, V1MessageBytes, "err");
            }
            else
            {
                recordWriter.WriteCString(this.Message, V2MessageBytes, "err");
                recordWriter.WriteByte(this.Code.HasValue ? (byte)this.Code.Value : DatabentoConstants.UnsetRecordCode);
                recordWriter.WriteByte(this.IsLast == true ? (byte)1 : (byte)0);
            }

            recordWriter.WriteTo(writer);
        }

        DateTime? IRecord.TsEventUtc => UndefinedValues.Timestamp(this.TsEventUtc);
    }
}
