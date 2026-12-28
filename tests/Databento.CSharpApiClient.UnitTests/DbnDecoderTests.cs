using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using Databento.CSharpApiClient.DataModel;
using Databento.CSharpApiClient.DataModel.Dbn;

namespace Databento.CSharpApiClient.UnitTests
{
    /// <summary>
    /// How the decoder reads each record type from the stream: undefined values, records cut by the end of a read or of the decoder's buffer, a stream cut short and a record of another type.
    /// Records are written by <see cref="DbnWriter"/>, read back by <see cref="DbnReader"/> and compared property by property.
    /// </summary>
    [TestClass]
    public class DbnDecoderTests
    {
        [DataTestMethod]
        [DynamicData(nameof(CaseNames), DynamicDataSourceType.Method)]
        public async Task UndefinedTimestampsAndPrices_RoundTrip_ReadAsUndefined(string name)
        {
            ICase decoderCase = CaseOf(name);
            object record = decoderCase.Sample();
            Undefine(record);
            byte[] dbnBytes = decoderCase.Write(new[] { record, record });

            List<object> decodedRecords = new List<object>();
            await decoderCase.ReadAsync(new MemoryStream(dbnBytes), decodedRecords);

            // with ts_recv and ts_event undefined, the record has no date to look its symbol up on
            SetSymbol(record, null);
            Assert.AreEqual(2, decodedRecords.Count);
            RecordAssert.AllPropertiesEqual(record, decodedRecords[0]);
            RecordAssert.AllPropertiesEqual(record, decodedRecords[1]);
        }

        [DataTestMethod]
        [DynamicData(nameof(CaseNames), DynamicDataSourceType.Method)]
        public async Task ManyRecords_SpanSeveralBuffers_EveryRecordEqual(string name)
        {
            ICase decoderCase = CaseOf(name);
            byte[] oneRecordBytes = decoderCase.Write(Records(decoderCase, 1));
            int recordLength = oneRecordBytes.Length - RecordsStart(oneRecordBytes);
            List<object> records = Records(decoderCase, (3 * DbnDecoder.BufferBytes / recordLength) + 10);
            byte[] dbnBytes = decoderCase.Write(records);
            Assert.IsTrue(dbnBytes.Length - RecordsStart(dbnBytes) > 3 * DbnDecoder.BufferBytes, "the records fill several of the decoder's buffers");

            List<object> decodedRecords = new List<object>();
            await decoderCase.ReadAsync(new MemoryStream(dbnBytes), decodedRecords);

            AssertEqual(records, decodedRecords);
        }

        [DataTestMethod]
        [DynamicData(nameof(CaseNames), DynamicDataSourceType.Method)]
        public async Task FewBytesPerRead_RecordsSplitAcrossReads_EveryRecordEqual(string name)
        {
            ICase decoderCase = CaseOf(name);
            List<object> records = Records(decoderCase, 20);
            byte[] dbnBytes = decoderCase.Write(records);

            List<object> decodedRecords = new List<object>();
            await decoderCase.ReadAsync(new TrickleStream(dbnBytes), decodedRecords);

            AssertEqual(records, decodedRecords);
        }

        [DataTestMethod]
        [DynamicData(nameof(CaseNames), DynamicDataSourceType.Method)]
        public async Task TruncatedStream_YieldsTheWholeRecordsThenThrows(string name)
        {
            ICase decoderCase = CaseOf(name);
            List<object> records = Records(decoderCase, 3);
            byte[] dbnBytes = decoderCase.Write(records);

            List<object> decodedRecords = new List<object>();
            InvalidDataException exception = await Assert.ThrowsExceptionAsync<InvalidDataException>(
                () => decoderCase.ReadAsync(new TrickleStream(dbnBytes.AsSpan(0, dbnBytes.Length - 1).ToArray()), decodedRecords));

            Assert.AreEqual("Truncated DBN record.", exception.Message);
            AssertEqual(records.Take(2).ToList(), decodedRecords);
        }

        [DataTestMethod]
        [DynamicData(nameof(CaseNames), DynamicDataSourceType.Method)]
        public async Task StreamCutInsideAHeader_Throws(string name)
        {
            ICase decoderCase = CaseOf(name);
            byte[] dbnBytes = decoderCase.Write(Records(decoderCase, 2));
            int firstRecordOffset = RecordsStart(dbnBytes);

            List<object> decodedRecords = new List<object>();
            InvalidDataException exception = await Assert.ThrowsExceptionAsync<InvalidDataException>(
                () => decoderCase.ReadAsync(new MemoryStream(dbnBytes, 0, firstRecordOffset + 5), decodedRecords));

            Assert.AreEqual("Truncated DBN record.", exception.Message);

            Assert.AreEqual(0, decodedRecords.Count);
        }

