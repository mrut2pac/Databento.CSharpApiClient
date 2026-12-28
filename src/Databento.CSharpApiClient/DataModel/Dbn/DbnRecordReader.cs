using System;
using System.Buffers.Binary;
using System.IO;
using System.Text;

namespace Databento.CSharpApiClient.DataModel.Dbn
{
    /// <summary>
    /// Reads one DBN record in place, little-endian, field after field from the start of its body: the reverse of <see cref="DbnRecordWriter"/>.
    /// A read past the end of the body throws <see cref="InvalidDataException"/> with the message the reader was given, as the record types' readers report a record shorter than their layout.
    /// </summary>
    internal ref struct DbnRecordReader
    {
        private readonly ReadOnlySpan<byte> body;

        private readonly string truncatedMessage;

        private int position;

        /// <summary>
        /// Reads the header of a whole record, its 16-byte header first, and stands at the start of its body.
        /// </summary>
        public DbnRecordReader(ReadOnlySpan<byte> recordBytes, string truncatedMessage)
        {
            if(recordBytes.Length < DbnRecordHeader.SizeBytes)
            {
                throw new InvalidDataException(truncatedMessage);
            }

            this.RecordLength = recordBytes[0] * 4;
            this.RecordType = (RType)recordBytes[1];
            this.PublisherId = BinaryPrimitives.ReadUInt16LittleEndian(recordBytes.Slice(2));
            this.InstrumentId = BinaryPrimitives.ReadUInt32LittleEndian(recordBytes.Slice(4));
            this.TsEventUtc = Utils.FromUnixNs(BinaryPrimitives.ReadUInt64LittleEndian(recordBytes.Slice(8))).UtcDateTime;
            this.body = recordBytes.Slice(DbnRecordHeader.SizeBytes);
            this.truncatedMessage = truncatedMessage;
            this.position = 0;
        }

        /// <summary>
        /// Stands at the start of a body whose header was read already, or, with a <see langword="null"/> header, of a part of a body, such as a level.
        /// </summary>
        public DbnRecordReader(DbnRecordHeader header, ReadOnlySpan<byte> body, string truncatedMessage)
        {
            if(header != null)
            {
                this.RecordLength = header.RecordLength;
                this.RecordType = header.RecordType;
                this.PublisherId = header.PublisherId;
                this.InstrumentId = header.InstrumentId;
                this.TsEventUtc = header.TsEventUtc;
            }

            this.body = body;
            this.truncatedMessage = truncatedMessage;
            this.position = 0;
        }

        /// <summary>
        /// Gets the record's length in bytes, header included, as its length byte gives it.
        /// </summary>
        public int RecordLength { get; }

        public RType RecordType { get; }

        public ushort PublisherId { get; }

        public uint InstrumentId { get; }

        public DateTime TsEventUtc { get; }

        /// <summary>
        /// Gets the body, for the readers that read their fields at fixed offsets.
        /// </summary>
        public readonly ReadOnlySpan<byte> Body => this.body;

        /// <summary>
        /// Reads the body of the record that follows a header read from <paramref name="reader"/>: what the public <c>ReadFromBytes(header, BinaryReader)</c> methods read, consuming the record whole.
        /// </summary>
        public static DbnRecordReader AfterHeader(DbnRecordHeader header, BinaryReader reader, string truncatedMessage)
        {
            return new DbnRecordReader(header, reader.ReadBytes(header.RecordLength - DbnRecordHeader.SizeBytes), truncatedMessage);
        }

        /// <summary>
        /// Refuses a record whose length is neither its DBN v1 layout's nor its v2 and v3 layout's, as a corrupt length byte or a later DBN version gives, rather than read it in the wrong layout.
        /// </summary>
        public static void CheckLength(int recordLength, int v1Bytes, int v2Bytes, string recordName)
        {
            if(recordLength != v1Bytes && recordLength != v2Bytes)
            {
                throw new InvalidDataException(
                    $"Unsupported DBN {recordName} record length {recordLength}: only DBN v1 ({v1Bytes} bytes) and v2 and v3 ({v2Bytes} bytes) are decoded.");
            }
        }

        public void Skip(int byteCount)
        {
            this.Take(byteCount);
        }

        /// <summary>
        /// Reads the next bytes of the body, such as a level, reporting a body too short for them with its own message.
        /// </summary>
        public ReadOnlySpan<byte> ReadBytes(int byteCount, string truncatedMessage)
        {
            if(this.body.Length - this.position < byteCount)
            {
                throw new InvalidDataException(truncatedMessage);
            }

            ReadOnlySpan<byte> readBytes = this.body.Slice(this.position, byteCount);
            this.position += byteCount;
            return readBytes;
        }

        public byte ReadByte()
        {
            return this.Take(1)[0];
        }

        public ushort ReadUInt16()
        {
            return BinaryPrimitives.ReadUInt16LittleEndian(this.Take(2));
        }

        public short ReadInt16()
        {
            return BinaryPrimitives.ReadInt16LittleEndian(this.Take(2));
        }

        public uint ReadUInt32()
        {
            return BinaryPrimitives.ReadUInt32LittleEndian(this.Take(4));
        }

        public int ReadInt32()
        {
            return BinaryPrimitives.ReadInt32LittleEndian(this.Take(4));
        }

        public ulong ReadUInt64()
        {
            return BinaryPrimitives.ReadUInt64LittleEndian(this.Take(8));
        }

        public long ReadInt64()
        {
            return BinaryPrimitives.ReadInt64LittleEndian(this.Take(8));
        }

        /// <summary>
        /// Reads a price in nanos as a double, DBN's undefined price as <see cref="double.NaN"/>.
        /// </summary>
        public double ReadPrice()
        {
            return Utils.NanoToDouble(this.ReadInt64());
        }

        /// <summary>
        /// Reads a timestamp in UNIX nanoseconds as a UTC time, 0 and DBN's undefined timestamp as <see cref="DateTime.MinValue"/>.
        /// </summary>
        public DateTime ReadTimestamp()
        {
            return Utils.FromUnixNs(this.ReadUInt64()).UtcDateTime;
        }

        /// <summary>
        /// Reads a timestamp in UNIX nanoseconds as a UTC time, 0 and DBN's undefined timestamp as <see langword="null"/>.
        /// </summary>
        public DateTime? ReadOptionalTimestamp()
        {
            ulong unixNanoseconds = this.ReadUInt64();
            return unixNanoseconds == 0 || unixNanoseconds == DatabentoConstants.UndefinedTimestamp ? (DateTime?)null : Utils.FromUnixNs(unixNanoseconds).UtcDateTime;
        }

        /// <summary>
        /// Reads a fixed-width C string: its ASCII text up to the first NUL, or the whole field when it has none.
        /// </summary>
        public string ReadCString(int width)
        {
            ReadOnlySpan<byte> field = this.Take(width);
            int nulIndex = field.IndexOf((byte)0);
            return Encoding.ASCII.GetString(nulIndex < 0 ? field : field.Slice(0, nulIndex));
        }

        private ReadOnlySpan<byte> Take(int byteCount)
        {
            return this.ReadBytes(byteCount, this.truncatedMessage);
        }
    }
}
