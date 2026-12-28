using System;
using System.IO;
using System.Text;

using Databento.CSharpApiClient.DataModel.Dbn;

namespace Databento.CSharpApiClient.UnitTests
{
    /// <summary>
    /// Builds a minimal valid DBN v2 binary stream for use in unit tests. The produced bytes can be wrapped in an HttpResponseMessage and fed to the clients without touching any network.
    /// </summary>
    internal static class DbnBinaryBuilder
    {
        // =====================================================================================
        // Record-level byte counts (header + body, no ts_out padding).
        // Header is always 16 bytes (1+1+2+4+8).
        // =====================================================================================

        /// <summary>
        /// Total byte size of a CBBO record (header=16 + body=64).
        /// </summary>
        internal const int CbboRecordBytes = 80;

        /// <summary>
        /// Total byte size of a Trades record (header=16 + body=32).
        /// </summary>
        internal const int TradesRecordBytes = 48;

        /// <summary>
        /// Total byte size of an MBP-1 record (header=16 + body=64).
        /// </summary>
        internal const int Mbp1RecordBytes = 80;

        /// <summary>
        /// Total byte size of an MBO record (header=16 + body=40).
        /// </summary>
        internal const int MboRecordBytes = 56;

        /// <summary>
        /// Total byte size of an MBP-10 record (header=16 + body=352).
        /// </summary>
        internal const int Mbp10RecordBytes = 368;

        /// <summary>
        /// Total byte size of a BBO record (header=16 + body=64).
        /// </summary>
        internal const int BboRecordBytes = 80;

        /// <summary>
        /// Total byte size of a TBBO record (header=16 + body=64).
        /// </summary>
        internal const int TbboRecordBytes = 80;

        /// <summary>
        /// Total byte size of a TCBBO record (header=16 + body=64).
        /// </summary>
        internal const int TcbboRecordBytes = 80;

        /// <summary>
        /// Total byte size of a CMBP-1 record (header=16 + body=64).
        /// </summary>
        internal const int Cmbp1RecordBytes = 80;

        /// <summary>
        /// Total byte size of an OHLCV record (header=16 + body=40).
        /// </summary>
        internal const int OhlcvRecordBytes = 56;

        /// <summary>
        /// Total byte size of a Statistics record (header=16 + body=44).
        /// </summary>
        internal const int StatisticsRecordBytes = 60;

        /// <summary>
        /// Total byte size of a DBN v3 Statistics record (header=16 + body=64).
        /// </summary>
        internal const int StatisticsRecordBytesV3 = 80;

        /// <summary>
        /// Total byte size of a Status record (header=16 + body=24).
        /// </summary>
        internal const int StatusRecordBytes = 40;

        /// <summary>
        /// Total byte size of an Imbalance record (header=16 + body=96).
        /// </summary>
        internal const int ImbalanceRecordBytes = 112;

        // =====================================================================================
        // Stream builders
        // =====================================================================================

        /// <summary>
        /// Returns a DBN v2 byte stream containing the supplied CBBO records.
        /// </summary>
        public static byte[] BuildCbboStream(params CbboSeed[] records)
        {
            using(MemoryStream dbnStream = new MemoryStream())
            using(BinaryWriter writer = new BinaryWriter(dbnStream, Encoding.ASCII, leaveOpen: true))
            {
                WriteMetadata(writer, schema: 0xC0 /*Cbbo1S*/);
                foreach(CbboSeed seed in records)
                    WriteCbboRecord(writer, seed);
                writer.Flush();
                return dbnStream.ToArray();
            }
        }

        /// <summary>
        /// Returns a DBN v1 byte stream containing the supplied Trades records, as the live API serves XNAS.ITCH and OPRA.PILLAR: its metadata carries the v1-only record_count.
        /// </summary>
        public static byte[] BuildTradesStreamV1(params TradesSeed[] records)
        {
            using(MemoryStream dbnStream = new MemoryStream())
            using(BinaryWriter writer = new BinaryWriter(dbnStream, Encoding.ASCII, leaveOpen: true))
            {
                WriteMetadata(writer, schema: 0x00 /*Trades*/, version: 1);
                foreach(TradesSeed seed in records)
                    WriteTradesRecord(writer, seed);
                writer.Flush();
                return dbnStream.ToArray();
            }
        }

        /// <summary>
        /// Returns a DBN v2 byte stream containing the supplied Trades records.
        /// </summary>
        public static byte[] BuildTradesStream(params TradesSeed[] records)
        {
            using(MemoryStream dbnStream = new MemoryStream())
            using(BinaryWriter writer = new BinaryWriter(dbnStream, Encoding.ASCII, leaveOpen: true))
            {
                WriteMetadata(writer, schema: 0x00 /*Trades*/);
                foreach(TradesSeed seed in records)
                    WriteTradesRecord(writer, seed);
                writer.Flush();
                return dbnStream.ToArray();
            }
        }

        /// <summary>
        /// Returns a DBN v2 byte stream containing the supplied MBP-1 records.
        /// </summary>
        public static byte[] BuildMbp1Stream(params Mbp1Seed[] records)
        {
            using(MemoryStream dbnStream = new MemoryStream())
            using(BinaryWriter writer = new BinaryWriter(dbnStream, Encoding.ASCII, leaveOpen: true))
            {
                WriteMetadata(writer, schema: 0x01 /*Mbp1*/);
                foreach(Mbp1Seed seed in records)
                    WriteMbp1Record(writer, seed);
                writer.Flush();
                return dbnStream.ToArray();
            }
        }