        [DataTestMethod]
        [DataRow((byte)0)]
        [DataRow((byte)3)]
        public async Task LengthShorterThanAHeader_YieldsTheRecordsBeforeItThenThrows(byte lengthWords)
        {
            ICase decoderCase = CaseOf("Trades");
            List<object> records = Records(decoderCase, 2);
            byte[] dbnBytes = decoderCase.Write(records);
            int secondRecordOffset = RecordsStart(dbnBytes) + (dbnBytes[RecordsStart(dbnBytes)] * 4);
            dbnBytes[secondRecordOffset] = lengthWords;

            List<object> decodedRecords = new List<object>();
            InvalidDataException exception = await Assert.ThrowsExceptionAsync<InvalidDataException>(
                () => decoderCase.ReadAsync(new MemoryStream(dbnBytes), decodedRecords));

            Assert.AreEqual("Invalid DBN record length " + (lengthWords * 4) + ".", exception.Message);
            AssertEqual(records.Take(1).ToList(), decodedRecords);
        }

        [DataTestMethod]
        [DynamicData(nameof(CaseNames), DynamicDataSourceType.Method)]
        public async Task WrongRecordType_YieldsTheRecordsBeforeItThenThrows(string name)
        {
            ICase decoderCase = CaseOf(name);
            List<object> records = Records(decoderCase, 2);
            byte[] dbnBytes = decoderCase.Write(records);
            int secondRecordOffset = RecordsStart(dbnBytes) + (dbnBytes[RecordsStart(dbnBytes)] * 4);
            dbnBytes[secondRecordOffset + 1] = 0xEE; // a record type no schema has

            List<object> decodedRecords = new List<object>();
            InvalidDataException exception = await Assert.ThrowsExceptionAsync<InvalidDataException>(
                () => decoderCase.ReadAsync(new MemoryStream(dbnBytes), decodedRecords));

            StringAssert.StartsWith(exception.Message, "Unexpected rtype 0xEE in ");
            AssertEqual(records.Take(1).ToList(), decodedRecords);
        }

        [DataTestMethod]
        [DynamicData(nameof(CaseNames), DynamicDataSourceType.Method)]
        public void ReadFromBytes_AfterTheHeader_ReadsTheRecordWithoutItsSymbol(string name)
        {
            ICase decoderCase = CaseOf(name);
            object record = decoderCase.Sample();
            byte[] dbnBytes = decoderCase.Write(new[] { record, record });

            using MemoryStream dbnStream = new MemoryStream(dbnBytes);
            dbnStream.Position = RecordsStart(dbnBytes);
            using BinaryReader reader = new BinaryReader(dbnStream);
            object first = decoderCase.ReadFromBytes(DbnRecordHeader.ReadFromBytes(reader), reader);
            object second = decoderCase.ReadFromBytes(DbnRecordHeader.ReadFromBytes(reader), reader);

            SetSymbol(record, null);
            RecordAssert.AllPropertiesEqual(record, first);
            RecordAssert.AllPropertiesEqual(record, second);
            Assert.AreEqual(dbnStream.Length, dbnStream.Position, "each read consumes its whole record");
        }

        [TestMethod]
        public void ReadFromBytes_RecordShorterThanItsLayout_ThrowsWithTheRecordsMessage()
        {
            byte[] dbnBytes = CaseOf("Trades").Write(new object[] { DbnWriterRoundTripTests.Trade() });
            byte[] truncatedBytes = dbnBytes.AsSpan(RecordsStart(dbnBytes), 40).ToArray();

            using BinaryReader reader = new BinaryReader(new MemoryStream(truncatedBytes));
            DbnRecordHeader header = DbnRecordHeader.ReadFromBytes(reader);
            InvalidDataException exception = Assert.ThrowsException<InvalidDataException>(() => TradeRecordDbn.ReadFromBytes(header, reader));

            Assert.AreEqual("Truncated DBN trade record.", exception.Message);
        }

        [TestMethod]
        public void HeaderReadFromBytes_AtTheEndOfTheStream_ReturnsNull()
        {
            using BinaryReader reader = new BinaryReader(new MemoryStream(Array.Empty<byte>()));

            Assert.IsNull(DbnRecordHeader.ReadFromBytes(reader));
        }

