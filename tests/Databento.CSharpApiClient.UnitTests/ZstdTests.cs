// Ignore Spelling: Databento Dbn Zstd zst

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using Databento.CSharpApiClient.DataModel.Dbn;
using Databento.CSharpApiClient.DataModel.Json;
using Databento.CSharpApiClient.Transport;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using Moq;

namespace Databento.CSharpApiClient.UnitTests
{
    /// <summary>
    /// Zstandard-compressed DBN and JSON: <see cref="DbnReader"/> reads <c>.dbn.zst</c> data itself, and the Historical clients ask for, and decode, zstd timeseries responses as
    /// <see cref="DatabentoHistoricalOptions.Compression"/> says, the DBN client by default. The data is invented DBN and JSON, compressed in the test: with ZstdSharp on every
    /// target, so on .NET 11 the built-in decoder reads another implementation's frames, and with the built-in encoder on .NET 11 too.
    /// </summary>
    [TestClass]
    public class ZstdTests
    {
        private const string AnyDataset = "XNAS.ITCH";
        private const string AnySymbol = "SPY";

        private static readonly DateTimeOffset Start = new DateTimeOffset(2023, 11, 8, 14, 30, 0, TimeSpan.Zero);
        private static readonly DateTimeOffset End = Start.AddHours(1);

        // =====================================================================
        // DbnReader
        // =====================================================================

        [TestMethod]
        public async Task DbnReader_ZstdCompressedDbn_ReadsTheSameRecordsAsPlain()
        {
            byte[] plain = TradesDbn();

            List<TradeRecordDbn> fromPlain = await ReadTradesAsync(plain);
            List<TradeRecordDbn> fromZstd = await ReadTradesAsync(CompressWithZstdSharp(plain));

            Assert.AreEqual(3, fromPlain.Count);
            AssertSameTrades(fromPlain, fromZstd);
        }

        [TestMethod]
        public async Task DbnReader_SeveralZstdFrames_ReadsThemAsOneStream()
        {
            // a file written in pieces holds one frame after another; the cut falls inside a record
            byte[] plain = TradesDbn();
            byte[] frames = CompressWithZstdSharp(plain.AsSpan(0, 150).ToArray()).Concat(CompressWithZstdSharp(plain.AsSpan(150).ToArray())).ToArray();

            AssertSameTrades(await ReadTradesAsync(plain), await ReadTradesAsync(frames));
        }

        [TestMethod]
        public void DbnReader_ZstdCompressedDbn_SyncReadsTheSameRecords()
        {
            byte[] plain = TradesDbn();
            using MemoryStream stream = new MemoryStream(CompressWithZstdSharp(plain));

            Assert.AreEqual(3, DbnReader.ReadTrades(stream).Count());
        }

        [TestMethod]
        public async Task DbnReader_ZstdData_LeavesTheCallersStreamOpen()
        {
            using MemoryStream stream = new MemoryStream(CompressWithZstdSharp(TradesDbn()));

            await ToListAsync(DbnReader.ReadTradesAsync(stream));

            Assert.IsTrue(stream.CanRead, "the caller's stream is left open, as for plain DBN");
        }

        [TestMethod]
        public async Task DbnReader_TruncatedZstdData_ThrowsInvalidData()
        {
            byte[] compressed = CompressWithZstdSharp(TradesDbn());

            await Assert.ThrowsExceptionAsync<InvalidDataException>(() => ReadTradesAsync(compressed.AsSpan(0, compressed.Length - 5).ToArray()));
        }

        [TestMethod]
        public async Task DbnReader_SecondFrameCutShortAfterTheMetadata_ThrowsInvalidData()
        {
            // the cut falls inside the second frame, after the first has given the metadata and a record, so the decoder meets it while reading records
            byte[] plain = TradesDbn();
            byte[] second = CompressWithZstdSharp(plain.AsSpan(150).ToArray());
            byte[] frames = CompressWithZstdSharp(plain.AsSpan(0, 150).ToArray()).Concat(second.AsSpan(0, second.Length - 3).ToArray()).ToArray();

            await Assert.ThrowsExceptionAsync<InvalidDataException>(() => ReadTradesAsync(frames));
        }

        [TestMethod]
        public async Task DbnReader_CorruptFrameAfterTheMetadata_ThrowsInvalidData()
        {
            // the second frame's header descriptor gets its reserved bit (0x08), which every decoder refuses
            byte[] plain = TradesDbn();
            byte[] first = CompressWithZstdSharp(plain.AsSpan(0, 150).ToArray());
            byte[] second = CompressWithZstdSharp(plain.AsSpan(150).ToArray());
            second[4] |= 0x08;

            await Assert.ThrowsExceptionAsync<InvalidDataException>(() => ReadTradesAsync(first.Concat(second).ToArray()));
        }