        /// <summary>
        /// Returns a DBN v2 byte stream containing the supplied MBO records.
        /// </summary>
        public static byte[] BuildMboStream(params MboSeed[] records)
        {
            using(MemoryStream dbnStream = new MemoryStream())
            using(BinaryWriter writer = new BinaryWriter(dbnStream, Encoding.ASCII, leaveOpen: true))
            {
                WriteMetadata(writer, schema: 0xA0 /*Mbo*/);
                foreach(MboSeed seed in records)
                    WriteMboRecord(writer, seed);
                writer.Flush();
                return dbnStream.ToArray();
            }
        }

        /// <summary>
        /// Returns a DBN v2 byte stream containing the supplied MBP-10 records.
        /// </summary>
        public static byte[] BuildMbp10Stream(params Mbp10Seed[] records)
        {
            using(MemoryStream dbnStream = new MemoryStream())
            using(BinaryWriter writer = new BinaryWriter(dbnStream, Encoding.ASCII, leaveOpen: true))
            {
                WriteMetadata(writer, schema: 0x0A /*Mbp10*/);
                foreach(Mbp10Seed seed in records)
                    WriteMbp10Record(writer, seed);
                writer.Flush();
                return dbnStream.ToArray();
            }
        }

        /// <summary>
        /// Returns a DBN v2 byte stream containing the supplied BBO records (bbo-1s or bbo-1m).
        /// </summary>
        public static byte[] BuildBboStream(byte rtype, params BboSeed[] records)
        {
            using(MemoryStream dbnStream = new MemoryStream())
            using(BinaryWriter writer = new BinaryWriter(dbnStream, Encoding.ASCII, leaveOpen: true))
            {
                WriteMetadata(writer, schema: rtype);
                foreach(BboSeed seed in records)
                    WriteBboRecord(writer, rtype, seed);
                writer.Flush();
                return dbnStream.ToArray();
            }
        }

        /// <summary>
        /// Returns a DBN v2 byte stream containing the supplied TBBO records.
        /// </summary>
        public static byte[] BuildTbboStream(params TbboSeed[] records)
        {
            using(MemoryStream dbnStream = new MemoryStream())
            using(BinaryWriter writer = new BinaryWriter(dbnStream, Encoding.ASCII, leaveOpen: true))
            {
                WriteMetadata(writer, schema: 0x03 /*Tbbo*/);
                foreach(TbboSeed seed in records)
                    WriteTbboRecord(writer, seed);
                writer.Flush();
                return dbnStream.ToArray();
            }
        }

        /// <summary>
        /// Returns a DBN v2 byte stream containing the supplied TCBBO records.
        /// </summary>
        public static byte[] BuildTcbboStream(params TcbboSeed[] records)
        {
            using(MemoryStream dbnStream = new MemoryStream())
            using(BinaryWriter writer = new BinaryWriter(dbnStream, Encoding.ASCII, leaveOpen: true))
            {
                WriteMetadata(writer, schema: 0xC2 /*Tcbbo*/);
                foreach(TcbboSeed seed in records)
                    WriteTcbboRecord(writer, 0xC2 /*Tcbbo*/, seed);
                writer.Flush();
                return dbnStream.ToArray();
            }
        }

        /// <summary>
        /// Returns a DBN v2 byte stream containing the supplied CMBP-1 records.
        /// </summary>
        public static byte[] BuildCmbp1Stream(params TcbboSeed[] records)
        {
            using(MemoryStream dbnStream = new MemoryStream())
            using(BinaryWriter writer = new BinaryWriter(dbnStream, Encoding.ASCII, leaveOpen: true))
            {
                WriteMetadata(writer, schema: 0xB1 /*Cmbp1*/);
                foreach(TcbboSeed seed in records)
                    WriteTcbboRecord(writer, 0xB1 /*Cmbp1*/, seed);
                writer.Flush();
                return dbnStream.ToArray();
            }
        }

        /// <summary>
        /// Returns a DBN v2 byte stream containing the supplied OHLCV records.
        /// </summary>
        public static byte[] BuildOhlcvStream(byte rtype, params OhlcvSeed[] records)
        {
            using(MemoryStream dbnStream = new MemoryStream())
            using(BinaryWriter writer = new BinaryWriter(dbnStream, Encoding.ASCII, leaveOpen: true))
            {
                WriteMetadata(writer, schema: rtype);
                foreach(OhlcvSeed seed in records)
                    WriteOhlcvRecord(writer, rtype, seed);
                writer.Flush();
                return dbnStream.ToArray();
            }
        }

        /// <summary>
        /// Returns a DBN v2 byte stream containing the supplied Statistics records.
        /// </summary>
        public static byte[] BuildStatisticsStream(params StatisticsSeed[] records)
        {
            using(MemoryStream dbnStream = new MemoryStream())
            using(BinaryWriter writer = new BinaryWriter(dbnStream, Encoding.ASCII, leaveOpen: true))
            {
                WriteMetadata(writer, schema: 0x18 /*Statistics*/);
                foreach(StatisticsSeed seed in records)
                    WriteStatisticsRecord(writer, seed);
                writer.Flush();
                return dbnStream.ToArray();
            }
        }

        /// <summary>
        /// Returns a byte stream of DBN v3 Statistics records, whose 80-byte layout carries a 64-bit quantity.
        /// </summary>
        public static byte[] BuildStatisticsStreamV3(params StatisticsSeed[] records)
        {
            using(MemoryStream dbnStream = new MemoryStream())
            using(BinaryWriter writer = new BinaryWriter(dbnStream, Encoding.ASCII, leaveOpen: true))
            {
                WriteMetadata(writer, schema: 0x18 /*Statistics*/, version: 3);
                foreach(StatisticsSeed seed in records)
                    WriteStatisticsRecordV3(writer, seed);
                writer.Flush();
                return dbnStream.ToArray();
            }
        }