        [DataTestMethod]
        [DataRow(1)]
        [DataRow(8)]
        [DataRow(15)]
        public void HeaderReadFromBytes_HeaderCutShort_Throws(int headerLength)
        {
            byte[] dbnBytes = CaseOf("Trades").Write(new object[] { DbnWriterRoundTripTests.Trade() });
            byte[] truncatedBytes = dbnBytes.AsSpan(RecordsStart(dbnBytes), headerLength).ToArray();

            using BinaryReader reader = new BinaryReader(new MemoryStream(truncatedBytes));
            InvalidDataException exception = Assert.ThrowsException<InvalidDataException>(() => DbnRecordHeader.ReadFromBytes(reader));

            Assert.AreEqual("Truncated DBN record header.", exception.Message);
        }

        [TestMethod]
        public void HeaderReadFromBytes_WholeHeaderWithoutItsBody_ReadsTheHeader()
        {
            byte[] dbnBytes = CaseOf("Trades").Write(new object[] { DbnWriterRoundTripTests.Trade() });
            byte[] headerBytes = dbnBytes.AsSpan(RecordsStart(dbnBytes), DbnRecordHeader.SizeBytes).ToArray();

            using BinaryReader reader = new BinaryReader(new MemoryStream(headerBytes));
            DbnRecordHeader readHeader = DbnRecordHeader.ReadFromBytes(reader);

            Assert.AreEqual(48, readHeader.RecordLength);
            Assert.AreEqual(RType.Mbp0, readHeader.RecordType);
            Assert.AreEqual((ushort)2, readHeader.PublisherId);
            Assert.AreEqual(15144u, readHeader.InstrumentId);
            Assert.AreEqual(new DateTime(2024, 1, 2, 14, 30, 0, 123, DateTimeKind.Utc).AddTicks(4567), readHeader.TsEventUtc);
        }

        [TestMethod]
        public void LevelReadFromBytes_ShortLevel_ThrowsWithTheLevelsMessage()
        {
            using BinaryReader mbpReader = new BinaryReader(new MemoryStream(new byte[31]));
            using BinaryReader cbboReader = new BinaryReader(new MemoryStream(new byte[31]));

            Assert.AreEqual("Truncated DBN BBO level.", Assert.ThrowsException<InvalidDataException>(() => Mbp1LevelDbn.ReadFromBytes(mbpReader)).Message);
            Assert.AreEqual("Truncated DBN consolidated BBO level.", Assert.ThrowsException<InvalidDataException>(() => CbboLevelDbn.ReadFromBytes(cbboReader)).Message);
        }

        public static IEnumerable<object[]> CaseNames()
        {
            return new[]
            {
                "Trades", "Mbp1", "Tbbo", "Bbo", "Cbbo", "Tcbbo", "Cmbp1", "Mbo", "Mbp10", "Ohlcv", "Status", "Imbalance",
                "StatisticsV1", "StatisticsV3", "DefinitionsV1", "DefinitionsV3",
            }.Select(name => new object[] { name });
        }

