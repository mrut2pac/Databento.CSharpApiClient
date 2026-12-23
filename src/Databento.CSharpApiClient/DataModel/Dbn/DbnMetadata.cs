using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Databento.CSharpApiClient.DataModel.Dbn
{
    /// <summary>
    /// Parsed DBN stream metadata header. Every DBN stream begins with the magic bytes <c>DBN</c> followed by a version byte, the metadata length and this metadata block.
    /// </summary>
    public sealed class DbnMetadata
    {
        /// <summary>DBN format version: 1, 2 or 3. The API still serves v1 for some data (e.g. OPRA.PILLAR, XNAS.ITCH) and v3 for other data (e.g. GLBX.MDP3).</summary>
        public byte Version { get; set; }

        /// <summary>Dataset identifier embedded in the stream (e.g. <c>"XNAS.ITCH"</c>).</summary>
        public string Dataset { get; set; }

        /// <summary>Schema of the records that follow.</summary>
        public DbnSchema Schema { get; set; }

        /// <summary>Inclusive start of the time range covered by this stream.</summary>
        public DateTimeOffset Start { get; set; }

        /// <summary>Exclusive end of the time range, or <see langword="null"/> if open-ended.</summary>
        public DateTimeOffset? End { get; set; }

        /// <summary>Maximum number of records in the stream, or <see langword="null"/> if unlimited.</summary>
        public ulong? Limit { get; set; }

        /// <summary>Input symbol type used when requesting this stream.</summary>
        public DbnSType STypeIn { get; set; }

        /// <summary>Output symbol type used in the symbol mappings.</summary>
        public DbnSType STypeOut { get; set; }

        /// <summary>Whether a <c>ts_out</c> field is appended to each record.</summary>
        public bool TsOut { get; set; }

        /// <summary>Fixed width of symbol C-strings in the mappings section (22 for v1, read from the stream for v2 and v3).</summary>
        public ushort SymbolCStrLen { get; set; }

        /// <summary>Raw schema definition bytes (may be empty).</summary>
        public byte[] SchemaDefinition { get; set; }

        /// <summary>Input symbols that were requested.</summary>
        public List<string> Symbols { get; set; } = new List<string>();

        /// <summary>Input symbols that were only partially resolved.</summary>
        public List<string> Partial { get; set; } = new List<string>();

        /// <summary>Input symbols for which no data was found.</summary>
        public List<string> NotFound { get; set; } = new List<string>();

        /// <summary>Symbol mappings from stype_in to stype_out for the stream's time range.</summary>
        public List<DbnSymbolMapping> Mappings { get; set; } = new List<DbnSymbolMapping>();

        /// <summary>
        /// Parses a <see cref="DbnMetadata"/> instance from the beginning of a DBN stream. Reads the 4-byte prelude (<c>DBN</c> magic + version), the metadata-length prefix,
        /// and the full metadata block.
        /// </summary>
        /// <param name="binaryReader">
        /// A <see cref="BinaryReader"/> positioned at the very start of a DBN stream (little-endian).
        /// </param>
        /// <returns>The parsed <see cref="DbnMetadata"/>.</returns>
        /// <exception cref="InvalidDataException">The stream does not start with a valid DBN header.</exception>
        /// <exception cref="EndOfStreamException">The stream was truncated before the metadata could be fully read.</exception>
        public static DbnMetadata ReadFromBinaryReader(BinaryReader binaryReader)
        {
            // Prelude: 'D','B','N' + version(u8) + metadata_length(u32 LE)
            byte firstByte = binaryReader.ReadByte(), secondByte = binaryReader.ReadByte(), thirdByte = binaryReader.ReadByte();
            if(firstByte != (byte)'D' || secondByte != (byte)'B' || thirdByte != (byte)'N')
            {
                throw new InvalidDataException("Invalid DBN stream: missing 'DBN' magic.");
            }

            byte version = binaryReader.ReadByte();
            if(version < 1 || version > 3)
            {
                throw new InvalidDataException(string.Format(CultureInfo.InvariantCulture, "Unsupported DBN version {0}; versions 1 to 3 are read.", version));
            }

            uint metadataLength = binaryReader.ReadUInt32();
            if(metadataLength == 0)
            {
                throw new InvalidDataException("Invalid DBN metadata: zero length.");
            }

            if(metadataLength > int.MaxValue)
            {
                throw new InvalidDataException("Metadata length overflow.");
            }

            byte[] metadataBytes = binaryReader.ReadBytes((int)metadataLength);
            if(metadataBytes.Length != metadataLength) throw new EndOfStreamException("Truncated DBN metadata.");

            DbnMetadata metadata = new DbnMetadata();
            metadata.Version = version;

            using(MemoryStream metadataStream = new MemoryStream(metadataBytes, false))
            using(BinaryReader metadataReader = new BinaryReader(metadataStream, Encoding.UTF8, false))
            {
                // ---- Fixed header fields (top section) ----
                // dataset: char[16]
                metadata.Dataset = ReadFixedCString(metadataReader, 16);

                // schema: u16 (0xFFFF => null)
                metadata.Schema = (DbnSchema)metadataReader.ReadUInt16();

                // start: u64 ns
                metadata.Start = Utils.FromUnixNs(metadataReader.ReadUInt64());

                // end: u64 ns (u64::MAX, as Databento's encoder writes an open end, or 0 => None)
                ulong endNanoseconds = metadataReader.ReadUInt64();
                metadata.End = (endNanoseconds == 0 || endNanoseconds == DatabentoConstants.UndefinedTimestamp) ? (DateTimeOffset?)null : Utils.FromUnixNs(endNanoseconds);

                // limit: u64 (0 => None)
                ulong recordLimit = metadataReader.ReadUInt64();
                metadata.Limit = (recordLimit == 0) ? (ulong?)null : recordLimit;

                // record_count: u64, in v1 only (later versions dropped it). Skipping it misplaces every field below.
                if(version == 1)
                {
                    metadataReader.ReadUInt64();
                }

                // stype_in: u8 (0xFF => Null)
                metadata.STypeIn = (DbnSType)metadataReader.ReadByte();

                // stype_out: u8
                metadata.STypeOut = (DbnSType)metadataReader.ReadByte();

                // ts_out: u8
                metadata.TsOut = metadataReader.ReadByte() != 0;

                // ---- Bottom section (version-dependent) ----
                // symbol_cstr_len: u16 (v2 and later). In v1 it's always 22.
                ushort symbolWidth;
                if(version == 1)
                {
                    symbolWidth = 22;
                }
                else
                {
                    symbolWidth = metadataReader.ReadUInt16();
                }
                metadata.SymbolCStrLen = symbolWidth;

                // skip reserved padding bytes
                if(version == 1)
                {
                    SkipExact(metadataReader, 47);
                }
                else
                {
                    SkipExact(metadataReader, 53);
                }

                // schema_definition_length + bytes
                uint schemaDefinitionLength = metadataReader.ReadUInt32();
                if(schemaDefinitionLength > int.MaxValue) throw new InvalidDataException("schema_definition_length overflow.");
                metadata.SchemaDefinition = (schemaDefinitionLength == 0) ? Array.Empty<byte>() : metadataReader.ReadBytes((int)schemaDefinitionLength);
                if(metadata.SchemaDefinition.Length != schemaDefinitionLength) throw new EndOfStreamException("Truncated schema_definition.");

                // symbols_length + [char[symbol_cstr_len]] * N
                uint symbolCount = metadataReader.ReadUInt32();
                metadata.Symbols = ReadFixedCStringVector(metadataReader, symbolCount, symbolWidth);

                // partial_length + [char[symbol_cstr_len]] * N
                uint partialCount = metadataReader.ReadUInt32();
                metadata.Partial = ReadFixedCStringVector(metadataReader, partialCount, symbolWidth);

                // not_found_length + [char[symbol_cstr_len]] * N
                uint notFoundCount = metadataReader.ReadUInt32();
                metadata.NotFound = ReadFixedCStringVector(metadataReader, notFoundCount, symbolWidth);

                // mappings_length + SymbolMapping[mappings_length]
                uint mappingCount = metadataReader.ReadUInt32();
                if(mappingCount > 1_000_000U) throw new InvalidDataException("mappings_length too large.");
                for(uint i = 0; i < mappingCount; i++)
                {
                    metadata.Mappings.Add(ReadSymbolMapping(metadataReader, symbolWidth));
                }

                // Only zero padding may follow the last field. Anything else means the layout was misread, which would
                // otherwise go unnoticed and leave the symbols and mappings wrong.
                byte[] remainingBytes = metadataReader.ReadBytes((int)(metadataStream.Length - metadataStream.Position));
                if(Array.Exists(remainingBytes, value => value != 0))
                {
                    throw new InvalidDataException(string.Format(CultureInfo.InvariantCulture,
                        "Malformed DBN v{0} metadata: {1} bytes left over after its last field.", version, remainingBytes.Length));
                }
            }

            return metadata;
        }

        /// <summary>The earlier name of <see cref="ReadFromBinaryReader"/>.</summary>
        /// <param name="binaryReader">A <see cref="BinaryReader"/> positioned at the very start of a DBN stream.</param>
        [Obsolete("Renamed to ReadFromBinaryReader.")]
        public static DbnMetadata FromBinaryReader(BinaryReader binaryReader)
        {
            return ReadFromBinaryReader(binaryReader);
        }

        /// <summary>
        /// Writes this metadata as the start of a DBN stream, in the layout of its <see cref="Version"/> that <see cref="ReadFromBinaryReader"/> reads:
        /// the <c>DBN</c> prelude, the metadata length and the metadata block, laid out as Databento's encoder lays it out
        /// (<c>record_count</c> in v1 only, the block padded to a multiple of 8 bytes in v3 only).
        /// </summary>
        /// <param name="binaryWriter">Writer positioned at the start of the stream.</param>
        /// <remarks>
        /// A <see cref="SymbolCStrLen"/> of 0 takes the version's width: 22 in v1, 71 in v2 and v3. An open <see cref="End"/> is written as <c>u64::MAX</c>, no <see cref="Limit"/> as 0,
        /// and v1's <c>record_count</c> as <c>u64::MAX</c> (unknown). Nothing is written when a value is refused.
        /// </remarks>
        /// <exception cref="ArgumentNullException"><paramref name="binaryWriter"/> is <see langword="null"/>.</exception>
        /// <exception cref="ArgumentException">The version is not 1, 2 or 3, the symbols of a v1 stream are not 22 bytes wide, or text is not ASCII or too wide for its field.</exception>
        public void WriteToBinaryWriter(BinaryWriter binaryWriter)
        {
            ArgumentNullException.ThrowIfNull(binaryWriter);
            binaryWriter.Write(this.ToBytes());
        }

        private byte[] ToBytes()
        {
            byte version = this.Version;
            if(version < 1 || version > 3)
            {
                throw new ArgumentException(string.Format(CultureInfo.InvariantCulture, "Unsupported DBN version {0}; versions 1 to 3 are written.", version));
            }

            int symbolWidth = this.SymbolCStrLen != 0 ? this.SymbolCStrLen : version == 1 ? 22 : 71;
            if(version == 1 && symbolWidth != 22)
            {
                throw new ArgumentException(string.Format(CultureInfo.InvariantCulture, "DBN v1 symbols are 22 bytes wide, not {0}.", symbolWidth));
            }

            using(MemoryStream metadataStream = new MemoryStream())
            using(BinaryWriter metadataWriter = new BinaryWriter(metadataStream, Encoding.ASCII, leaveOpen: true))
            {
                metadataWriter.Write((byte)'D');
                metadataWriter.Write((byte)'B');
                metadataWriter.Write((byte)'N');
                metadataWriter.Write(version);
                metadataWriter.Write(0u); // metadata_length, set below

                WriteFixedCString(metadataWriter, this.Dataset, 16, "dataset");
                metadataWriter.Write((ushort)this.Schema);
                metadataWriter.Write(this.Start == DateTimeOffset.MinValue ? 0UL : DbnFieldWriter.Timestamp(this.Start, "start"));
                metadataWriter.Write(!this.End.HasValue || this.End.Value == DateTimeOffset.MinValue ? DatabentoConstants.UndefinedTimestamp : DbnFieldWriter.Timestamp(this.End.Value, "end"));
                metadataWriter.Write(this.Limit ?? 0UL);
                if(version == 1)
                {
                    metadataWriter.Write(ulong.MaxValue); // record_count: unknown
                }

                metadataWriter.Write((byte)this.STypeIn);
                metadataWriter.Write((byte)this.STypeOut);
                metadataWriter.Write(this.TsOut ? (byte)1 : (byte)0);
                if(version != 1)
                {
                    metadataWriter.Write((ushort)symbolWidth);
                }

                metadataWriter.Write(new byte[version == 1 ? 47 : 53]); // reserved

                byte[] schemaDefinition = this.SchemaDefinition ?? Array.Empty<byte>();
                metadataWriter.Write((uint)schemaDefinition.Length);
                metadataWriter.Write(schemaDefinition);
                WriteFixedCStringVector(metadataWriter, this.Symbols, symbolWidth, "symbol");
                WriteFixedCStringVector(metadataWriter, this.Partial, symbolWidth, "partial symbol");
                WriteFixedCStringVector(metadataWriter, this.NotFound, symbolWidth, "not_found symbol");

                List<DbnSymbolMapping> mappings = this.Mappings ?? new List<DbnSymbolMapping>();
                metadataWriter.Write((uint)mappings.Count);
                foreach(DbnSymbolMapping mapping in mappings)
                {
                    if(mapping == null)
                    {
                        throw new ArgumentException("The metadata's symbol mappings hold a null mapping.");
                    }

                    WriteFixedCString(metadataWriter, mapping.RawSymbol, symbolWidth, "mapping raw_symbol");
                    List<DbnMappingInterval> intervals = mapping.Intervals ?? new List<DbnMappingInterval>();
                    metadataWriter.Write((uint)intervals.Count);
                    foreach(DbnMappingInterval interval in intervals)
                    {
                        if(interval == null)
                        {
                            throw new ArgumentException("The symbol mapping of " + mapping.RawSymbol + " holds a null interval.");
                        }

                        metadataWriter.Write(interval.StartDate);
                        metadataWriter.Write(interval.EndDate);
                        WriteFixedCString(metadataWriter, interval.Symbol, symbolWidth, "mapping symbol");
                    }
                }

                // DBN v3 pads the block to a multiple of 8 bytes, as Databento's encoder does; v1 and v2 do not
                int metadataLength = (int)metadataStream.Length - 8;
                if(version == 3 && metadataLength % 8 != 0)
                {
                    metadataWriter.Write(new byte[8 - metadataLength % 8]);
                    metadataLength = (int)metadataStream.Length - 8;
                }

                metadataWriter.Flush();
                byte[] metadataBlock = metadataStream.ToArray();
                BinaryPrimitives.WriteUInt32LittleEndian(metadataBlock.AsSpan(4), (uint)metadataLength);

                return metadataBlock;
            }
        }

        private static void WriteFixedCString(BinaryWriter writer, string value, int width, string field)
        {
            byte[] fieldBytes = new byte[width];
            DbnFieldWriter.CString(fieldBytes, value, field);
            writer.Write(fieldBytes);
        }

        private static void WriteFixedCStringVector(BinaryWriter writer, List<string> values, int width, string field)
        {
            values ??= new List<string>();
            writer.Write((uint)values.Count);
            foreach(string value in values)
            {
                WriteFixedCString(writer, value, width, field);
            }
        }

        private static void SkipExact(BinaryReader reader, int byteCount)
        {
            if(byteCount <= 0)
            {
                return;
            }

            int bytesRead = reader.ReadBytes(byteCount).Length;
            if(bytesRead != byteCount)
            {
                throw new EndOfStreamException("Truncated while skipping reserved bytes.");
            }
        }

        // Fixed ASCII C-string with padding: read exactly width bytes, trim at first NUL, then trim trailing spaces.
        private static string ReadFixedCString(BinaryReader reader, int width)
        {
            byte[] textBytes = reader.ReadBytes(width);
            if(textBytes.Length != width) throw new EndOfStreamException("Truncated fixed C-string.");
            int textLength = Array.IndexOf<byte>(textBytes, 0);
            if(textLength < 0) textLength = width; // no NUL found, take full width
                                     // Trim trailing spaces from the portion before NUL
            while(textLength > 0 && textBytes[textLength - 1] == (byte)' ') textLength--;
            return textLength == 0 ? string.Empty : Encoding.ASCII.GetString(textBytes, 0, textLength);
        }

        // Reads count C strings, each symbolWidth bytes wide.
        private static List<string> ReadFixedCStringVector(BinaryReader reader, uint count, int symbolWidth)
        {
            if(count > 1_000_000U) throw new InvalidDataException("Vector too large.");
            List<string> values = new List<string>((int)Math.Min(count, (uint)int.MaxValue));
            for(uint i = 0; i < count; i++)
                values.Add(ReadFixedCString(reader, symbolWidth));
            return values;
        }

        private static DbnMappingInterval ReadMappingInterval(BinaryReader reader, int symbolWidth)
        {
            DbnMappingInterval interval = new DbnMappingInterval();
            interval.StartDate = reader.ReadUInt32();
            interval.EndDate = reader.ReadUInt32();
            interval.Symbol = ReadFixedCString(reader, symbolWidth); // stype_out symbol, fixed width
            return interval;
        }

        private static DbnSymbolMapping ReadSymbolMapping(BinaryReader reader, int symbolWidth)
        {
            DbnSymbolMapping mapping = new DbnSymbolMapping();
            mapping.RawSymbol = ReadFixedCString(reader, symbolWidth); // stype_in raw symbol
            uint intervalCount = reader.ReadUInt32();
            if(intervalCount > 1_000_000U) throw new InvalidDataException("interval_length too large.");
            for(uint i = 0; i < intervalCount; i++)
                mapping.Intervals.Add(ReadMappingInterval(reader, symbolWidth));
            return mapping;
        }
    }
}