        /// <summary>
        /// Returns a DBN v2 byte stream containing the supplied Status records.
        /// </summary>
        public static byte[] BuildStatusStream(params StatusSeed[] records)
        {
            using(MemoryStream dbnStream = new MemoryStream())
            using(BinaryWriter writer = new BinaryWriter(dbnStream, Encoding.ASCII, leaveOpen: true))
            {
                WriteMetadata(writer, schema: 0x12 /*Status*/);
                foreach(StatusSeed seed in records)
                    WriteStatusRecord(writer, seed);
                writer.Flush();
                return dbnStream.ToArray();
            }
        }

        /// <summary>
        /// Returns a DBN v2 byte stream containing the supplied Imbalance records.
        /// </summary>
        public static byte[] BuildImbalanceStream(params ImbalanceSeed[] records)
        {
            using(MemoryStream dbnStream = new MemoryStream())
            using(BinaryWriter writer = new BinaryWriter(dbnStream, Encoding.ASCII, leaveOpen: true))
            {
                WriteMetadata(writer, schema: 0x14 /*Imbalance*/);
                foreach(ImbalanceSeed seed in records)
                    WriteImbalanceRecord(writer, seed);
                writer.Flush();
                return dbnStream.ToArray();
            }
        }

        /// <summary>
        /// Returns a DBN v2 byte stream containing the supplied Definition records, each written in the record layout of <paramref name="recordVersion"/> (1 or 3), as the API serves both.
        /// </summary>
        public static byte[] BuildDefinitionStream(byte recordVersion, params DefinitionRecordDbn[] records)
        {
            using(MemoryStream dbnStream = new MemoryStream())
            using(BinaryWriter writer = new BinaryWriter(dbnStream, Encoding.ASCII, leaveOpen: true))
            {
                WriteMetadata(writer, schema: 0x13 /*Definition*/);
                foreach(DefinitionRecordDbn record in records)
                    record.WriteToBytes(writer, recordVersion);
                writer.Flush();
                return dbnStream.ToArray();
            }
        }

        /// <summary>
        /// Returns a copy of a stream built above with symbol mappings in its metadata, laid out as a historical request sends them: stype_in raw_symbol and stype_out instrument_id,
        /// each interval's symbol the instrument ID as text.
        /// </summary>
        public static byte[] WithSymbolMappings(byte[] dbnBytes, params SymbolMappingSeed[] mappings)
        {
            return WithSymbolMappings(dbnBytes, stypeOut: 0x00 /*InstrumentId*/, mappings);
        }

        /// <summary>
        /// Returns a copy of a stream built above with symbol mappings in its metadata and the given stype_out.
        /// </summary>
        public static byte[] WithSymbolMappings(byte[] dbnBytes, byte stypeOut, params SymbolMappingSeed[] mappings)
        {
            return WithSymbolMappings(dbnBytes, stypeOut, symbolWidth: 22, mappings);
        }

        /// <summary>
        /// Returns a copy of a stream built above with symbol mappings in its metadata, its symbols 71 bytes wide as the live API sends them in DBN v2 and v3.
        /// </summary>
        public static byte[] WithWideSymbolMappings(byte[] dbnBytes, params SymbolMappingSeed[] mappings)
        {
            return WithSymbolMappings(dbnBytes, stypeOut: 0x00 /*InstrumentId*/, symbolWidth: 71, mappings);
        }

        private static byte[] WithSymbolMappings(byte[] dbnBytes, byte stypeOut, ushort symbolWidth, SymbolMappingSeed[] mappings)
        {
            // the builders write a 120-byte metadata body that ends with mappings_length = 0; v1 has an 8-byte record_count
            // before stype_in and no symbol_cstr_len, its symbols always 22 bytes wide
            const int preludeLength = 8;
            const int metadataLength = 120;
            bool isVersion1 = dbnBytes[3] == 1;
            if(isVersion1 && symbolWidth != 22)
            {
                throw new ArgumentException("DBN v1 symbols are always 22 bytes wide.", nameof(symbolWidth));
            }

            int stypeInOffset = isVersion1 ? 50 : 42;
            const int symbolCStrLenOffset = 45;

            using(MemoryStream dbnStream = new MemoryStream())
            using(BinaryWriter writer = new BinaryWriter(dbnStream, Encoding.ASCII, leaveOpen: true))
            {
                using(MemoryStream mappingStream = new MemoryStream())
                using(BinaryWriter mappingWriter = new BinaryWriter(mappingStream, Encoding.ASCII, leaveOpen: true))
                {
                    mappingWriter.Write((uint)mappings.Length);
                    foreach(SymbolMappingSeed mapping in mappings)
                    {
                        WriteFixedString(mappingWriter, mapping.RawSymbol, symbolWidth);
                        mappingWriter.Write((uint)mapping.Intervals.Length);
                        foreach(SymbolMappingIntervalSeed interval in mapping.Intervals)
                        {
                            mappingWriter.Write(ToYyyyMmDd(interval.StartDate));
                            mappingWriter.Write(ToYyyyMmDd(interval.EndDate));
                            WriteFixedString(mappingWriter, interval.Symbol, symbolWidth);
                        }
                    }

                    mappingWriter.Flush();
                    byte[] mappingBytes = mappingStream.ToArray();

                    writer.Write(dbnBytes, 0, 4);
                    writer.Write((uint)(metadataLength - 4 + mappingBytes.Length));
                    byte[] bodyBytes = new byte[metadataLength - 4];
                    Array.Copy(dbnBytes, preludeLength, bodyBytes, 0, bodyBytes.Length);
                    bodyBytes[stypeInOffset] = 0x01; // RawSymbol
                    bodyBytes[stypeInOffset + 1] = stypeOut;
                    if(!isVersion1)
                    {
                        BitConverter.GetBytes(symbolWidth).CopyTo(bodyBytes, symbolCStrLenOffset);
                    }
                    writer.Write(bodyBytes);
                    writer.Write(mappingBytes);
                }

                writer.Write(dbnBytes, preludeLength + metadataLength, dbnBytes.Length - preludeLength - metadataLength);
                writer.Flush();
                return dbnStream.ToArray();
            }
        }