        private static ICase CaseOf(string name)
        {
            switch(name)
            {
                case "Trades": return new Case<TradeRecordDbn>(3, DbnSchema.Trades, DbnWriterRoundTripTests.Trade, DbnWriter.WriteTrades, DbnReader.ReadTradesAsync, TradeRecordDbn.ReadFromBytes);
                case "Mbp1": return new Case<Mbp1RecordDbn>(3, DbnSchema.Mbp1, DbnWriterRoundTripTests.Mbp1, DbnWriter.WriteMbp1, DbnReader.ReadMbp1Async, Mbp1RecordDbn.ReadFromBytes);
                case "Tbbo": return new Case<TbboRecordDbn>(3, DbnSchema.Tbbo, DbnWriterRoundTripTests.Tbbo, DbnWriter.WriteTbbo, DbnReader.ReadTbboAsync, TbboRecordDbn.ReadFromBytes);
                case "Bbo": return new Case<BboRecordDbn>(3, DbnSchema.Bbo1S, DbnWriterRoundTripTests.Bbo, DbnWriter.WriteBbo, DbnReader.ReadBboAsync, BboRecordDbn.ReadFromBytes);
                case "Cbbo": return new Case<CbboRecordDbn>(3, DbnSchema.Cbbo1M, DbnWriterRoundTripTests.Cbbo, DbnWriter.WriteCbbo, DbnReader.ReadCbboAsync, CbboRecordDbn.ReadFromBytes);
                case "Tcbbo": return new Case<TcbboRecordDbn>(3, DbnSchema.Tcbbo, DbnWriterRoundTripTests.Tcbbo, DbnWriter.WriteTcbbo, DbnReader.ReadTcbboAsync, TcbboRecordDbn.ReadFromBytes);
                case "Cmbp1": return new Case<Cmbp1RecordDbn>(3, DbnSchema.Cmbp1, DbnWriterRoundTripTests.Cmbp1, DbnWriter.WriteCmbp1, DbnReader.ReadCmbp1Async, Cmbp1RecordDbn.ReadFromBytes);
                case "Mbo": return new Case<MboRecordDbn>(3, DbnSchema.Mbo, DbnWriterRoundTripTests.Mbo, DbnWriter.WriteMbo, DbnReader.ReadMboAsync, MboRecordDbn.ReadFromBytes);
                case "Mbp10": return new Case<Mbp10RecordDbn>(3, DbnSchema.Mbp10, DbnWriterRoundTripTests.Mbp10, DbnWriter.WriteMbp10, DbnReader.ReadMbp10Async, Mbp10RecordDbn.ReadFromBytes);
                case "Ohlcv": return new Case<OhlcvRecordDbn>(3, DbnSchema.Ohlcv1M, DbnWriterRoundTripTests.Ohlcv, DbnWriter.WriteOhlcv, DbnReader.ReadOhlcvAsync, OhlcvRecordDbn.ReadFromBytes);
                case "Status": return new Case<StatusRecordDbn>(3, DbnSchema.Status, DbnWriterRoundTripTests.Status, DbnWriter.WriteStatus, DbnReader.ReadStatusAsync, StatusRecordDbn.ReadFromBytes);
                case "Imbalance": return new Case<ImbalanceRecordDbn>(
                    3,
                    DbnSchema.Imbalance,
                    DbnWriterRoundTripTests.Imbalance,
                    DbnWriter.WriteImbalance,
                    DbnReader.ReadImbalanceAsync,
                    ImbalanceRecordDbn.ReadFromBytes);
                case "StatisticsV1": return new Case<StatisticsRecordDbn>(
                    1,
                    DbnSchema.Statistics,
                    () => DbnWriterRoundTripTests.Statistics(1_234_567L),
                    DbnWriter.WriteStatistics,
                    DbnReader.ReadStatisticsAsync,
                    StatisticsRecordDbn.ReadFromBytes);
                case "StatisticsV3": return new Case<StatisticsRecordDbn>(
                    3,
                    DbnSchema.Statistics,
                    () => DbnWriterRoundTripTests.Statistics(5_000_000_000L),
                    DbnWriter.WriteStatistics,
                    DbnReader.ReadStatisticsAsync,
                    StatisticsRecordDbn.ReadFromBytes);
                case "DefinitionsV1": return new Case<DefinitionRecordDbn>(
                    1,
                    DbnSchema.Definition,
                    DbnWriterRoundTripTests.DefinitionV1,
                    DbnWriter.WriteDefinitions,
                    DbnReader.ReadDefinitionsAsync,
                    DefinitionRecordDbn.ReadFromBytes);
                case "DefinitionsV3": return new Case<DefinitionRecordDbn>(
                    3,
                    DbnSchema.Definition,
                    DbnWriterRoundTripTests.DefinitionV3,
                    DbnWriter.WriteDefinitions,
                    DbnReader.ReadDefinitionsAsync,
                    DefinitionRecordDbn.ReadFromBytes);
                default: throw new ArgumentOutOfRangeException(nameof(name), name, null);
            }
        }

        // records that differ from each other, each one tick later than the last, so a record dropped, repeated or misplaced shows
        private static List<object> Records(ICase decoderCase, int count)
        {
            List<object> records = new List<object>(count);
            for(int i = 0; i < count; ++i)
            {
                object record = decoderCase.Sample();
                PropertyInfo tsEvent = record.GetType().GetProperty("TsEventUtc");
                tsEvent.SetValue(record, ((DateTime)tsEvent.GetValue(record)).AddTicks(i));
                records.Add(record);
            }

            return records;
        }

        private static int RecordsStart(byte[] dbnBytes)
        {
            return 8 + BitConverter.ToInt32(dbnBytes, 4);
        }

