using System;
using System.IO;

namespace Databento.CSharpApiClient.DataModel.Dbn
{
    /// <summary>
    /// A symbol-mapping record deserialized from a DBN binary stream, as the live gateway sends one for each instrument a subscription resolves to: rtype <c>SymbolMapping</c> (0x16).
    /// The record is 176 bytes in DBN v2 and v3 (symbol-type bytes and 71-byte symbols) and 80 bytes in v1 (22-byte symbols, no symbol-type bytes).
    /// </summary>
    public sealed class SymbolMappingRecordDbn : IRecord
    {
        private const string TruncatedMessage = "Truncated DBN SymbolMapping record.";

        private const int V2RecordBytes = 176;

        private const int V1RecordBytes = 80;

        private const int V2SymbolBytes = 71;

        private const int V1SymbolBytes = 22;

        /// <summary>
        /// DBN record-type discriminator (<see cref="RType.SymbolMapping"/>).
        /// </summary>
        public RType RecordType { get; set; }

        /// <summary>
        /// Publisher of the mapped instrument.
        /// </summary>
        public ushort PublisherId { get; set; }

        /// <summary>
        /// Databento numeric instrument identifier the mapping is for.
        /// </summary>
        public uint InstrumentId { get; set; }

        /// <summary>
        /// Event timestamp of the record, in UTC.
        /// </summary>
        public DateTime TsEventUtc { get; set; }

        /// <summary>
        /// Symbol type of <see cref="STypeInSymbol"/>, such as <see cref="DbnSType.Parent"/>; <see langword="null"/> in DBN v1, which does not carry it. In v2 and v3 a record without one
        /// reads as <see cref="DbnSType.Null"/>, which is also how <see langword="null"/> is written.
        /// </summary>
        public DbnSType? STypeIn { get; set; }

        /// <summary>
        /// The symbol as the subscription named it, such as <c>ES.FUT</c>.
        /// </summary>
        public string STypeInSymbol { get; set; }

        /// <summary>
        /// Symbol type of <see cref="STypeOutSymbol"/>, such as <see cref="DbnSType.RawSymbol"/>; <see langword="null"/> in DBN v1, which does not carry it. In v2 and v3 a record without one
        /// reads as <see cref="DbnSType.Null"/>, which is also how <see langword="null"/> is written.
        /// </summary>
        public DbnSType? STypeOut { get; set; }

        /// <summary>
        /// The symbol the instrument maps to, such as the contract's raw symbol <c>ESZ6</c>.
        /// </summary>
        public string STypeOutSymbol { get; set; }

        /// <summary>
        /// Start of the mapping's validity, in UTC; <see langword="null"/> when unset.
        /// </summary>
        public DateTime? StartUtc { get; set; }

        /// <summary>
        /// End of the mapping's validity, in UTC; <see langword="null"/> when it has none, as the live gateway sends it (DBN's undefined timestamp).
        /// </summary>
        public DateTime? EndUtc { get; set; }

        /// <summary>
        /// The instrument's symbol, when a client fills it in; <see langword="null"/> as read from the bytes, which carry the mapping's two symbols instead.
        /// </summary>
        public string Symbol { get; set; }

        /// <summary>
        /// Deserializes a symbol-mapping record body from <paramref name="reader"/> using the already-parsed <paramref name="header"/>, in the layout its record length gives.
        /// </summary>
        /// <param name="header">Pre-read 16-byte record header.</param>
        /// <param name="reader">Reader positioned immediately after the header bytes.</param>
        public static SymbolMappingRecordDbn ReadFromBytes(DbnRecordHeader header, BinaryReader reader)
        {
            return Read(DbnRecordReader.AfterHeader(header, reader, TruncatedMessage));
        }

        /// <summary>
        /// Reads a whole record, its header first, from its bytes in place.
        /// </summary>
        /// <param name="recordBytes">The record's bytes, as many as its length byte gives.</param>
        internal static SymbolMappingRecordDbn Read(ReadOnlySpan<byte> recordBytes)
        {
            return Read(new DbnRecordReader(recordBytes, TruncatedMessage));
        }

        private static SymbolMappingRecordDbn Read(DbnRecordReader reader)
        {
            SymbolMappingRecordDbn record = new SymbolMappingRecordDbn();
            record.RecordType = reader.RecordType;
            record.PublisherId = reader.PublisherId;
            record.InstrumentId = reader.InstrumentId;
            record.TsEventUtc = reader.TsEventUtc;
            DbnRecordReader.CheckLength(reader.RecordLength, V1RecordBytes, V2RecordBytes, "SymbolMapping");
            if(reader.RecordLength == V2RecordBytes)
            {
                record.STypeIn = (DbnSType)reader.ReadByte();
                record.STypeInSymbol = reader.ReadCString(V2SymbolBytes);
                record.STypeOut = (DbnSType)reader.ReadByte();
                record.STypeOutSymbol = reader.ReadCString(V2SymbolBytes);
            }
            else
            {
                record.STypeInSymbol = reader.ReadCString(V1SymbolBytes);
                record.STypeOutSymbol = reader.ReadCString(V1SymbolBytes);
                reader.Skip(4);
            }

            record.StartUtc = reader.ReadOptionalTimestamp();
            record.EndUtc = reader.ReadOptionalTimestamp();
            return record;
        }

        /// <summary>
        /// Writes this record, header first, in the layout <see cref="ReadFromBytes"/> reads for the DBN version: 176 bytes in v2 and v3, 80 bytes in v1, which leaves out the symbol types.
        /// An unset symbol type is written as <see cref="DbnSType.Null"/>, and an unset start or end as DBN's undefined timestamp. Nothing is written when a value is refused.
        /// </summary>
        /// <param name="writer">Writer to write the record to.</param>
        /// <param name="dbnVersion">DBN version of the stream: 1, 2 or 3.</param>
        /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="dbnVersion"/> is not 1, 2 or 3.</exception>
        /// <exception cref="ArgumentException">A value is one the record's DBN field cannot hold, such as a symbol longer than the version's field.</exception>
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
                recordWriter.WriteCString(this.STypeInSymbol, V1SymbolBytes, "stype_in_symbol");
                recordWriter.WriteCString(this.STypeOutSymbol, V1SymbolBytes, "stype_out_symbol");
                recordWriter.Skip(4);
            }
            else
            {
                recordWriter.WriteByte((byte)(this.STypeIn ?? DbnSType.Null));
                recordWriter.WriteCString(this.STypeInSymbol, V2SymbolBytes, "stype_in_symbol");
                recordWriter.WriteByte((byte)(this.STypeOut ?? DbnSType.Null));
                recordWriter.WriteCString(this.STypeOutSymbol, V2SymbolBytes, "stype_out_symbol");
            }

            recordWriter.WriteTimestamp(this.StartUtc, "start_ts");
            recordWriter.WriteTimestamp(this.EndUtc, "end_ts");
            recordWriter.WriteTo(writer);
        }

        DateTime? IRecord.TsEventUtc => UndefinedValues.Timestamp(this.TsEventUtc);
    }
}