        private static uint ToYyyyMmDd(DateOnly date)
        {
            return (uint)(date.Year * 10000 + date.Month * 100 + date.Day);
        }

        // =====================================================================================
        // Metadata block
        // =====================================================================================

        private static void WriteMetadata(BinaryWriter writer, ushort schema, byte version = 2)
        {
            // DBN prelude: 'D','B','N', version (v2 metadata layout, which v3 shares; v1 below where it differs)
            writer.Write((byte)'D');
            writer.Write((byte)'B');
            writer.Write((byte)'N');
            writer.Write(version);

            // metadata_length (u32 LE) — must match the body we write next (120 bytes)
            const uint metadataLength = 120;
            writer.Write(metadataLength);

            // ---- metadata body (120 bytes) ----

            // dataset: char[16]
            WriteFixedString(writer, "XNAS.ITCH", 16);

            // schema: u16
            writer.Write(schema);

            // start: u64 ns (2022-05-16 13:30:00 UTC)
            writer.Write(DateTimeOffsetToNs(new DateTimeOffset(2022, 5, 16, 13, 30, 0, TimeSpan.Zero)));

            // end: u64 ns (same day + 1h); 0 means null but non-zero is fine
            writer.Write(DateTimeOffsetToNs(new DateTimeOffset(2022, 5, 16, 14, 30, 0, TimeSpan.Zero)));

            // limit: u64 (0 = none)
            writer.Write(0UL);

            // record_count: u64 (v1 only; u64::MAX = unknown, as the live API sends it)
            if(version == 1)
            {
                writer.Write(ulong.MaxValue);
            }

            // stype_in: u8
            writer.Write((byte)0x00);

            // stype_out: u8
            writer.Write((byte)0x01);

            // ts_out: u8
            writer.Write((byte)0x00);

            if(version == 1)
            {
                // reserved: 47 bytes (v1, whose symbols are always 22 bytes wide)
                writer.Write(new byte[47]);
            }
            else
            {
                // symbol_cstr_len: u16 (v2 field)
                writer.Write((ushort)22);

                // reserved: 53 bytes (v2)
                writer.Write(new byte[53]);
            }

            // schema_definition_length: u32 = 0
            writer.Write(0u);

            // symbols_length: u32 = 0
            writer.Write(0u);

            // partial_length: u32 = 0
            writer.Write(0u);

            // not_found_length: u32 = 0
            writer.Write(0u);

            // mappings_length: u32 = 0
            writer.Write(0u);

            // Verify the metadata body is exactly 120 bytes.
            // 16+2+8+8+8+1+1+1+2+53+4+4+4+4+4 = 120 ✓
        }

        // =====================================================================================
        // Individual record writers
        // =====================================================================================

        private static void WriteCbboRecord(BinaryWriter writer, CbboSeed seed)
        {
            writer.Write((byte)(CbboRecordBytes / 4)); // length_byte = 20
            writer.Write((byte)0xC0);                  // rtype = Cbbo1S
            writer.Write(seed.PublisherId);
            writer.Write(seed.InstrumentId);
            writer.Write(DateTimeOffsetToNs(seed.TsEvent));

            // Body (64 bytes)
            writer.Write(PriceToNano(seed.Price));
            writer.Write(seed.Size);
            writer.Write((byte)0x00);                    // skip
            writer.Write((byte)'N');                     // side = None
            writer.Write((byte)0x00);                    // flags
            writer.Write((byte)0x00);                    // skip
            writer.Write(DateTimeOffsetToNs(seed.TsReceived));
            writer.Write(0UL);                           // reserved
            writer.Write(PriceToNano(seed.BidPrice));
            writer.Write(PriceToNano(seed.AskPrice));
            writer.Write(seed.BidSize);
            writer.Write(seed.AskSize);
            writer.Write(seed.BidPublisherId);
            writer.Write((ushort)0);                     // reserved
            writer.Write(seed.AskPublisherId);
            writer.Write((ushort)0);                     // reserved
        }

        private static void WriteTradesRecord(BinaryWriter writer, TradesSeed seed)
        {
            writer.Write((byte)(TradesRecordBytes / 4)); // length_byte = 12
            writer.Write((byte)0x00);                    // rtype = Mbp0 (Trades)
            writer.Write(seed.PublisherId);
            writer.Write(seed.InstrumentId);
            writer.Write(DateTimeOffsetToNs(seed.TsEvent));

            // Body (32 bytes)
            writer.Write(PriceToNano(seed.Price));
            writer.Write(seed.Size);
            writer.Write((byte)0x54);                    // action = 'T' (Trade)
            writer.Write((byte)'B');                     // side = Buyer
            writer.Write((byte)0x00);                    // flags
            writer.Write((byte)0x00);                    // depth
            writer.Write(DateTimeOffsetToNs(seed.TsReceived));
            writer.Write(seed.TsInDelta);
            writer.Write(seed.Sequence);
        }