        [TestMethod]
        public async Task DbnReader_ZstdDataThatIsNotDbn_ThrowsNotDbn()
        {
            InvalidDataException error = await Assert.ThrowsExceptionAsync<InvalidDataException>(
                () => ReadTradesAsync(CompressWithZstdSharp(Encoding.ASCII.GetBytes("<html>not dbn at all</html>"))));

            StringAssert.Contains(error.Message, "Not DBN data");
        }

        [TestMethod]
        public async Task DbnReader_DataNeitherDbnNorZstd_SaysSo()
        {
            InvalidDataException error = await Assert.ThrowsExceptionAsync<InvalidDataException>(() => ReadTradesAsync(Encoding.ASCII.GetBytes("<html>error page</html>")));

            StringAssert.Contains(error.Message, "Not DBN data");
            Assert.IsFalse(error.Message.Contains("decompressed first", StringComparison.Ordinal), "zstd data is now read, so the message no longer asks for it to be decompressed");
        }

        [TestMethod]
        public async Task DbnReader_StreamShorterThanTheZstdMagic_ThrowsTruncated()
        {
            await Assert.ThrowsExceptionAsync<InvalidDataException>(() => ReadTradesAsync(new byte[] { 0x28, 0xB5 }));
        }

#if NET11_0_OR_GREATER
        [TestMethod]
        public async Task DbnReader_FramesOfTheBuiltInEncoder_ReadTheSameRecords()
        {
            byte[] plain = TradesDbn();
            using MemoryStream compressed = new MemoryStream();
            using(System.IO.Compression.ZstandardStream zstd = new System.IO.Compression.ZstandardStream(compressed, System.IO.Compression.CompressionMode.Compress, leaveOpen: true))
            {
                zstd.Write(plain);
            }

            AssertSameTrades(await ReadTradesAsync(plain), await ReadTradesAsync(compressed.ToArray()));
        }
#endif

        // =====================================================================
        // DBN client
        // =====================================================================

        [TestMethod]
        public async Task DbnClient_DefaultCompression_AsksForZstdAndDecodesTheResponse()
        {
            // the API sends DBN uncompressed whatever the transport negotiates, so the DBN client asks for zstd unless told otherwise
            byte[] plain = TradesDbn();
            List<Dictionary<string, string>> forms = new List<Dictionary<string, string>>();
            using DatabentoHistoricalClient client = new DatabentoHistoricalClient(Options(compression: null), Transport(CompressWithZstdSharp(plain), forms));

            TradeRecordDbn[] records = await client.GetTradesAsync(AnyDataset, AnySymbol, Start, End);

            Assert.AreEqual("zstd", forms.Single()["compression"]);
            AssertSameTrades(await ReadTradesAsync(plain), records.ToList());
        }

        [TestMethod]
        public async Task DbnClient_NoneCompression_AsksForNoneAndReadsPlainDbn()
        {
            byte[] plain = TradesDbn();
            List<Dictionary<string, string>> forms = new List<Dictionary<string, string>>();
            using DatabentoHistoricalClient client = new DatabentoHistoricalClient(Options(DataCompression.None), Transport(plain, forms));

            TradeRecordDbn[] records = await client.GetTradesAsync(AnyDataset, AnySymbol, Start, End);

            Assert.AreEqual("none", forms.Single()["compression"]);
            AssertSameTrades(await ReadTradesAsync(plain), records.ToList());
        }

        [TestMethod]
        public async Task DbnClient_OptionsChangedAfterConstruction_DoNotReachItsRequests()
        {
            DatabentoHistoricalOptions options = Options(DataCompression.None);
            List<Dictionary<string, string>> forms = new List<Dictionary<string, string>>();
            using DatabentoHistoricalClient client = new DatabentoHistoricalClient(options, Transport(TradesDbn(), forms));

            options.Compression = DataCompression.Zstd;
            await client.GetTradesAsync(AnyDataset, AnySymbol, Start, End);

            Assert.AreEqual("none", forms.Single()["compression"]);
        }

        [TestMethod]
        public async Task DbnClient_ZstdCompression_AsksForZstdAndDecodesTheResponse()
        {
            byte[] plain = TradesDbn();
            List<Dictionary<string, string>> forms = new List<Dictionary<string, string>>();
            using DatabentoHistoricalClient client = new DatabentoHistoricalClient(Options(DataCompression.Zstd), Transport(CompressWithZstdSharp(plain), forms));

            TradeRecordDbn[] records = await client.GetTradesAsync(AnyDataset, AnySymbol, Start, End);

            Assert.AreEqual("zstd", forms.Single()["compression"]);
            AssertSameTrades(await ReadTradesAsync(plain), records.ToList());
        }