        private static void AssertEqual(List<object> expected, List<object> actual)
        {
            Assert.AreEqual(expected.Count, actual.Count, "record count");
            for(int i = 0; i < expected.Count; ++i)
            {
                RecordAssert.AllPropertiesEqual(expected[i], actual[i], "record " + i);
            }
        }

        // every price DBN's undefined price, every timestamp its undefined timestamp, the levels' too
        private static void Undefine(object record)
        {
            foreach(PropertyInfo property in record.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if(!property.CanWrite || property.GetCustomAttribute<ObsoleteAttribute>() != null)
                {
                    continue;
                }

                if(property.PropertyType == typeof(double))
                {
                    property.SetValue(record, double.NaN);
                }
                else if(property.PropertyType == typeof(DateTime))
                {
                    property.SetValue(record, DateTime.MinValue);
                }
                else if(property.PropertyType == typeof(DateTime?))
                {
                    property.SetValue(record, null);
                }
                else if(property.PropertyType == typeof(Mbp1LevelDbn) || property.PropertyType == typeof(CbboLevelDbn))
                {
                    Undefine(property.GetValue(record));
                }
                else if(property.PropertyType == typeof(Mbp1LevelDbn[]))
                {
                    foreach(Mbp1LevelDbn level in (Mbp1LevelDbn[])property.GetValue(record))
                    {
                        Undefine(level);
                    }
                }
            }
        }

        private static void SetSymbol(object record, string symbol)
        {
            record.GetType().GetProperty("Symbol")?.SetValue(record, symbol);
        }

        private interface ICase
        {
            object Sample();

            byte[] Write(IEnumerable<object> records);

            Task ReadAsync(Stream dbnStream, List<object> into);

            object ReadFromBytes(DbnRecordHeader header, BinaryReader reader);
        }

        private sealed class Case<T> : ICase
        {
            private readonly byte version;

            private readonly DbnSchema schema;

            private readonly Func<T> createSample;

            private readonly Action<Stream, DbnMetadata, IEnumerable<T>> writeRecords;

            private readonly Func<Stream, CancellationToken, IAsyncEnumerable<T>> readRecords;

            private readonly Func<DbnRecordHeader, BinaryReader, T> readFromBytes;

            public Case(
                byte version,
                DbnSchema schema,
                Func<T> createSample,
                Action<Stream, DbnMetadata, IEnumerable<T>> writeRecords,
                Func<Stream, CancellationToken, IAsyncEnumerable<T>> readRecords,
                Func<DbnRecordHeader, BinaryReader, T> readFromBytes)
            {
                this.version = version;
                this.schema = schema;
                this.createSample = createSample;
                this.writeRecords = writeRecords;
                this.readRecords = readRecords;
                this.readFromBytes = readFromBytes;
            }

            public object Sample()
            {
                return this.createSample();
            }

            public byte[] Write(IEnumerable<object> records)
            {
                return DbnWriterRoundTripTests.Write(DbnWriterRoundTripTests.Metadata(this.version, this.schema), records.Cast<T>().ToList(), this.writeRecords);
            }

            public async Task ReadAsync(Stream dbnStream, List<object> into)
            {
                await foreach(T record in this.readRecords(dbnStream, CancellationToken.None))
                {
                    into.Add(record);
                }
            }

            public object ReadFromBytes(DbnRecordHeader header, BinaryReader reader)
            {
                return this.readFromBytes(header, reader);
            }
        }

        /// <summary>
        /// A stream that serves its bytes a few at a time, from 1 to 13 per read, so records are cut at every offset.
        /// </summary>
        private sealed class TrickleStream : MemoryStream
        {
            private int nextReadBytes;

            public TrickleStream(byte[] dbnBytes)
                : base(dbnBytes, writable: false)
            {
            }

            // every read comes here: MemoryStream's own span read would call back into this override
            public override int Read(byte[] buffer, int offset, int count)
            {
                this.nextReadBytes = (this.nextReadBytes % 13) + 1;
                return base.Read(buffer, offset, Math.Min(count, this.nextReadBytes));
            }

            public override int Read(Span<byte> buffer)
            {
                byte[] chunkBytes = new byte[buffer.Length];
                int bytesRead = this.Read(chunkBytes, 0, chunkBytes.Length);
                chunkBytes.AsSpan(0, bytesRead).CopyTo(buffer);
                return bytesRead;
            }

            public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            {
                return Task.FromResult(this.Read(buffer, offset, count));
            }

            public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            {
                return new ValueTask<int>(this.Read(buffer.Span));
            }
        }
    }
}