        private static void WriteMbp1Record(BinaryWriter writer, Mbp1Seed seed)
        {
            writer.Write((byte)(Mbp1RecordBytes / 4));   // length_byte = 20
            writer.Write((byte)0x01);                    // rtype = Mbp1
            writer.Write(seed.PublisherId);
            writer.Write(seed.InstrumentId);
            writer.Write(DateTimeOffsetToNs(seed.TsEvent));

            // Body (64 bytes)
            writer.Write(PriceToNano(seed.Price));
            writer.Write(seed.Size);
            writer.Write((byte)0x54);                    // action
            writer.Write((byte)'N');                     // side = None
            writer.Write((byte)0x00);                    // flags
            writer.Write((byte)0x00);                    // depth
            writer.Write(DateTimeOffsetToNs(seed.TsReceived));
            writer.Write(seed.TsInDelta);
            writer.Write(seed.Sequence);
            writer.Write(PriceToNano(seed.BidPrice));
            writer.Write(PriceToNano(seed.AskPrice));
            writer.Write(seed.BidSize);
            writer.Write(seed.AskSize);
            writer.Write(seed.BidCount);
            writer.Write(seed.AskCount);
        }

        private static void WriteMboRecord(BinaryWriter writer, MboSeed seed)
        {
            writer.Write((byte)(MboRecordBytes / 4));    // length_byte = 14
            writer.Write((byte)0xA0);                    // rtype = Mbo
            writer.Write(seed.PublisherId);
            writer.Write(seed.InstrumentId);
            writer.Write(DateTimeOffsetToNs(seed.TsEvent));

            // Body (40 bytes):
            // order_id(8)+price(8)+size(4)+flags(1)+channel_id(1)+action(1)+side(1)+ts_recv(8)+ts_in_delta(4)+sequence(4)
            writer.Write(seed.OrderId);
            writer.Write(PriceToNano(seed.Price));
            writer.Write(seed.Size);
            writer.Write((byte)seed.Flags);
            writer.Write((byte)seed.ChannelId);
            writer.Write((byte)seed.Action);
            writer.Write((byte)'B');                     // side = Buyer
            writer.Write(DateTimeOffsetToNs(seed.TsReceived));
            writer.Write(seed.TsInDelta);
            writer.Write(seed.Sequence);
        }

        private static void WriteMbp10Record(BinaryWriter writer, Mbp10Seed seed)
        {
            writer.Write((byte)(Mbp10RecordBytes / 4));  // length_byte = 92
            writer.Write((byte)0x0A);                    // rtype = Mbp10
            writer.Write(seed.PublisherId);
            writer.Write(seed.InstrumentId);
            writer.Write(DateTimeOffsetToNs(seed.TsEvent));

            // Event section (32 bytes)
            writer.Write(PriceToNano(seed.Price));
            writer.Write(seed.Size);
            writer.Write((byte)0x54);                    // action = Trade
            writer.Write((byte)'B');                     // side = Buyer
            writer.Write((byte)0x00);                    // flags
            writer.Write((byte)0x00);                    // depth
            writer.Write(DateTimeOffsetToNs(seed.TsReceived));
            writer.Write(seed.TsInDelta);
            writer.Write(seed.Sequence);

            // 10 price levels (32 bytes each)
            for(int i = 0; i < 10; ++i)
            {
                LevelSeed level = (seed.Levels != null && i < seed.Levels.Length) ? seed.Levels[i] : new LevelSeed();
                writer.Write(PriceToNano(level.BidPrice));
                writer.Write(PriceToNano(level.AskPrice));
                writer.Write(level.BidSize);
                writer.Write(level.AskSize);
                writer.Write(level.BidCount);
                writer.Write(level.AskCount);
            }
        }

        private static void WriteBboRecord(BinaryWriter writer, byte rtype, BboSeed seed)
        {
            writer.Write((byte)(BboRecordBytes / 4));    // length_byte = 20
            writer.Write(rtype);                         // 0xC3=Bbo1S or 0xC4=Bbo1M
            writer.Write(seed.PublisherId);
            writer.Write(seed.InstrumentId);
            writer.Write(DateTimeOffsetToNs(seed.TsEvent));

            // Body (64 bytes): same layout as MBP-1 but action/depth are reserved
            writer.Write(PriceToNano(seed.Price));
            writer.Write(seed.Size);
            writer.Write((byte)0x00);                    // _reserved (action slot)
            writer.Write((byte)'N');                     // side
            writer.Write((byte)0x00);                    // flags
            writer.Write((byte)0x00);                    // _reserved (depth slot)
            writer.Write(DateTimeOffsetToNs(seed.TsReceived));
            writer.Write(seed.TsInDelta);
            writer.Write(seed.Sequence);
            writer.Write(PriceToNano(seed.BidPrice));
            writer.Write(PriceToNano(seed.AskPrice));
            writer.Write(seed.BidSize);
            writer.Write(seed.AskSize);
            writer.Write(seed.BidCount);
            writer.Write(seed.AskCount);
        }

        private static void WriteTbboRecord(BinaryWriter writer, TbboSeed seed)
        {
            writer.Write((byte)(TbboRecordBytes / 4));   // length_byte = 20
            writer.Write((byte)0x01);                    // rtype = Mbp1 (TBBO schema sends Mbp1 rtype)
            writer.Write(seed.PublisherId);
            writer.Write(seed.InstrumentId);
            writer.Write(DateTimeOffsetToNs(seed.TsEvent));

            // Body (64 bytes): identical layout to MBP-1
            writer.Write(PriceToNano(seed.Price));
            writer.Write(seed.Size);
            writer.Write((byte)0x54);                    // action = Trade
            writer.Write((byte)'B');                     // side = Buyer
            writer.Write((byte)0x00);                    // flags
            writer.Write((byte)0x00);                    // depth
            writer.Write(DateTimeOffsetToNs(seed.TsReceived));
            writer.Write(seed.TsInDelta);
            writer.Write(seed.Sequence);
            writer.Write(PriceToNano(seed.BidPrice));
            writer.Write(PriceToNano(seed.AskPrice));
            writer.Write(seed.BidSize);
            writer.Write(seed.AskSize);
            writer.Write(seed.BidCount);
            writer.Write(seed.AskCount);
        }