        [TestMethod]
        public async Task DbnClient_CompressionOutsideItsEnum_IsRefused()
        {
            using DatabentoHistoricalClient client = new DatabentoHistoricalClient(Options((DataCompression)7), Transport(TradesDbn(), new List<Dictionary<string, string>>()));

            await Assert.ThrowsExceptionAsync<ArgumentOutOfRangeException>(() => client.GetTradesAsync(AnyDataset, AnySymbol, Start, End));
        }

        // =====================================================================
        // JSON client
        // =====================================================================

        [TestMethod]
        public void Options_Compression_IsUnsetByDefault()
        {
            // unset leaves each client its own default: zstd for DBN, none (the transport's gzip) for JSON
            Assert.IsNull(new DatabentoHistoricalOptions().Compression);
        }

        [TestMethod]
        public async Task JsonClient_DefaultCompression_AsksForNone()
        {
            List<Dictionary<string, string>> forms = new List<Dictionary<string, string>>();
            using DatabentoHistoricalJsonClient client = new DatabentoHistoricalJsonClient(Options(compression: null), Transport(Encoding.UTF8.GetBytes(TradesJson()), forms));

            TradeRecordJson[] records = await client.GetTradesAsync(AnyDataset, AnySymbol, Start, End);

            Assert.AreEqual("none", forms.Single()["compression"]);
            Assert.AreEqual(2, records.Length);
        }

        [TestMethod]
        public async Task JsonClient_ZstdCompression_AsksForZstdAndDecodesTheResponse()
        {
            List<Dictionary<string, string>> forms = new List<Dictionary<string, string>>();
            using DatabentoHistoricalJsonClient client = new DatabentoHistoricalJsonClient(
                Options(DataCompression.Zstd),
                Transport(CompressWithZstdSharp(Encoding.UTF8.GetBytes(TradesJson())), forms));

            TradeRecordJson[] records = await client.GetTradesAsync(AnyDataset, AnySymbol, Start, End);

            Assert.AreEqual("zstd", forms.Single()["compression"]);
            CollectionAssert.AreEqual(new uint[] { 1, 2 }, records.Select(record => record.Sequence).ToArray());
            Assert.IsTrue(records.All(record => record.Symbol == AnySymbol));
        }

        [TestMethod]
        public async Task JsonClient_CompressionChangedAfterTheCall_ReadsTheResponseAsSent()
        {
            // the request is built when the stream is asked for; the response is read as it came, whatever the options say by the time it is enumerated
            DatabentoHistoricalOptions options = Options(compression: null);
            List<Dictionary<string, string>> forms = new List<Dictionary<string, string>>();
            using DatabentoHistoricalJsonClient client = new DatabentoHistoricalJsonClient(options, Transport(Encoding.UTF8.GetBytes(TradesJson()), forms));

            IAsyncEnumerable<TradeRecordJson> stream = client.StreamTradesAsync(AnyDataset, AnySymbol, Start, End);
            options.Compression = DataCompression.Zstd;
            List<TradeRecordJson> records = await ToListAsync(stream);

            Assert.AreEqual("none", forms.Single()["compression"]);
            Assert.AreEqual(2, records.Count);
        }

        [TestMethod]
        public async Task JsonClient_OptionsChangedAfterConstruction_DoNotReachItsRequests()
        {
            DatabentoHistoricalOptions options = Options(compression: null);
            List<Dictionary<string, string>> forms = new List<Dictionary<string, string>>();
            using DatabentoHistoricalJsonClient client = new DatabentoHistoricalJsonClient(options, Transport(Encoding.UTF8.GetBytes(TradesJson()), forms));

            options.Compression = DataCompression.Zstd;
            await client.GetTradesAsync(AnyDataset, AnySymbol, Start, End);

            Assert.AreEqual("none", forms.Single()["compression"]);
        }

        [TestMethod]
        public async Task JsonClient_ZstdResponseCutShort_ThrowsInvalidData()
        {
            // as a gzip response cut short does
            byte[] compressed = CompressWithZstdSharp(Encoding.UTF8.GetBytes(TradesJson()));
            using DatabentoHistoricalJsonClient client = new DatabentoHistoricalJsonClient(
                Options(DataCompression.Zstd),
                Transport(compressed.AsSpan(0, compressed.Length - 3).ToArray(), new List<Dictionary<string, string>>()));

            await Assert.ThrowsExceptionAsync<InvalidDataException>(() => client.GetTradesAsync(AnyDataset, AnySymbol, Start, End));
        }

        [TestMethod]
        public void Transport_NegotiatesTheSameEncodingsOnEveryTarget()
        {
            // .NET 11's DecompressionMethods.All adds zstd; the transport asks for the encodings .NET 8 asks for, so the wire does not differ by target
            using System.Net.Http.HttpClientHandler handler = HttpCompression.CreateDecompressingHandler();

            Assert.AreEqual(DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli, handler.AutomaticDecompression);
        }