        private static void WriteTcbboRecord(BinaryWriter writer, byte rtype, TcbboSeed seed)
        {
            writer.Write((byte)(TcbboRecordBytes / 4)); // length_byte = 20
            writer.Write(rtype);                         // 0xC2=Tcbbo or 0xB1=Cmbp1
            writer.Write(seed.PublisherId);
            writer.Write(seed.InstrumentId);
            writer.Write(DateTimeOffsetToNs(seed.TsEvent));

            // Event section (32 bytes)
            writer.Write(PriceToNano(seed.Price));
            writer.Write(seed.Size);
            writer.Write((byte)0x54);                    // action = Trade
            writer.Write((byte)'B');                     // side = Buyer
            writer.Write((byte)0x00);                    // flags
            writer.Write((byte)0x00);                    // depth
            writer.Write(DateTimeOffsetToNs(seed.TsReceived));
            writer.Write(seed.TsInDelta);
            writer.Write(seed.Sequence);

            // CbboLevel (32 bytes): bid_pb and ask_pb are each followed by 2 reserved bytes
            writer.Write(PriceToNano(seed.BidPrice));
            writer.Write(PriceToNano(seed.AskPrice));
            writer.Write(seed.BidSize);
            writer.Write(seed.AskSize);
            writer.Write(seed.BidPublisherId);
            writer.Write((ushort)0);                     // reserved
            writer.Write(seed.AskPublisherId);
            writer.Write((ushort)0);                     // reserved
        }

        private static void WriteOhlcvRecord(BinaryWriter writer, byte rtype, OhlcvSeed seed)
        {
            writer.Write((byte)(OhlcvRecordBytes / 4));  // length_byte = 14
            writer.Write(rtype);                         // 0x20=Ohlcv1S, 0x21=1M, 0x22=1H, 0x23=1D, 0x24=Eod
            writer.Write(seed.PublisherId);
            writer.Write(seed.InstrumentId);
            writer.Write(DateTimeOffsetToNs(seed.TsEvent));

            // Body (40 bytes): open(8)+high(8)+low(8)+close(8)+volume(8)
            writer.Write(PriceToNano(seed.Open));
            writer.Write(PriceToNano(seed.High));
            writer.Write(PriceToNano(seed.Low));
            writer.Write(PriceToNano(seed.Close));
            writer.Write(seed.Volume);
        }

        private static void WriteStatisticsRecord(BinaryWriter writer, StatisticsSeed seed)
        {
            writer.Write((byte)(StatisticsRecordBytes / 4)); // length_byte = 15
            writer.Write((byte)0x18);                         // rtype = Statistics
            writer.Write(seed.PublisherId);
            writer.Write(seed.InstrumentId);
            writer.Write(DateTimeOffsetToNs(seed.TsEvent));

            // Body (44 bytes):
            // ts_recv(8)+ts_ref(8)+price(8)+quantity(4)+sequence(4)+ts_in_delta(4)+stat_type(2)+channel_id(2)+update_action(1)+stat_flags(1)+_reserved(2)
            writer.Write(DateTimeOffsetToNs(seed.TsReceived));
            writer.Write(DateTimeOffsetToNs(seed.TsRef));
            writer.Write(PriceToNano(seed.Price));
            writer.Write((int)seed.Quantity);
            writer.Write(seed.Sequence);
            writer.Write(seed.TsInDelta);
            writer.Write(seed.StatType);
            writer.Write(seed.ChannelId);
            writer.Write(seed.UpdateAction);
            writer.Write((byte)0x00); // stat_flags
            writer.Write((ushort)0);  // _reserved (2 bytes)
        }

        private static void WriteStatisticsRecordV3(BinaryWriter writer, StatisticsSeed seed)
        {
            writer.Write((byte)(StatisticsRecordBytesV3 / 4)); // length_byte = 20
            writer.Write((byte)0x18);                           // rtype = Statistics
            writer.Write(seed.PublisherId);
            writer.Write(seed.InstrumentId);
            writer.Write(DateTimeOffsetToNs(seed.TsEvent));

            // Body (64 bytes):
            // ts_recv(8)+ts_ref(8)+price(8)+quantity(8)+sequence(4)+ts_in_delta(4)+stat_type(2)+channel_id(2)+update_action(1)+stat_flags(1)+_reserved(18)
            writer.Write(DateTimeOffsetToNs(seed.TsReceived));
            writer.Write(seed.TsRefUndefined ? ulong.MaxValue : DateTimeOffsetToNs(seed.TsRef));
            writer.Write(PriceToNano(seed.Price));
            writer.Write(seed.Quantity);
            writer.Write(seed.Sequence);
            writer.Write(seed.TsInDelta);
            writer.Write(seed.StatType);
            writer.Write(seed.ChannelId);
            writer.Write(seed.UpdateAction);
            writer.Write(seed.StatFlags);
            writer.Write(new byte[18]); // _reserved
        }

        private static void WriteStatusRecord(BinaryWriter writer, StatusSeed seed)
        {
            writer.Write((byte)(StatusRecordBytes / 4)); // length_byte = 10
            writer.Write((byte)0x12);                    // rtype = Status
            writer.Write(seed.PublisherId);
            writer.Write(seed.InstrumentId);
            writer.Write(DateTimeOffsetToNs(seed.TsEvent));

            // Body (24 bytes):
            // ts_recv(8)+action(2)+reason(2)+trading_event(2)+is_trading(1)+is_quoting(1)+is_short_sell_restricted(1)+_reserved(7)
            writer.Write(DateTimeOffsetToNs(seed.TsReceived));
            writer.Write(seed.Action);
            writer.Write(seed.Reason);
            writer.Write(seed.TradingEvent);
            writer.Write(StatusFlag(seed.IsTrading));
            writer.Write(StatusFlag(seed.IsQuoting));
            writer.Write(StatusFlag(seed.IsShortSellRestricted));
            writer.Write(new byte[7]); // _reserved
        }

        private static byte StatusFlag(bool? flag)
        {
            return flag == null ? (byte)'~' : flag.Value ? (byte)'Y' : (byte)'N';
        }

        private static void WriteImbalanceRecord(BinaryWriter writer, ImbalanceSeed seed)
        {
            writer.Write((byte)(ImbalanceRecordBytes / 4)); // length_byte = 28
            writer.Write((byte)0x14);                        // rtype = Imbalance
            writer.Write(seed.PublisherId);
            writer.Write(seed.InstrumentId);
            writer.Write(DateTimeOffsetToNs(seed.TsEvent));

            // i64/u64 block (9 × 8 = 72 bytes)
            writer.Write(DateTimeOffsetToNs(seed.TsReceived));
            writer.Write(PriceToNano(seed.RefPrice));
            writer.Write(DateTimeOffsetToNs(seed.AuctionTime));
            writer.Write(PriceToNano(seed.ContinuousBookClearingPrice));
            writer.Write(PriceToNano(seed.AuctionInterestClearingPrice));
            writer.Write(PriceToNano(seed.SsrFillingPrice));
            writer.Write(PriceToNano(seed.IndicativeMatchPrice));
            writer.Write(PriceToNano(seed.UpperCollar));
            writer.Write(PriceToNano(seed.LowerCollar));

            // u32 block (4 × 4 = 16 bytes)
            writer.Write(seed.PairedQty);
            writer.Write(seed.TotalImbalanceQty);
            writer.Write(seed.MarketImbalanceQty);
            writer.Write(seed.UnpairedQty);

            // char/u8 block (8 bytes)
            writer.Write((byte)(seed.AuctionType == 0 ? 'O' : seed.AuctionType));
            writer.Write((byte)(seed.Side == 0 ? 'N' : seed.Side));
            writer.Write(seed.AuctionStatus);
            writer.Write(seed.FreezeStatus);
            writer.Write(seed.NumExtensions);
            writer.Write((byte)'N'); // unpaired_side
            writer.Write((byte)'N'); // significant_imbalance
            writer.Write((byte)0x00); // _reserved
        }

        // =====================================================================================
        // Helpers
        // =====================================================================================

        private static long PriceToNano(double price) => (long)Math.Round(price * 1e9, MidpointRounding.AwayFromZero);

        private static ulong DateTimeOffsetToNs(DateTimeOffset timestamp)
        {
            if(timestamp == DateTimeOffset.MinValue)
                return 0UL;
            long ticks = (timestamp - DateTimeOffset.UnixEpoch).Ticks;
            return (ulong)(ticks * 100L); // 1 tick = 100 ns
        }

        private static void WriteFixedString(BinaryWriter writer, string value, int width)
        {
            byte[] fieldBytes = new byte[width];
            if(!string.IsNullOrEmpty(value))
            {
                byte[] encodedBytes = Encoding.ASCII.GetBytes(value);
                int copy = Math.Min(encodedBytes.Length, width - 1); // leave room for NUL terminator
                Array.Copy(encodedBytes, fieldBytes, copy);
            }

            writer.Write(fieldBytes);
        }
    }

    // =====================================================================================
    // Seed data types — plain classes used as test inputs
    // =====================================================================================

    internal sealed class CbboSeed
    {
        public ushort PublisherId { get; set; }
        public uint InstrumentId { get; set; }
        public DateTimeOffset TsEvent { get; set; }
        public DateTimeOffset TsReceived { get; set; }
        public double Price { get; set; }
        public uint Size { get; set; }
        public double BidPrice { get; set; }
        public double AskPrice { get; set; }
        public uint BidSize { get; set; }
        public uint AskSize { get; set; }
        public ushort BidPublisherId { get; set; }
        public ushort AskPublisherId { get; set; }
    }

    internal sealed class TradesSeed
    {
        public ushort PublisherId { get; set; }
        public uint InstrumentId { get; set; }
        public DateTimeOffset TsEvent { get; set; }
        public DateTimeOffset TsReceived { get; set; }
        public double Price { get; set; }
        public uint Size { get; set; }
        public int TsInDelta { get; set; }
        public uint Sequence { get; set; }
    }

    internal sealed class Mbp1Seed
    {
        public ushort PublisherId { get; set; }
        public uint InstrumentId { get; set; }
        public DateTimeOffset TsEvent { get; set; }
        public DateTimeOffset TsReceived { get; set; }
        public double Price { get; set; }
        public uint Size { get; set; }
        public int TsInDelta { get; set; }
        public uint Sequence { get; set; }
        public double BidPrice { get; set; }
        public double AskPrice { get; set; }
        public uint BidSize { get; set; }
        public uint AskSize { get; set; }
        public uint BidCount { get; set; }
        public uint AskCount { get; set; }
    }

    internal sealed class MboSeed
    {
        public ushort PublisherId { get; set; }
        public uint InstrumentId { get; set; }
        public DateTimeOffset TsEvent { get; set; }
        public DateTimeOffset TsReceived { get; set; }
        public ulong OrderId { get; set; }
        public double Price { get; set; }
        public uint Size { get; set; }
        public byte Flags { get; set; }
        public ushort ChannelId { get; set; }
        public byte Action { get; set; }
        public int TsInDelta { get; set; }
        public uint Sequence { get; set; }
    }