        [TestMethod]
        public async Task JsonClient_CompressionOutsideItsEnum_IsRefused()
        {
            using DatabentoHistoricalJsonClient client = new DatabentoHistoricalJsonClient(Options((DataCompression)7), Transport(Array.Empty<byte>(), new List<Dictionary<string, string>>()));

            await Assert.ThrowsExceptionAsync<ArgumentOutOfRangeException>(() => client.GetTradesAsync(AnyDataset, AnySymbol, Start, End));
        }

        // =====================================================================
        // Helpers
        // =====================================================================

        private static byte[] TradesDbn()
        {
            return DbnBinaryBuilder.BuildTradesStream(Trade(1, 410.25), Trade(2, 410.50), Trade(3, 410.75));
        }

        private static TradesSeed Trade(uint sequence, double price)
        {
            return new TradesSeed
            {
                PublisherId = 2,
                InstrumentId = 15144,
                TsEvent = Start.AddSeconds(sequence),
                TsReceived = Start.AddSeconds(sequence).AddMilliseconds(1),
                Price = price,
                Size = 100 + sequence,
                Sequence = sequence,
            };
        }

        private static string TradesJson()
        {
            return TradeLine(1) + "\n" + TradeLine(2) + "\n";
        }

        private static string TradeLine(int sequence)
        {
            return "{\"hd\":{\"rtype\":0,\"publisher_id\":2,\"instrument_id\":15144,\"ts_event\":\"2023-11-08T14:30:0" + sequence + ".000000000Z\"},\"price\":\"410.25\",\"size\":100,"
                + "\"action\":\"T\",\"side\":\"N\",\"flags\":0,\"depth\":0,\"ts_recv\":\"2023-11-08T14:30:0" + sequence + ".001000000Z\",\"ts_in_delta\":0,\"sequence\":" + sequence + "}";
        }

        private static byte[] CompressWithZstdSharp(byte[] data)
        {
            using MemoryStream compressed = new MemoryStream();
            using(ZstdSharp.CompressionStream zstd = new ZstdSharp.CompressionStream(compressed, 3, 0, leaveOpen: true))
            {
                zstd.Write(data);
            }

            return compressed.ToArray();
        }

        private static DatabentoHistoricalOptions Options(DataCompression? compression)
        {
            DatabentoHistoricalOptions options = new DatabentoHistoricalOptions
            {
                ApiKey = "db-test",
                MaxRetries = 0,
            };
            if(compression.HasValue)
            {
                options.Compression = compression.Value;
            }

            return options;
        }

        private static IHttpTransport Transport(byte[] body, List<Dictionary<string, string>> forms)
        {
            Mock<IHttpTransport> transport = new Mock<IHttpTransport>(MockBehavior.Strict);
            transport
                .Setup(t => t.SendAsync(It.IsAny<HttpRequestMessage>(), It.IsAny<CancellationToken>()))
                .Callback<HttpRequestMessage, CancellationToken>((request, _) => forms.Add(
                    request.Content.ReadAsStringAsync().GetAwaiter().GetResult()
                        .Split('&')
                        .Select(field => field.Split('=', 2))
                        .ToDictionary(pair => WebUtility.UrlDecode(pair[0]), pair => WebUtility.UrlDecode(pair[1]))))
                .ReturnsAsync(() => new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StreamContent(new FakeContentStream(body)),
                });
            transport.Setup(t => t.Dispose());
            return transport.Object;
        }

        private static async Task<List<TradeRecordDbn>> ReadTradesAsync(byte[] data)
        {
            using MemoryStream stream = new MemoryStream(data);
            return await ToListAsync(DbnReader.ReadTradesAsync(stream));
        }

        private static async Task<List<T>> ToListAsync<T>(IAsyncEnumerable<T> records)
        {
            List<T> list = new List<T>();
            await foreach(T record in records)
            {
                list.Add(record);
            }

            return list;
        }

        private static void AssertSameTrades(List<TradeRecordDbn> expected, List<TradeRecordDbn> actual)
        {
            Assert.AreEqual(expected.Count, actual.Count);
            for(int i = 0; i < expected.Count; i++)
            {
                Assert.AreEqual(expected[i].Sequence, actual[i].Sequence);
                Assert.AreEqual(expected[i].Price, actual[i].Price);
                Assert.AreEqual(expected[i].Size, actual[i].Size);
                Assert.AreEqual(expected[i].TsEventUtc, actual[i].TsEventUtc);
                Assert.AreEqual(expected[i].TsReceivedUtc, actual[i].TsReceivedUtc);
            }
        }
    }
}