    /// <summary>
    /// A single bid/ask level for MBP-10 test seeds.
    /// </summary>
    internal sealed class LevelSeed
    {
        public double BidPrice { get; set; }
        public double AskPrice { get; set; }
        public uint BidSize { get; set; }
        public uint AskSize { get; set; }
        public uint BidCount { get; set; }
        public uint AskCount { get; set; }
    }

    internal sealed class Mbp10Seed
    {
        public ushort PublisherId { get; set; }
        public uint InstrumentId { get; set; }
        public DateTimeOffset TsEvent { get; set; }
        public DateTimeOffset TsReceived { get; set; }
        public double Price { get; set; }
        public uint Size { get; set; }
        public int TsInDelta { get; set; }
        public uint Sequence { get; set; }
        public LevelSeed[] Levels { get; set; }
    }

    internal sealed class BboSeed
    {
        public ushort PublisherId { get; set; }
        public uint InstrumentId { get; set; }
        public DateTimeOffset TsEvent { get; set; }
        public DateTimeOffset TsReceived { get; set; }
        public double Price { get; set; }
        public uint Size { get; set; }
        public int TsInDelta { get; set; }
        public uint Sequence { get; set; }
        public double BidPrice { get; set; }
        public double AskPrice { get; set; }
        public uint BidSize { get; set; }
        public uint AskSize { get; set; }
        public uint BidCount { get; set; }
        public uint AskCount { get; set; }
    }

    internal sealed class TbboSeed
    {
        public ushort PublisherId { get; set; }
        public uint InstrumentId { get; set; }
        public DateTimeOffset TsEvent { get; set; }
        public DateTimeOffset TsReceived { get; set; }
        public double Price { get; set; }
        public uint Size { get; set; }
        public int TsInDelta { get; set; }
        public uint Sequence { get; set; }
        public double BidPrice { get; set; }
        public double AskPrice { get; set; }
        public uint BidSize { get; set; }
        public uint AskSize { get; set; }
        public uint BidCount { get; set; }
        public uint AskCount { get; set; }
    }

    internal sealed class TcbboSeed
    {
        public ushort PublisherId { get; set; }
        public uint InstrumentId { get; set; }
        public DateTimeOffset TsEvent { get; set; }
        public DateTimeOffset TsReceived { get; set; }
        public double Price { get; set; }
        public uint Size { get; set; }
        public int TsInDelta { get; set; }
        public uint Sequence { get; set; }
        public double BidPrice { get; set; }
        public double AskPrice { get; set; }
        public uint BidSize { get; set; }
        public uint AskSize { get; set; }
        public ushort BidPublisherId { get; set; }
        public ushort AskPublisherId { get; set; }
    }

    internal sealed class SymbolMappingSeed
    {
        public string RawSymbol { get; set; }
        public SymbolMappingIntervalSeed[] Intervals { get; set; }
    }

    internal sealed class SymbolMappingIntervalSeed
    {
        public DateOnly StartDate { get; set; }
        public DateOnly EndDate { get; set; }
        public string Symbol { get; set; }
    }

    internal sealed class OhlcvSeed
    {
        public ushort PublisherId { get; set; }
        public uint InstrumentId { get; set; }
        public DateTimeOffset TsEvent { get; set; }
        public double Open { get; set; }
        public double High { get; set; }
        public double Low { get; set; }
        public double Close { get; set; }
        public ulong Volume { get; set; }
    }

    internal sealed class StatisticsSeed
    {
        public ushort PublisherId { get; set; }
        public uint InstrumentId { get; set; }
        public DateTimeOffset TsEvent { get; set; }
        public DateTimeOffset TsReceived { get; set; }
        public DateTimeOffset TsRef { get; set; }
        public double Price { get; set; }
        public long Quantity { get; set; }
        public uint Sequence { get; set; }
        public int TsInDelta { get; set; }
        public ushort StatType { get; set; }
        public ushort ChannelId { get; set; }
        public byte UpdateAction { get; set; }
        public byte StatFlags { get; set; }
        public bool TsRefUndefined { get; set; }
    }

    internal sealed class StatusSeed
    {
        public ushort PublisherId { get; set; }
        public uint InstrumentId { get; set; }
        public DateTimeOffset TsEvent { get; set; }
        public DateTimeOffset TsReceived { get; set; }
        public ushort Action { get; set; }
        public ushort Reason { get; set; }
        public ushort TradingEvent { get; set; }
        public bool? IsTrading { get; set; }
        public bool? IsQuoting { get; set; }
        public bool? IsShortSellRestricted { get; set; }
    }

    internal sealed class ImbalanceSeed
    {
        public ushort PublisherId { get; set; }
        public uint InstrumentId { get; set; }
        public DateTimeOffset TsEvent { get; set; }
        public DateTimeOffset TsReceived { get; set; }
        public double RefPrice { get; set; }
        public DateTimeOffset AuctionTime { get; set; }
        public double ContinuousBookClearingPrice { get; set; }
        public double AuctionInterestClearingPrice { get; set; }
        public double SsrFillingPrice { get; set; }
        public double IndicativeMatchPrice { get; set; }
        public double UpperCollar { get; set; }
        public double LowerCollar { get; set; }
        public uint PairedQty { get; set; }
        public uint TotalImbalanceQty { get; set; }
        public uint MarketImbalanceQty { get; set; }
        public uint UnpairedQty { get; set; }
        public char AuctionType { get; set; }
        public char Side { get; set; }
        public byte AuctionStatus { get; set; }
        public byte FreezeStatus { get; set; }
        public byte NumExtensions { get; set; }
    }
}
