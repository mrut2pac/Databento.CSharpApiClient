using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using Databento.CSharpApiClient.DataModel;
using Databento.CSharpApiClient.DataModel.Dbn;
using Databento.CSharpApiClient.Exceptions;

namespace Databento.CSharpApiClient.UnitTests
{
    /// <summary>
    /// A live session over a fake gateway connection (<see cref="FakeGatewayStream"/>): the handshake and its CRAM reply, the control lines the client writes, and the records it reads,
    /// heartbeats, silence and the gateway's errors included. The protocol's shapes are the gateway's, as seen on GLBX.MDP3 on 2026-12-21; every value is invented.
    /// </summary>
    [TestClass]
    public class DatabentoLiveClientTests
    {
        // not a key: any text does, since the client only hashes it into the CRAM reply and sends its last 5 characters
        private const string ApiKey = "databento-fake-key";
        private const string Challenge = "Vh8Qk3mZpR7tW2xY9bN4cL6dF1gJ5sA0";

        // sha256("{challenge}|{api key}") in lower-case hex, then '-' and the key's last 5 characters
        private const string CramReply = "9feeea04ef2cb4842e69680c4d586b27623c489ebc0f0271cf0421fd1a0d1d2e-e-key";
        private const string Accepted = "success=1|session_id=1766400000";

        // =====================================================================
        // Options
        // =====================================================================

        [TestMethod]
        public void Options_HaveTheGatewayDefaults()
        {
            DatabentoLiveOptions options = new DatabentoLiveOptions();

            Assert.AreEqual(13000, options.GatewayPort);
            Assert.IsNull(options.GatewayHost);
            Assert.IsNull(options.HeartbeatInterval);
            Assert.IsFalse(options.DeliverHeartbeats);
            Assert.IsNull(options.SlowReaderBehavior);
            Assert.AreEqual(TimeSpan.FromSeconds(10), options.ConnectTimeout);
            Assert.AreEqual(TimeSpan.FromSeconds(30), options.AuthenticationTimeout);
            Assert.AreEqual(DataCompression.None, options.Compression);
        }

        [TestMethod]
        public void Constructor_CompressionOutsideItsEnum_Throws()
        {
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => new DatabentoLiveClient(new DatabentoLiveOptions { ApiKey = ApiKey, Compression = (DataCompression)7 }));
        }

        [TestMethod]
        public void Constructor_WithoutApiKey_Throws()
        {
            Assert.ThrowsException<ArgumentNullException>(() => new DatabentoLiveClient(null));
            Assert.ThrowsException<ArgumentException>(() => new DatabentoLiveClient(new DatabentoLiveOptions()));
            Assert.ThrowsException<ArgumentException>(() => new DatabentoLiveClient(new DatabentoLiveOptions { ApiKey = "db-1" }));
        }

        [TestMethod]
        [DataRow(4.0)]
        [DataRow(1801.0)]
        [DataRow(5.5)]
        public void Constructor_HeartbeatIntervalOutsideWholeSeconds5To1800_Throws(double seconds)
        {
            DatabentoLiveOptions options = new DatabentoLiveOptions { ApiKey = ApiKey, HeartbeatInterval = TimeSpan.FromSeconds(seconds) };

            Assert.ThrowsException<ArgumentOutOfRangeException>(() => new DatabentoLiveClient(options));
        }

        [TestMethod]
        [DataRow("client|x")]
        [DataRow("client\nx")]
        public void Constructor_UserAgentThatWouldBreakTheAuthLine_Throws(string userAgent)
        {
            Assert.ThrowsException<ArgumentException>(() => new DatabentoLiveClient(new DatabentoLiveOptions { ApiKey = ApiKey, UserAgent = userAgent }));
        }

        [TestMethod]
        public void ReplayWindowStart_IsTheUnixEpoch()
        {
            Assert.AreEqual(DateTimeOffset.UnixEpoch, DatabentoLiveClient.ReplayWindowStart);
        }

        // =====================================================================
        // Connect and authenticate
        // =====================================================================

        [TestMethod]
        public async Task Connect_DerivesTheGatewayFromTheDataset()
        {
            FakeGatewayStream gateway = Gateway();
            string host = null;
            int port = 0;
            using(DatabentoLiveClient client = new DatabentoLiveClient(Options(), (gatewayHost, gatewayPort, cancellationToken) =>
            {
                host = gatewayHost;
                port = gatewayPort;
                return Task.FromResult<Stream>(gateway);
            }))
            {
                await client.ConnectAsync(Datasets.GlbxMdp3);

                Assert.AreEqual("glbx-mdp3.lsg.databento.com", host);
                Assert.AreEqual(13000, port);
                Assert.AreEqual(Datasets.GlbxMdp3, client.Dataset);
                Assert.AreEqual("1766400000", client.SessionId);
            }
        }

        [TestMethod]
        public async Task Connect_GatewayHostAndPortOverridden_AreUsed()
        {
            FakeGatewayStream gateway = Gateway();
            string host = null;
            int port = 0;
            DatabentoLiveOptions options = Options();
            options.GatewayHost = "127.0.0.1";
            options.GatewayPort = 13001;
            using(DatabentoLiveClient client = new DatabentoLiveClient(options, (gatewayHost, gatewayPort, cancellationToken) =>
            {
                host = gatewayHost;
                port = gatewayPort;
                return Task.FromResult<Stream>(gateway);
            }))
            {
                await client.ConnectAsync(Datasets.GlbxMdp3);

                Assert.AreEqual("127.0.0.1", host);
                Assert.AreEqual(13001, port);
            }
        }

        [TestMethod]
        public async Task Connect_SendsTheAuthLineWithTheCramReply()
        {
            FakeGatewayStream gateway = Gateway();
            using(DatabentoLiveClient client = Client(gateway))
            {
                await client.ConnectAsync(Datasets.GlbxMdp3);

                Assert.AreEqual(
                    "auth=" + CramReply + "|dataset=GLBX.MDP3|encoding=dbn|ts_out=0|compression=none|client=DatabentoLiveClient/1.0",
                    gateway.Lines.Single());
            }
        }

        [TestMethod]
        public async Task Connect_SendsTheHeartbeatIntervalAndSlowReaderBehaviorWhenSet()
        {
            FakeGatewayStream gateway = Gateway();
            DatabentoLiveOptions options = Options();
            options.UserAgent = "MyApp/2.1";
            options.HeartbeatInterval = TimeSpan.FromSeconds(5);
            options.SlowReaderBehavior = SlowReaderBehavior.Skip;
            using(DatabentoLiveClient client = Client(gateway, options))
            {
                await client.ConnectAsync(Datasets.GlbxMdp3);

                Assert.AreEqual(
                    "auth=" + CramReply + "|dataset=GLBX.MDP3|encoding=dbn|ts_out=0|compression=none|client=MyApp/2.1|heartbeat_interval_s=5|slow_reader_behavior=skip",
                    gateway.Lines.Single());
            }
        }

        [TestMethod]
        public async Task Connect_GreetingAndChallengeReadAByteAtATime_Authenticates()
        {
            FakeGatewayStream gateway = Gateway();
            gateway.MaxReadBytes = 1;
            using(DatabentoLiveClient client = Client(gateway))
            {
                await client.ConnectAsync(Datasets.GlbxMdp3);

                Assert.AreEqual("1766400000", client.SessionId);
                StringAssert.StartsWith(gateway.Lines.Single(), "auth=" + CramReply + "|");
            }
        }

        [TestMethod]
        public void Connect_Sync_Authenticates()
        {
            FakeGatewayStream gateway = Gateway();
            using(DatabentoLiveClient client = Client(gateway))
            {
                client.Connect(Datasets.GlbxMdp3);

                Assert.AreEqual("1766400000", client.SessionId);
            }
        }

        [TestMethod]
        public async Task Connect_AuthRefused_ThrowsAuthenticationFailedWithTheGatewaysMessage()
        {
            FakeGatewayStream gateway = Gateway("success=0|error=Authentication failed.");
            using(DatabentoLiveClient client = Client(gateway))
            {
                DatabentoLiveException ex = await Assert.ThrowsExceptionAsync<DatabentoLiveException>(() => client.ConnectAsync(Datasets.GlbxMdp3));

                Assert.AreEqual(LiveFailureReason.AuthenticationFailed, ex.Reason);
                StringAssert.Contains(ex.Message, "Authentication failed.");
                Assert.IsTrue(gateway.IsDisposed);
            }
        }

        [TestMethod]
        public async Task Connect_NoLiveLicense_ThrowsLicenseRequired()
        {
            FakeGatewayStream gateway = Gateway("success=0|error=A live data license is required to access XNAS.ITCH.");
            using(DatabentoLiveClient client = Client(gateway))
            {
                DatabentoLiveException ex = await Assert.ThrowsExceptionAsync<DatabentoLiveException>(() => client.ConnectAsync(Datasets.XnasItch));

                Assert.AreEqual(LiveFailureReason.LicenseRequired, ex.Reason);
                StringAssert.Contains(ex.Message, "A live data license is required to access XNAS.ITCH.");
            }
        }

        [TestMethod]
        public async Task Connect_ReplyWithoutSuccess_ThrowsGatewayError()
        {
            FakeGatewayStream gateway = Gateway("session_id=1766400000");
            using(DatabentoLiveClient client = Client(gateway))
            {
                DatabentoLiveException ex = await Assert.ThrowsExceptionAsync<DatabentoLiveException>(() => client.ConnectAsync(Datasets.GlbxMdp3));

                Assert.AreEqual(LiveFailureReason.GatewayError, ex.Reason);
            }
        }

        [TestMethod]
        public async Task Connect_ClosedBeforeTheChallenge_ThrowsConnectionClosed()
        {
            FakeGatewayStream gateway = new FakeGatewayStream();
            gateway.SendLine("lsg_version=0.9.4");
            gateway.End();
            using(DatabentoLiveClient client = Client(gateway))
            {
                DatabentoLiveException ex = await Assert.ThrowsExceptionAsync<DatabentoLiveException>(() => client.ConnectAsync(Datasets.GlbxMdp3));

                Assert.AreEqual(LiveFailureReason.ConnectionClosed, ex.Reason);
                Assert.IsTrue(gateway.IsDisposed);
            }
        }

        [TestMethod]
        public async Task Connect_NoChallengeWithinTheAuthenticationTimeout_ThrowsTimeout()
        {
            FakeGatewayStream gateway = new FakeGatewayStream();
            gateway.SendLine("lsg_version=0.9.4");
            DatabentoLiveOptions options = Options();
            options.AuthenticationTimeout = TimeSpan.FromMilliseconds(100);
            using(DatabentoLiveClient client = Client(gateway, options))
            {
                await Assert.ThrowsExceptionAsync<TimeoutException>(() => client.ConnectAsync(Datasets.GlbxMdp3));

                Assert.IsTrue(gateway.IsDisposed);
            }
        }

        [TestMethod]
        public async Task Connect_Twice_Throws()
        {
            using(DatabentoLiveClient client = Client(Gateway()))
            {
                await client.ConnectAsync(Datasets.GlbxMdp3);

                await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => client.ConnectAsync(Datasets.GlbxMdp3));
            }
        }

        // =====================================================================
        // Subscribe
        // =====================================================================

        [TestMethod]
        public async Task Subscribe_WritesOneLine()
        {
            FakeGatewayStream gateway = Gateway();
            using(DatabentoLiveClient client = await ConnectedAsync(gateway))
            {
                await client.SubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ESH7", "ESM7" });

                Assert.AreEqual("schema=trades|stype_in=raw_symbol|id=0|symbols=ESH7,ESM7|snapshot=0|is_last=1", gateway.Lines.Last());
            }
        }

        [TestMethod]
        public async Task Subscribe_WithStart_SendsItInUnixNanoseconds()
        {
            FakeGatewayStream gateway = Gateway();
            using(DatabentoLiveClient client = await ConnectedAsync(gateway))
            {
                DateTimeOffset start = new DateTimeOffset(2026, 3, 2, 14, 30, 0, TimeSpan.Zero).AddTicks(1234567);

                await client.SubscribeAsync(Schema.Trades, SymbolTypes.Parent, new[] { "ES.FUT" }, start);

                Assert.AreEqual("schema=trades|stype_in=parent|start=1772461800123456700|id=0|symbols=ES.FUT|snapshot=0|is_last=1", gateway.Lines.Last());
            }
        }

        [TestMethod]
        public async Task Subscribe_FromTheReplayWindowStart_SendsStartZero()
        {
            FakeGatewayStream gateway = Gateway();
            using(DatabentoLiveClient client = await ConnectedAsync(gateway))
            {
                await client.SubscribeAsync(Schema.Ohlcv1Min, SymbolTypes.RawSymbol, new[] { "ESH7" }, DatabentoLiveClient.ReplayWindowStart);

                Assert.AreEqual("schema=ohlcv-1m|stype_in=raw_symbol|start=0|id=0|symbols=ESH7|snapshot=0|is_last=1", gateway.Lines.Last());
            }
        }

        [TestMethod]
        public async Task Subscribe_StartBeforeTheEpoch_Throws()
        {
            FakeGatewayStream gateway = Gateway();
            using(DatabentoLiveClient client = await ConnectedAsync(gateway))
            {
                await Assert.ThrowsExceptionAsync<ArgumentOutOfRangeException>(
                    () => client.SubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ESH7" }, DateTimeOffset.UnixEpoch.AddTicks(-1)));
            }
        }

        [TestMethod]
        public async Task Subscribe_ManySymbols_ChunksThemBy500WithIsLastOnTheLastChunk()
        {
            FakeGatewayStream gateway = Gateway();
            using(DatabentoLiveClient client = await ConnectedAsync(gateway))
            {
                string[] symbols = Enumerable.Range(0, 1201).Select(i => "S" + i).ToArray();

                await client.SubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, symbols);
                await client.SubscribeAsync(Schema.Ohlcv1Sec, SymbolTypes.RawSymbol, new[] { "ESH7" });

                List<string> lines = gateway.Lines.Skip(1).ToList();
                Assert.AreEqual(4, lines.Count);
                Assert.AreEqual("schema=trades|stype_in=raw_symbol|id=0|symbols=" + string.Join(",", symbols.Take(500)) + "|snapshot=0|is_last=0", lines[0]);
                Assert.AreEqual("schema=trades|stype_in=raw_symbol|id=0|symbols=" + string.Join(",", symbols.Skip(500).Take(500)) + "|snapshot=0|is_last=0", lines[1]);
                Assert.AreEqual("schema=trades|stype_in=raw_symbol|id=0|symbols=" + string.Join(",", symbols.Skip(1000)) + "|snapshot=0|is_last=1", lines[2]);
                Assert.AreEqual("schema=ohlcv-1s|stype_in=raw_symbol|id=1|symbols=ESH7|snapshot=0|is_last=1", lines[3]);
            }
        }

        [TestMethod]
        public async Task Subscribe_NoSymbols_Throws()
        {
            FakeGatewayStream gateway = Gateway();
            using(DatabentoLiveClient client = await ConnectedAsync(gateway))
            {
                await Assert.ThrowsExceptionAsync<ArgumentNullException>(() => client.SubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, null));
                await Assert.ThrowsExceptionAsync<ArgumentException>(() => client.SubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, Array.Empty<string>()));
                await Assert.ThrowsExceptionAsync<ArgumentException>(() => client.SubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ESH7", "" }));
                await Assert.ThrowsExceptionAsync<ArgumentException>(() => client.SubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ESH7|snapshot=1" }));
                Assert.AreEqual(1, gateway.Lines.Count);
            }
        }

        [DataTestMethod]
        [DataRow(SymbolTypes.Parent, "NQH7")]
        [DataRow(SymbolTypes.Parent, "nq.fut")]
        [DataRow(SymbolTypes.Parent, ".FUT")]
        [DataRow(SymbolTypes.Continuous, "NQ")]
        [DataRow(SymbolTypes.Continuous, "NQ.x.0")]
        [DataRow(SymbolTypes.Continuous, "NQ.c.")]
        [DataRow(SymbolTypes.Continuous, ".c.0")]
        [DataRow(SymbolTypes.InstrumentId, "ESH7")]
        [DataRow(SymbolTypes.InstrumentId, "-1")]
        public async Task Subscribe_MalformedSymbol_ThrowsWithoutSending(string stypeIn, string symbol)
        {
            FakeGatewayStream gateway = Gateway();
            using(DatabentoLiveClient client = await ConnectedAsync(gateway))
            {
                int sentLines = gateway.Lines.Count;

                ArgumentException thrown = await Assert.ThrowsExceptionAsync<ArgumentException>(() => client.SubscribeAsync(Schema.Trades, stypeIn, new[] { symbol }));

                Assert.AreEqual("symbols", thrown.ParamName);
                StringAssert.Contains(thrown.Message, symbol);
                Assert.AreEqual(sentLines, gateway.Lines.Count);
            }
        }

        [DataTestMethod]
        [DataRow(SymbolTypes.Parent, "ES.FUT")]
        [DataRow(SymbolTypes.Parent, "SPXW.OPT")]
        [DataRow(SymbolTypes.Parent, "A.B.SPOT")]
        [DataRow(SymbolTypes.Parent, "ALL_SYMBOLS")]
        [DataRow(SymbolTypes.Continuous, "ES.c.0")]
        [DataRow(SymbolTypes.Continuous, "ES.N.12")]
        [DataRow(SymbolTypes.InstrumentId, "4294967295")]
        [DataRow(SymbolTypes.RawSymbol, "ES.FUT")]
        public async Task Subscribe_WellFormedSymbol_IsSent(string stypeIn, string symbol)
        {
            FakeGatewayStream gateway = Gateway();
            using(DatabentoLiveClient client = await ConnectedAsync(gateway))
            {
                await client.SubscribeAsync(Schema.Trades, stypeIn, new[] { symbol });

                StringAssert.Contains(gateway.Lines.Last(), "|stype_in=" + stypeIn + "|id=0|symbols=" + symbol + "|");
            }
        }

        [TestMethod]
        public async Task Subscribe_BeforeConnect_Throws()
        {
            using(DatabentoLiveClient client = Client(Gateway()))
            {
                await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => client.SubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ESH7" }));
            }
        }

        [TestMethod]
        public void Subscribe_Sync_WritesTheLine()
        {
            FakeGatewayStream gateway = Gateway();
            using(DatabentoLiveClient client = Client(gateway))
            {
                client.Connect(Datasets.GlbxMdp3);

                client.Subscribe(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ESH7" });
                client.SubscribeWithSnapshot(Schema.Mbo, SymbolTypes.RawSymbol, new[] { "ESH7" });

                Assert.AreEqual("schema=trades|stype_in=raw_symbol|id=0|symbols=ESH7|snapshot=0|is_last=1", gateway.Lines[1]);
                Assert.AreEqual("schema=mbo|stype_in=raw_symbol|id=1|symbols=ESH7|snapshot=1|is_last=1", gateway.Lines[2]);
            }
        }

        [TestMethod]
        public async Task SubscribeWithSnapshot_Mbo_SendsSnapshotOne()
        {
            FakeGatewayStream gateway = Gateway();
            using(DatabentoLiveClient client = await ConnectedAsync(gateway))
            {
                await client.SubscribeWithSnapshotAsync(Schema.Mbo, SymbolTypes.Parent, new[] { "ES.FUT" });

                Assert.AreEqual("schema=mbo|stype_in=parent|id=0|symbols=ES.FUT|snapshot=1|is_last=1", gateway.Lines.Last());
            }
        }

        [TestMethod]
        [DataRow(Schema.Tbbo)]
        [DataRow(Schema.Trades)]
        [DataRow(Schema.Mbp1)]
        public async Task SubscribeWithSnapshot_OtherThanMbo_ThrowsWithoutSending(string schema)
        {
            FakeGatewayStream gateway = Gateway();
            using(DatabentoLiveClient client = await ConnectedAsync(gateway))
            {
                await Assert.ThrowsExceptionAsync<ArgumentException>(() => client.SubscribeWithSnapshotAsync(schema, SymbolTypes.RawSymbol, new[] { "ESH7" }));

                Assert.AreEqual(1, gateway.Lines.Count);
            }
        }

        [TestMethod]
        [DataRow(Schema.Tbbo, Schema.Mbp1)]
        [DataRow(Schema.Mbp1, Schema.Tbbo)]
        public async Task Subscribe_TbboAndMbp1InOneSession_ThrowsWithoutSending(string first, string second)
        {
            FakeGatewayStream gateway = Gateway();
            using(DatabentoLiveClient client = await ConnectedAsync(gateway))
            {
                await client.SubscribeAsync(first, SymbolTypes.RawSymbol, new[] { "ESH7" });

                await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => client.SubscribeAsync(second, SymbolTypes.RawSymbol, new[] { "ESM7" }));

                Assert.AreEqual(2, gateway.Lines.Count);
            }
        }

        // =====================================================================
        // Start and read
        // =====================================================================

        [TestMethod]
        public async Task Start_SendsStartSessionAndReadsTheMetadata()
        {
            FakeGatewayStream gateway = Gateway();
            AnswerStart(gateway, LiveStreamBuilder.Build(3));
            using(DatabentoLiveClient client = await ConnectedAsync(gateway))
            {
                await client.SubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ESH7" });

                DbnMetadata metadata = await client.StartAsync();

                Assert.AreEqual("start_session", gateway.Lines.Last());
                Assert.AreEqual((byte)3, metadata.Version);
                Assert.AreEqual(Datasets.GlbxMdp3, metadata.Dataset);
                Assert.AreSame(metadata, client.Metadata);
            }
        }

        [TestMethod]
        public void Start_Sync_ReadsTheMetadata()
        {
            FakeGatewayStream gateway = Gateway();
            AnswerStart(gateway, LiveStreamBuilder.Build(3));
            using(DatabentoLiveClient client = Client(gateway))
            {
                client.Connect(Datasets.GlbxMdp3);
                client.Subscribe(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ESH7" });

                DbnMetadata metadata = client.Start();

                Assert.AreEqual((byte)3, metadata.Version);
            }
        }

        [TestMethod]
        public async Task Start_Twice_Throws()
        {
            FakeGatewayStream gateway = Gateway();
            AnswerStart(gateway, LiveStreamBuilder.Build(3));
            using(DatabentoLiveClient client = await ConnectedAsync(gateway))
            {
                await client.StartAsync();

                await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => client.StartAsync());
            }
        }

        [TestMethod]
        public async Task ReadAll_BeforeStart_Throws()
        {
            using(DatabentoLiveClient client = await ConnectedAsync(Gateway()))
            {
                Assert.ThrowsException<InvalidOperationException>(() => client.ReadAllAsync());
            }
        }

        [TestMethod]
        public async Task ReadAll_GivesTheRecordsWithTheirContractsSymbols()
        {
            FakeGatewayStream gateway = Gateway();
            AnswerStart(gateway, LiveStreamBuilder.Build(
                3,
                LiveStreamBuilder.System(3, LiveSystemCode.SubscriptionAck, "Subscription request 0 for trades data succeeded"),
                LiveStreamBuilder.Mapping(3, 11, DbnSType.Parent, "ES.FUT", "ESH7"),
                LiveStreamBuilder.Mapping(3, 12, DbnSType.Parent, "ES.FUT", "ESM7"),
                LiveStreamBuilder.Trade(12),
                LiveStreamBuilder.Trade(11)));
            using(DatabentoLiveClient client = await StartedAsync(gateway, Schema.Trades))
            {
                List<IRecord> records = await ReadAsync(client, 5);

                Assert.AreEqual(LiveSystemCode.SubscriptionAck, ((SystemRecordDbn)records[0]).Code);
                Assert.AreEqual("ES.FUT", ((SymbolMappingRecordDbn)records[1]).STypeInSymbol);
                Assert.AreEqual("ESM7", ((TradeRecordDbn)records[3]).Symbol);
                Assert.AreEqual("ESH7", ((TradeRecordDbn)records[4]).Symbol);
            }
        }

        [TestMethod]
        public async Task ReadAll_TbboSubscribed_ReadsMbp1RecordsAsTbbo()
        {
            FakeGatewayStream gateway = Gateway();
            AnswerStart(gateway, LiveStreamBuilder.Build(3, LiveStreamBuilder.Mapping(3, 11, DbnSType.RawSymbol, "ESH7", "ESH7"), LiveStreamBuilder.Raw(RType.Mbp1, 80, 11)));
            using(DatabentoLiveClient client = await StartedAsync(gateway, Schema.Tbbo))
            {
                List<IRecord> records = await ReadAsync(client, 2);

                Assert.IsInstanceOfType(records[1], typeof(TbboRecordDbn));
                Assert.AreEqual("ESH7", records[1].Symbol);
            }
        }

        [TestMethod]
        public async Task ReadAll_Mbp1Subscribed_ReadsMbp1Records()
        {
            FakeGatewayStream gateway = Gateway();
            AnswerStart(gateway, LiveStreamBuilder.Build(3, LiveStreamBuilder.Raw(RType.Mbp1, 80, 11)));
            using(DatabentoLiveClient client = await StartedAsync(gateway, Schema.Mbp1))
            {
                List<IRecord> records = await ReadAsync(client, 1);

                Assert.IsInstanceOfType(records[0], typeof(Mbp1RecordDbn));
            }
        }

        [TestMethod]
        public async Task ReadAll_ByDefault_ConsumesHeartbeatsAndDeliversOtherSystemRecords()
        {
            FakeGatewayStream gateway = Gateway();
            AnswerStart(gateway, LiveStreamBuilder.Build(
                3,
                LiveStreamBuilder.System(3, LiveSystemCode.Heartbeat, "Heartbeat"),
                LiveStreamBuilder.System(3, LiveSystemCode.EndOfInterval, "End of interval for ohlcv-1s"),
                LiveStreamBuilder.System(3, LiveSystemCode.Heartbeat, "Heartbeat"),
                LiveStreamBuilder.Trade(11)));
            using(DatabentoLiveClient client = await StartedAsync(gateway, Schema.Trades))
            {
                List<IRecord> records = await ReadAsync(client, 2);

                Assert.AreEqual(LiveSystemCode.EndOfInterval, ((SystemRecordDbn)records[0]).Code);
                Assert.IsInstanceOfType(records[1], typeof(TradeRecordDbn));
            }
        }

        [TestMethod]
        public async Task ReadAll_DeliverHeartbeats_DeliversThem()
        {
            FakeGatewayStream gateway = Gateway();
            AnswerStart(gateway, LiveStreamBuilder.Build(3, LiveStreamBuilder.System(3, LiveSystemCode.Heartbeat, "Heartbeat"), LiveStreamBuilder.Trade(11)));
            DatabentoLiveOptions options = Options();
            options.DeliverHeartbeats = true;
            using(DatabentoLiveClient client = await StartedAsync(gateway, Schema.Trades, options))
            {
                List<IRecord> records = await ReadAsync(client, 2);

                Assert.IsTrue(((SystemRecordDbn)records[0]).IsHeartbeat);
                Assert.IsInstanceOfType(records[1], typeof(TradeRecordDbn));
            }
        }

        [TestMethod]
        public void HeartbeatTimeout_IsTheIntervalPlus5Seconds()
        {
            DatabentoLiveOptions options = Options();
            using(DatabentoLiveClient byDefault = new DatabentoLiveClient(options))
            {
                Assert.AreEqual(TimeSpan.FromSeconds(35), byDefault.SilenceTimeout);
            }

            options.HeartbeatInterval = TimeSpan.FromSeconds(5);
            using(DatabentoLiveClient set = new DatabentoLiveClient(options))
            {
                Assert.AreEqual(TimeSpan.FromSeconds(10), set.SilenceTimeout);
            }
        }

        [TestMethod]
        public async Task ReadAll_NothingReadWithinTheHeartbeatTimeout_ThrowsHeartbeatTimeoutAndCloses()
        {
            FakeGatewayStream gateway = Gateway();
            AnswerStart(gateway, LiveStreamBuilder.Build(3, LiveStreamBuilder.Trade(11)));
            using(DatabentoLiveClient client = await StartedAsync(gateway, Schema.Trades))
            {
                client.SilenceTimeout = TimeSpan.FromMilliseconds(200);
                List<IRecord> records = new List<IRecord>();

                // the token only keeps a broken watchdog from hanging the test
                using CancellationTokenSource backstop = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                DatabentoLiveException ex = await Assert.ThrowsExceptionAsync<DatabentoLiveException>(async () =>
                {
                    await foreach(IRecord record in client.ReadAllAsync(backstop.Token))
                    {
                        records.Add(record);
                    }
                });

                Assert.AreEqual(LiveFailureReason.HeartbeatTimeout, ex.Reason);
                Assert.AreEqual(1, records.Count);
                Assert.IsTrue(gateway.IsDisposed);
            }
        }

        [TestMethod]
        public async Task ReadAll_RecordsKeepComing_NoHeartbeatTimeout()
        {
            FakeGatewayStream gateway = Gateway();
            AnswerStart(gateway, LiveStreamBuilder.Build(3));
            using(DatabentoLiveClient client = await StartedAsync(gateway, Schema.Trades))
            {
                client.SilenceTimeout = TimeSpan.FromMilliseconds(300);
                int count = 0;
                using(Timer sender = new Timer(_ => gateway.Send(LiveStreamBuilder.Trade(11)), null, 0, 50))
                using(CancellationTokenSource cancel = new CancellationTokenSource(TimeSpan.FromSeconds(5)))
                {
                    await foreach(IRecord record in client.ReadAllAsync(cancel.Token))
                    {
                        // 20 records 50 ms apart take a second, over three times the timeout
                        if(++count == 20)
                        {
                            break;
                        }
                    }
                }

                Assert.AreEqual(20, count);
            }
        }

        [TestMethod]
        public async Task ReadAll_GatewayClosesTheConnection_ThrowsConnectionClosed()
        {
            FakeGatewayStream gateway = Gateway();
            AnswerStart(gateway, LiveStreamBuilder.Build(3, LiveStreamBuilder.Trade(11)), endStream: true);
            using(DatabentoLiveClient client = await StartedAsync(gateway, Schema.Trades))
            {
                List<IRecord> records = new List<IRecord>();

                DatabentoLiveException ex = await Assert.ThrowsExceptionAsync<DatabentoLiveException>(async () =>
                {
                    await foreach(IRecord record in client.ReadAllAsync())
                    {
                        records.Add(record);
                    }
                });

                Assert.AreEqual(LiveFailureReason.ConnectionClosed, ex.Reason);
                Assert.AreEqual(1, records.Count);
            }
        }

        [TestMethod]
        public async Task ReadAll_FatalErrorRecordThenClose_DeliversTheErrorThenThrowsConnectionClosedNamingIt()
        {
            FakeGatewayStream gateway = Gateway();
            AnswerStart(
                gateway,
                LiveStreamBuilder.Build(3, LiveStreamBuilder.Error(3, "Invalid start time. Must be 2026-03-01T10:40:00Z or later, or 0", LiveErrorCode.InvalidSubscription, true)),
                endStream: true);
            using(DatabentoLiveClient client = await StartedAsync(gateway, Schema.Trades))
            {
                List<IRecord> records = new List<IRecord>();

                DatabentoLiveException ex = await Assert.ThrowsExceptionAsync<DatabentoLiveException>(async () =>
                {
                    await foreach(IRecord record in client.ReadAllAsync())
                    {
                        records.Add(record);
                    }
                });

                Assert.AreEqual(LiveErrorCode.InvalidSubscription, ((ErrorRecordDbn)records.Single()).Code);
                Assert.AreEqual(LiveFailureReason.ConnectionClosed, ex.Reason);
                StringAssert.Contains(ex.Message, "Invalid start time.");
            }
        }

        [TestMethod]
        public async Task ReadAll_SchemaNotLicensed_ThrowsLicenseRequiredWithoutDeliveringTheError()
        {
            FakeGatewayStream gateway = Gateway();
            AnswerStart(gateway, LiveStreamBuilder.Build(3, LiveStreamBuilder.Trade(11), LiveStreamBuilder.Error(3, "Not authorized for mbo schema", null, true)), endStream: true);
            using(DatabentoLiveClient client = await StartedAsync(gateway, Schema.Mbo))
            {
                List<IRecord> records = new List<IRecord>();

                DatabentoLiveException ex = await Assert.ThrowsExceptionAsync<DatabentoLiveException>(async () =>
                {
                    await foreach(IRecord record in client.ReadAllAsync())
                    {
                        records.Add(record);
                    }
                });

                Assert.AreEqual(LiveFailureReason.LicenseRequired, ex.Reason);
                StringAssert.Contains(ex.Message, "Not authorized for mbo schema");
                Assert.IsInstanceOfType(records.Single(), typeof(TradeRecordDbn));
                Assert.IsTrue(gateway.IsDisposed);
            }
        }

        [TestMethod]
        public async Task ReadAll_SymbolFailedToResolve_DeliversTheErrorAndKeepsStreaming()
        {
            FakeGatewayStream gateway = Gateway();
            AnswerStart(gateway, LiveStreamBuilder.Build(
                3,
                LiveStreamBuilder.Error(3, "Failed to resolve symbol: ZZZZ9", LiveErrorCode.SymbolResolutionFailed, true),
                LiveStreamBuilder.System(3, LiveSystemCode.SubscriptionAck, "Subscription request 0 for trades data succeeded"),
                LiveStreamBuilder.Mapping(3, 11, DbnSType.RawSymbol, "ESH7", "ESH7"),
                LiveStreamBuilder.Trade(11)));
            using(DatabentoLiveClient client = await StartedAsync(gateway, Schema.Trades))
            {
                List<IRecord> records = await ReadAsync(client, 4);

                Assert.AreEqual(LiveErrorCode.SymbolResolutionFailed, ((ErrorRecordDbn)records[0]).Code);
                Assert.AreEqual("ESH7", ((TradeRecordDbn)records[3]).Symbol);
            }
        }

        [TestMethod]
        public async Task ReadAll_Canceled_ClosesTheConnection()
        {
            FakeGatewayStream gateway = Gateway();
            AnswerStart(gateway, LiveStreamBuilder.Build(3, LiveStreamBuilder.Trade(11)));
            using(DatabentoLiveClient client = await StartedAsync(gateway, Schema.Trades))
            using(CancellationTokenSource cancel = new CancellationTokenSource())
            {
                await Assert.ThrowsExceptionAsync<OperationCanceledException>(async () =>
                {
                    await foreach(IRecord record in client.ReadAllAsync(cancel.Token))
                    {
                        // the first record is read; the wait for the next is canceled
                        cancel.CancelAfter(50);
                    }
                });

                Assert.IsTrue(gateway.IsDisposed);
                await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => client.SubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ESH7" }));
            }
        }

        [TestMethod]
        public async Task ReadAll_WhileAlreadyReading_Throws()
        {
            FakeGatewayStream gateway = Gateway();
            AnswerStart(gateway, LiveStreamBuilder.Build(3, LiveStreamBuilder.Trade(11)));
            using(DatabentoLiveClient client = await StartedAsync(gateway, Schema.Trades))
            {
                await using(IAsyncEnumerator<IRecord> first = client.ReadAllAsync().GetAsyncEnumerator())
                {
                    Assert.IsTrue(await first.MoveNextAsync());

                    Assert.ThrowsException<InvalidOperationException>(() => client.ReadAllAsync());
                }
            }
        }

        [TestMethod]
        public async Task Subscribe_AfterStartWhileReading_WritesTheLineAndReadsOn()
        {
            FakeGatewayStream gateway = Gateway();
            AnswerStart(gateway, LiveStreamBuilder.Build(3, LiveStreamBuilder.Trade(11)));
            using(DatabentoLiveClient client = await StartedAsync(gateway, Schema.Trades))
            using(CancellationTokenSource cancel = new CancellationTokenSource(TimeSpan.FromSeconds(5)))
            {
                List<IRecord> records = new List<IRecord>();
                await foreach(IRecord record in client.ReadAllAsync(cancel.Token))
                {
                    records.Add(record);
                    if(records.Count == 1)
                    {
                        await client.SubscribeAsync(Schema.Tbbo, SymbolTypes.RawSymbol, new[] { "ESM7" });
                        gateway.Send(LiveStreamBuilder.Raw(RType.Mbp1, 80, 12));
                    }
                    else
                    {
                        break;
                    }
                }

                Assert.AreEqual("schema=tbbo|stype_in=raw_symbol|id=1|symbols=ESM7|snapshot=0|is_last=1", gateway.Lines.Last());
                Assert.IsInstanceOfType(records[1], typeof(TbboRecordDbn));
            }
        }

        [TestMethod]
        public async Task ReadAll_ConnectionEndsInsideARecord_ThrowsConnectionClosed()
        {
            FakeGatewayStream gateway = Gateway();
            byte[] dbnBytes = LiveStreamBuilder.Build(3, LiveStreamBuilder.Trade(11));
            AnswerStart(gateway, dbnBytes.AsSpan(0, dbnBytes.Length - 10).ToArray(), endStream: true);
            using(DatabentoLiveClient client = await StartedAsync(gateway, Schema.Trades))
            {
                DatabentoLiveException ex = await Assert.ThrowsExceptionAsync<DatabentoLiveException>(async () =>
                {
                    await foreach(IRecord record in client.ReadAllAsync())
                    {
                    }
                });

                Assert.AreEqual(LiveFailureReason.ConnectionClosed, ex.Reason);
                Assert.IsInstanceOfType(ex.InnerException, typeof(InvalidDataException));
            }
        }

        // =====================================================================
        // Zstd
        // =====================================================================

        [TestMethod]
        public async Task Connect_Zstd_AsksForIt()
        {
            FakeGatewayStream gateway = Gateway();
            DatabentoLiveOptions options = Options();
            options.Compression = DataCompression.Zstd;
            using(DatabentoLiveClient client = Client(gateway, options))
            {
                await client.ConnectAsync(Datasets.GlbxMdp3);

                Assert.AreEqual(
                    "auth=" + CramReply + "|dataset=GLBX.MDP3|encoding=dbn|ts_out=0|compression=zstd|client=DatabentoLiveClient/1.0",
                    gateway.Lines.Single());
            }
        }

        [TestMethod]
        public async Task ZstdSession_ReadsTheMetadataAndRecordsDecompressed()
        {
            FakeGatewayStream gateway = Gateway();
            byte[] sessionBytes = LiveStreamBuilder.Build(3, LiveStreamBuilder.Mapping(3, 11, DbnSType.RawSymbol, "ESH7", "ESH7"), LiveStreamBuilder.Trade(11));
            AnswerStart(gateway, Compressed(sessionBytes));
            using(DatabentoLiveClient client = await StartedAsync(gateway, Schema.Trades, ZstdOptions()))
            {
                Assert.AreEqual((byte)3, client.Metadata.Version);

                List<IRecord> records = await ReadAsync(client, 2);

                Assert.AreEqual("ESH7", ((TradeRecordDbn)records[1]).Symbol);
            }
        }

        [TestMethod]
        public async Task ZstdSession_FlushedRecordsArriveBeforeTheFrameEnds()
        {
            FakeGatewayStream gateway = Gateway();
            gateway.MaxReadBytes = 7;
            using(ZstdFrameWriter zstd = new ZstdFrameWriter())
            {
                AnswerStart(gateway, zstd.Next(LiveStreamBuilder.Build(3, LiveStreamBuilder.Mapping(3, 11, DbnSType.RawSymbol, "ESH7", "ESH7"), LiveStreamBuilder.Trade(11))));
                using(DatabentoLiveClient client = await StartedAsync(gateway, Schema.Trades, ZstdOptions()))
                using(CancellationTokenSource cancel = new CancellationTokenSource(TimeSpan.FromSeconds(5)))
                {
                    List<IRecord> records = new List<IRecord>();
                    await foreach(IRecord record in client.ReadAllAsync(cancel.Token))
                    {
                        records.Add(record);
                        if(records.Count == 2)
                        {
                            // the frame is still open: the next record comes in a later flush of it
                            gateway.Send(zstd.Next(LiveStreamBuilder.Trade(11)));
                        }
                        else if(records.Count == 3)
                        {
                            break;
                        }
                    }

                    Assert.AreEqual(3, records.Count);
                    Assert.AreEqual("ESH7", ((TradeRecordDbn)records[2]).Symbol);
                }
            }
        }

        [TestMethod]
        public async Task ZstdSession_NothingReadWithinTheHeartbeatTimeout_ThrowsHeartbeatTimeout()
        {
            FakeGatewayStream gateway = Gateway();
            using(ZstdFrameWriter zstd = new ZstdFrameWriter())
            {
                AnswerStart(gateway, zstd.Next(LiveStreamBuilder.Build(3, LiveStreamBuilder.Trade(11))));
                using(DatabentoLiveClient client = await StartedAsync(gateway, Schema.Trades, ZstdOptions()))
                using(CancellationTokenSource backstop = new CancellationTokenSource(TimeSpan.FromSeconds(5)))
                {
                    client.SilenceTimeout = TimeSpan.FromMilliseconds(200);
                    List<IRecord> records = new List<IRecord>();

                    DatabentoLiveException ex = await Assert.ThrowsExceptionAsync<DatabentoLiveException>(async () =>
                    {
                        await foreach(IRecord record in client.ReadAllAsync(backstop.Token))
                        {
                            records.Add(record);
                        }
                    });

                    Assert.AreEqual(LiveFailureReason.HeartbeatTimeout, ex.Reason);
                    Assert.AreEqual(1, records.Count);
                    Assert.IsTrue(gateway.IsDisposed);
                }
            }
        }

        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public async Task ZstdSession_GatewayCloses_ThrowsConnectionClosed(bool frameEnded)
        {
            FakeGatewayStream gateway = Gateway();
            using(ZstdFrameWriter zstd = new ZstdFrameWriter())
            {
                byte[] compressedBytes = zstd.Next(LiveStreamBuilder.Build(3, LiveStreamBuilder.Trade(11)));
                AnswerStart(gateway, frameEnded ? LiveStreamBuilder.Concat(compressedBytes, zstd.Finish()) : compressedBytes, endStream: true);
                using(DatabentoLiveClient client = await StartedAsync(gateway, Schema.Trades, ZstdOptions()))
                {
                    List<IRecord> records = new List<IRecord>();

                    DatabentoLiveException ex = await Assert.ThrowsExceptionAsync<DatabentoLiveException>(async () =>
                    {
                        await foreach(IRecord record in client.ReadAllAsync())
                        {
                            records.Add(record);
                        }
                    });

                    Assert.AreEqual(LiveFailureReason.ConnectionClosed, ex.Reason);
                    Assert.AreEqual(1, records.Count);
                }
            }
        }

        // =====================================================================
        // Dispose
        // =====================================================================

        [TestMethod]
        public async Task Dispose_ClosesTheConnectionAndRefusesFurtherCalls()
        {
            FakeGatewayStream gateway = Gateway();
            DatabentoLiveClient client = await ConnectedAsync(gateway);

            await client.DisposeAsync();

            Assert.IsTrue(gateway.IsDisposed);
            await Assert.ThrowsExceptionAsync<ObjectDisposedException>(() => client.SubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ESH7" }));
            await Assert.ThrowsExceptionAsync<ObjectDisposedException>(() => client.ConnectAsync(Datasets.GlbxMdp3));
            client.Dispose();
        }

        [TestMethod]
        public async Task Dispose_WhileReading_EndsTheRead()
        {
            FakeGatewayStream gateway = Gateway();
            AnswerStart(gateway, LiveStreamBuilder.Build(3, LiveStreamBuilder.Trade(11)));
            DatabentoLiveClient client = await StartedAsync(gateway, Schema.Trades);
            BackgroundReader reader = new BackgroundReader(client);

            // the first record is read, so the enumeration is under way and waiting for the next
            await reader.WaitForAsync(1);
            client.Dispose();

            await Assert.ThrowsExceptionAsync<ObjectDisposedException>(() => reader.Reading);
            Assert.IsTrue(gateway.IsDisposed);
        }

        [TestMethod]
        public async Task Dispose_DuringConnect_ClosesTheConnectionThatOpensLate()
        {
            FakeGatewayStream gateway = Gateway();
            TaskCompletionSource<Stream> opening = new TaskCompletionSource<Stream>();
            DatabentoLiveClient client = new DatabentoLiveClient(Options(), (host, port, cancellationToken) => opening.Task);
            Task connecting = client.ConnectAsync(Datasets.GlbxMdp3);

            client.Dispose();
            opening.SetResult(gateway);

            await Assert.ThrowsExceptionAsync<ObjectDisposedException>(() => connecting);
            Assert.IsTrue(gateway.IsDisposed);
            Assert.AreEqual(0, gateway.Lines.Count);
        }

        // =====================================================================
        // Failures of the control side
        // =====================================================================

        [TestMethod]
        public async Task Connect_GatewayUnreachable_ThrowsConnectionClosed()
        {
            using(DatabentoLiveClient client = new DatabentoLiveClient(
                Options(),
                (host, port, cancellationToken) => Task.FromException<Stream>(new SocketException((int)SocketError.ConnectionRefused))))
            {
                DatabentoLiveException ex = await Assert.ThrowsExceptionAsync<DatabentoLiveException>(() => client.ConnectAsync(Datasets.GlbxMdp3));

                Assert.AreEqual(LiveFailureReason.ConnectionClosed, ex.Reason);
                Assert.IsInstanceOfType(ex.InnerException, typeof(SocketException));
            }
        }

        [TestMethod]
        public async Task Connect_NoConnectionWithinTheConnectTimeout_ThrowsTimeout()
        {
            DatabentoLiveOptions options = Options();
            options.ConnectTimeout = TimeSpan.FromMilliseconds(100);
            using(DatabentoLiveClient client = new DatabentoLiveClient(options, async (host, port, cancellationToken) =>
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
                return null;
            }))
            {
                await Assert.ThrowsExceptionAsync<TimeoutException>(() => client.ConnectAsync(Datasets.GlbxMdp3));
            }
        }

        [TestMethod]
        public async Task Connect_ErrorInsteadOfTheChallenge_ThrowsGatewayErrorWithItsText()
        {
            FakeGatewayStream gateway = new FakeGatewayStream();
            gateway.SendLine("lsg_version=0.9.4");
            gateway.SendLine("error=Gateway is restarting");
            using(DatabentoLiveClient client = Client(gateway))
            {
                DatabentoLiveException ex = await Assert.ThrowsExceptionAsync<DatabentoLiveException>(() => client.ConnectAsync(Datasets.GlbxMdp3));

                Assert.AreEqual(LiveFailureReason.GatewayError, ex.Reason);
                StringAssert.Contains(ex.Message, "Gateway is restarting");
            }
        }

        [TestMethod]
        public async Task Options_ChangedAfterConstruction_DoNotChangeTheSession()
        {
            FakeGatewayStream gateway = Gateway();
            DatabentoLiveOptions options = Options();
            using(DatabentoLiveClient client = Client(gateway, options))
            {
                options.UserAgent = "Other|injected=1";
                options.HeartbeatInterval = TimeSpan.FromSeconds(600);

                await client.ConnectAsync(Datasets.GlbxMdp3);

                Assert.AreEqual(
                    "auth=" + CramReply + "|dataset=GLBX.MDP3|encoding=dbn|ts_out=0|compression=none|client=DatabentoLiveClient/1.0",
                    gateway.Lines.Single());
                Assert.AreEqual(TimeSpan.FromSeconds(35), client.SilenceTimeout);
            }
        }

        [TestMethod]
        public async Task Subscribe_StartBeyondWhatNanosecondsHold_Throws()
        {
            FakeGatewayStream gateway = Gateway();
            using(DatabentoLiveClient client = await ConnectedAsync(gateway))
            {
                await Assert.ThrowsExceptionAsync<ArgumentOutOfRangeException>(
                    () => client.SubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ESH7" }, new DateTimeOffset(2263, 1, 1, 0, 0, 0, TimeSpan.Zero)));
            }
        }

        [TestMethod]
        public async Task Subscribe_AlreadyCanceled_ThrowsAndKeepsTheSession()
        {
            FakeGatewayStream gateway = Gateway();
            using(DatabentoLiveClient client = await ConnectedAsync(gateway))
            {
                await Assert.ThrowsExceptionAsync<OperationCanceledException>(
                    () => client.SubscribeAsync(Schema.Tbbo, SymbolTypes.RawSymbol, new[] { "ESH7" }, null, new CancellationToken(true)));

                // nothing was sent, so mbp-1 is still free to subscribe
                await client.SubscribeAsync(Schema.Mbp1, SymbolTypes.RawSymbol, new[] { "ESH7" });
                Assert.IsFalse(gateway.IsDisposed);
            }
        }

        [TestMethod]
        public async Task Subscribe_CanceledBetweenChunks_ClosesTheSession()
        {
            FakeGatewayStream gateway = Gateway();
            using(CancellationTokenSource cancel = new CancellationTokenSource())
            using(DatabentoLiveClient client = await ConnectedAsync(gateway))
            {
                Action<string> handleLine = gateway.OnLine;
                gateway.OnLine = line =>
                {
                    handleLine?.Invoke(line);
                    if(line.StartsWith("schema=", StringComparison.Ordinal))
                    {
                        cancel.Cancel();
                    }
                };
                string[] symbols = Enumerable.Range(0, 501).Select(i => "S" + i).ToArray();

                OperationCanceledException ex = await Assert.ThrowsExceptionAsync<OperationCanceledException>(
                    () => client.SubscribeAsync(Schema.Tbbo, SymbolTypes.RawSymbol, symbols, null, cancel.Token));

                StringAssert.Contains(ex.Message, "closed the session");

                // half a subscription went out, so the session cannot be trusted: it is closed rather than left to take another one
                Assert.IsTrue(gateway.IsDisposed);
                await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => client.SubscribeAsync(Schema.Mbp1, SymbolTypes.RawSymbol, new[] { "ESH7" }));
            }
        }

        [TestMethod]
        public async Task Subscribe_ConnectionReset_ThrowsConnectionClosedAndClosesTheSession()
        {
            FakeGatewayStream gateway = Gateway();
            using(DatabentoLiveClient client = await ConnectedAsync(gateway))
            {
                gateway.FailWrites = true;

                DatabentoLiveException ex = await Assert.ThrowsExceptionAsync<DatabentoLiveException>(
                    () => client.SubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ESH7" }));

                Assert.AreEqual(LiveFailureReason.ConnectionClosed, ex.Reason);
                Assert.IsTrue(gateway.IsDisposed);
                await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => client.SubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ESH7" }));
            }
        }

        [TestMethod]
        public async Task Start_ConnectionReset_ThrowsConnectionClosedAndClosesTheSession()
        {
            FakeGatewayStream gateway = Gateway();
            using(DatabentoLiveClient client = await ConnectedAsync(gateway))
            {
                gateway.FailWrites = true;

                DatabentoLiveException ex = await Assert.ThrowsExceptionAsync<DatabentoLiveException>(() => client.StartAsync());

                Assert.AreEqual(LiveFailureReason.ConnectionClosed, ex.Reason);
                Assert.ThrowsException<InvalidOperationException>(() => client.ReadAllAsync());
                await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => client.StartAsync());
            }
        }

        [TestMethod]
        public async Task Start_GatewayClosesBeforeTheMetadataEnds_ThrowsConnectionClosed()
        {
            FakeGatewayStream gateway = Gateway();
            byte[] metadataBytes = LiveStreamBuilder.Build(3);
            AnswerStart(gateway, metadataBytes.AsSpan(0, metadataBytes.Length / 2).ToArray(), endStream: true);
            using(DatabentoLiveClient client = await ConnectedAsync(gateway))
            {
                DatabentoLiveException ex = await Assert.ThrowsExceptionAsync<DatabentoLiveException>(() => client.StartAsync());

                Assert.AreEqual(LiveFailureReason.ConnectionClosed, ex.Reason);
                Assert.IsTrue(gateway.IsDisposed);
            }
        }

        [TestMethod]
        public async Task Subscribe_WhileAReadIsPending_TheReadGetsTheNewSchemasRecords()
        {
            FakeGatewayStream gateway = Gateway();
            AnswerStart(gateway, LiveStreamBuilder.Build(3, LiveStreamBuilder.Trade(11)));
            using(DatabentoLiveClient client = await StartedAsync(gateway, Schema.Trades))
            {
                BackgroundReader reader = new BackgroundReader(client);
                await reader.WaitForAsync(1);

                await client.SubscribeAsync(Schema.Tbbo, SymbolTypes.RawSymbol, new[] { "ESM7" });
                gateway.Send(LiveStreamBuilder.Raw(RType.Mbp1, 80, 12));

                List<IRecord> records = await reader.WaitForAsync(2);
                Assert.AreEqual("schema=tbbo|stype_in=raw_symbol|id=1|symbols=ESM7|snapshot=0|is_last=1", gateway.Lines.Last());
                Assert.IsInstanceOfType(records[1], typeof(TbboRecordDbn));
            }
        }

        [TestMethod]
        public async Task ReadAll_SessionClosedByAFailedWrite_ThrowsConnectionClosed()
        {
            FakeGatewayStream gateway = Gateway();
            AnswerStart(gateway, LiveStreamBuilder.Build(3, LiveStreamBuilder.Trade(11)));
            using(DatabentoLiveClient client = await StartedAsync(gateway, Schema.Trades))
            {
                BackgroundReader reader = new BackgroundReader(client);
                await reader.WaitForAsync(1);
                gateway.FailWrites = true;

                await Assert.ThrowsExceptionAsync<DatabentoLiveException>(() => client.SubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ESM7" }));

                DatabentoLiveException ex = await Assert.ThrowsExceptionAsync<DatabentoLiveException>(() => reader.Reading);
                Assert.AreEqual(LiveFailureReason.ConnectionClosed, ex.Reason);
            }
        }

        // =====================================================================
        // Concurrent calls
        // =====================================================================

        [TestMethod]
        public async Task Subscribe_ManyAtOnce_SendsOneRequestAtATimeWithItsOwnId()
        {
            FakeGatewayStream gateway = Gateway();
            using(DatabentoLiveClient client = await ConnectedAsync(gateway))
            {
                TaskCompletionSource firstWrite = HoldFirstWrite(gateway);

                // each subscription takes two requests, which must reach the gateway together
                Task[] subscribing = Enumerable.Range(0, 20)
                    .Select(n => Task.Run(() => client.SubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, Enumerable.Range(0, 501).Select(i => "S" + n + "_" + i).ToArray())))
                    .ToArray();
                await Task.Delay(100);
                firstWrite.SetResult();
                await Task.WhenAll(subscribing);

                Assert.AreEqual(1, gateway.MaxWritesInFlight, "Two requests were written at once.");
                string[] lines = gateway.Lines.Where(line => line.StartsWith("schema=", StringComparison.Ordinal)).ToArray();
                Assert.AreEqual(40, lines.Length);
                for(int i = 0; i < lines.Length; i += 2)
                {
                    StringAssert.Contains(lines[i], "|id=" + (i / 2) + "|");
                    StringAssert.EndsWith(lines[i], "|is_last=0");
                    StringAssert.Contains(lines[i + 1], "|id=" + (i / 2) + "|");
                    StringAssert.EndsWith(lines[i + 1], "|is_last=1");
                }
            }
        }

        [TestMethod]
        public async Task Start_TwiceAtOnce_SendsOneStartAndRefusesTheOther()
        {
            FakeGatewayStream gateway = Gateway();
            AnswerStart(gateway, LiveStreamBuilder.Build(3));
            using(DatabentoLiveClient client = await ConnectedAsync(gateway))
            {
                TaskCompletionSource firstWrite = HoldFirstWrite(gateway);

                Task<DbnMetadata> first = client.StartAsync();
                Task<DbnMetadata> second = client.StartAsync();
                await Task.Delay(100);
                firstWrite.SetResult();

                Assert.AreEqual((byte)3, (await first).Version);
                await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => second);
                Assert.AreEqual(1, gateway.Lines.Count(line => line == "start_session"));
            }
        }

        [TestMethod]
        public async Task Subscribe_CanceledWhileWaitingForAnotherToSend_SendsNothingAndKeepsTheSession()
        {
            FakeGatewayStream gateway = Gateway();
            using(CancellationTokenSource cancel = new CancellationTokenSource())
            using(DatabentoLiveClient client = await ConnectedAsync(gateway))
            {
                TaskCompletionSource firstWrite = HoldFirstWrite(gateway);
                Task sending = client.SubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ESH7" });
                Task waiting = client.SubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ESM7" }, null, cancel.Token);
                await Task.Delay(50);

                cancel.Cancel();

                await Assert.ThrowsExceptionAsync<OperationCanceledException>(() => waiting);
                firstWrite.SetResult();
                await sending;
                await client.SubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ESU7" });
                Assert.IsFalse(gateway.IsDisposed);
                Assert.IsFalse(gateway.Lines.Any(line => line.Contains("ESM7", StringComparison.Ordinal)));
                Assert.IsTrue(gateway.Lines.Last().Contains("|id=1|symbols=ESU7|", StringComparison.Ordinal));
            }
        }

        [TestMethod]
        public async Task Dispose_WithASubscribeWaitingToSend_FailsItWithoutSending()
        {
            FakeGatewayStream gateway = Gateway();
            DatabentoLiveClient client = await ConnectedAsync(gateway);
            TaskCompletionSource firstWrite = HoldFirstWrite(gateway);
            Task sending = client.SubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ESH7" });
            Task waiting = client.SubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ESM7" });
            await Task.Delay(50);

            client.Dispose();
            firstWrite.SetResult();

            await Assert.ThrowsExceptionAsync<ObjectDisposedException>(() => sending);
            await Assert.ThrowsExceptionAsync<ObjectDisposedException>(() => waiting);
            Assert.IsFalse(gateway.Lines.Any(line => line.Contains("ESM7", StringComparison.Ordinal)));
        }

        // =====================================================================
        // Unsubscribing and the active subscriptions
        // =====================================================================

        [TestMethod]
        public async Task Subscribe_ReturnsTheIdItSends()
        {
            FakeGatewayStream gateway = Gateway();
            using(DatabentoLiveClient client = await ConnectedAsync(gateway))
            {
                Assert.AreEqual(0, await client.SubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ESH7" }));
                Assert.AreEqual(1, await client.SubscribeWithSnapshotAsync(Schema.Mbo, SymbolTypes.RawSymbol, new[] { "ESH7" }));
                Assert.AreEqual(2, client.Subscribe(Schema.Trades, SymbolTypes.RawSymbol, new[] { "NQH7" }));
                Assert.AreEqual(3, client.SubscribeWithSnapshot(Schema.Mbo, SymbolTypes.RawSymbol, new[] { "NQH7" }));

                for(int i = 0; i < 4; ++i)
                {
                    StringAssert.Contains(gateway.Lines[i + 1], "|id=" + i + "|");
                }
            }
        }

        [TestMethod]
        public async Task Unsubscribe_SomeOfASubscriptionsSymbols_WritesOneLineAndKeepsTheOthers()
        {
            FakeGatewayStream gateway = Gateway();
            using(DatabentoLiveClient client = await ConnectedAsync(gateway))
            {
                await client.SubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ESH7", "NQH7", "CLH7" });
                await client.SubscribeAsync(Schema.Bbo1Sec, SymbolTypes.RawSymbol, new[] { "NQH7" });

                await client.UnsubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "NQH7", "NQH7" });

                Assert.AreEqual("unsubscribe|schema=trades|stype_in=raw_symbol|symbols=NQH7|is_last=1", gateway.Lines.Last());
                CollectionAssert.AreEqual(new[] { "ESH7", "CLH7" }, client.ActiveSubscriptions[0].Symbols.ToArray());
                CollectionAssert.AreEqual(new[] { "NQH7" }, client.ActiveSubscriptions[1].Symbols.ToArray());
            }
        }

        [TestMethod]
        public async Task Unsubscribe_EverySymbolOfASubscription_RemovesItAndTheyCanBeSubscribedAgain()
        {
            FakeGatewayStream gateway = Gateway();
            using(DatabentoLiveClient client = await ConnectedAsync(gateway))
            {
                await client.SubscribeAsync(Schema.Trades, SymbolTypes.Parent, new[] { "ES.FUT" });

                client.Unsubscribe(Schema.Trades, SymbolTypes.Parent, new[] { "ES.FUT" });

                Assert.AreEqual("unsubscribe|schema=trades|stype_in=parent|symbols=ES.FUT|is_last=1", gateway.Lines.Last());
                Assert.AreEqual(0, client.ActiveSubscriptions.Count);
                Assert.AreEqual(1, await client.SubscribeAsync(Schema.Trades, SymbolTypes.Parent, new[] { "ES.FUT" }));
                Assert.AreEqual(1, client.ActiveSubscriptions.Single().Id);
            }
        }

        [TestMethod]
        public async Task Unsubscribe_ManySymbolsOfSeveralSubscriptions_ChunksThemBy500WithIsLastOnTheLastChunk()
        {
            FakeGatewayStream gateway = Gateway();
            using(DatabentoLiveClient client = await ConnectedAsync(gateway))
            {
                string[] symbols = Enumerable.Range(0, 1001).Select(i => "S" + i).ToArray();
                await client.SubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, symbols.Take(700).ToArray());
                await client.SubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, symbols.Skip(700).ToArray());

                await client.UnsubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, symbols);

                string[] lines = gateway.Lines.Where(line => line.StartsWith("unsubscribe|", StringComparison.Ordinal)).ToArray();
                Assert.AreEqual(3, lines.Length);
                CollectionAssert.AreEqual(new[] { "0", "0", "1" }, lines.Select(line => line.Split("|is_last=")[1]).ToArray());
                CollectionAssert.AreEqual(symbols, lines.SelectMany(line => line.Split("|symbols=")[1].Split('|')[0].Split(',')).ToArray());
                Assert.AreEqual(0, client.ActiveSubscriptions.Count);
            }
        }

        [TestMethod]
        public async Task Unsubscribe_AllSymbols_RemovesEverySubscriptionOfTheSchemaOnly()
        {
            FakeGatewayStream gateway = Gateway();
            using(DatabentoLiveClient client = await ConnectedAsync(gateway))
            {
                await client.SubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ESH7" });
                await client.SubscribeAsync(Schema.Trades, SymbolTypes.Parent, new[] { "NQ.FUT" });
                await client.SubscribeAsync(Schema.Bbo1Sec, SymbolTypes.RawSymbol, new[] { "ESH7" });

                await client.UnsubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ALL_SYMBOLS" });

                Assert.AreEqual("unsubscribe|schema=trades|stype_in=raw_symbol|symbols=ALL_SYMBOLS|is_last=1", gateway.Lines.Last());
                Assert.AreEqual(Schema.Bbo1Sec, client.ActiveSubscriptions.Single().Schema);
            }
        }

        [TestMethod]
        public async Task Unsubscribe_NotSubscribed_ThrowsWithoutSendingOrRemovingAnything()
        {
            FakeGatewayStream gateway = Gateway();
            using(DatabentoLiveClient client = await ConnectedAsync(gateway))
            {
                await client.SubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ESH7" });
                await client.SubscribeAsync(Schema.Trades, SymbolTypes.Parent, new[] { "NQ.FUT" });
                int sentLines = gateway.Lines.Count;

                InvalidOperationException thrown = await Assert.ThrowsExceptionAsync<InvalidOperationException>(
                    () => client.UnsubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ESH7", "NQH7" }));
                StringAssert.Contains(thrown.Message, "NQH7");
                await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => client.UnsubscribeAsync(Schema.Bbo1Sec, SymbolTypes.RawSymbol, new[] { "ESH7" }));
                await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => client.UnsubscribeAsync(Schema.Bbo1Sec, SymbolTypes.RawSymbol, new[] { "ALL_SYMBOLS" }));

                Assert.AreEqual(sentLines, gateway.Lines.Count);
                Assert.AreEqual(2, client.ActiveSubscriptions.Count);
            }
        }

        [TestMethod]
        public async Task Unsubscribe_ArgumentsTheGatewayCannotTake_ThrowsWithoutSending()
        {
            FakeGatewayStream gateway = Gateway();
            using(DatabentoLiveClient client = await ConnectedAsync(gateway))
            {
                await client.SubscribeAsync(Schema.Trades, SymbolTypes.Continuous, new[] { "ES.c.0" });
                int sentLines = gateway.Lines.Count;

                ArgumentException thrown = await Assert.ThrowsExceptionAsync<ArgumentException>(
                    () => client.UnsubscribeAsync(Schema.Trades, SymbolTypes.Continuous, new[] { "ES.c.0" }));
                Assert.AreEqual("stypeIn", thrown.ParamName);
                await Assert.ThrowsExceptionAsync<ArgumentException>(() => client.UnsubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, Array.Empty<string>()));
                await Assert.ThrowsExceptionAsync<ArgumentNullException>(() => client.UnsubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, null));
                await Assert.ThrowsExceptionAsync<ArgumentException>(() => client.UnsubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ESH7,NQH7" }));
                await Assert.ThrowsExceptionAsync<ArgumentException>(() => client.UnsubscribeAsync("trades|x", SymbolTypes.RawSymbol, new[] { "ESH7" }));
                await Assert.ThrowsExceptionAsync<ArgumentException>(() => client.UnsubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ALL_SYMBOLS", "ESH7" }));

                Assert.AreEqual(sentLines, gateway.Lines.Count);
            }
        }

        [TestMethod]
        public async Task Unsubscribe_BeforeConnect_Throws()
        {
            using(DatabentoLiveClient client = Client(Gateway()))
            {
                await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => client.UnsubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ESH7" }));
            }
        }

        [DataTestMethod]
        [DataRow(SymbolTypes.RawSymbol, "ESH7")]
        [DataRow(SymbolTypes.InstrumentId, "11")]
        public async Task Unsubscribe_ContinuousByWhatItResolvedTo_RemovesItOnceItsMappingWasRead(string stypeIn, string symbol)
        {
            FakeGatewayStream gateway = Gateway();
            AnswerStart(gateway, LiveStreamBuilder.Build(3, LiveStreamBuilder.Mapping(3, 11, DbnSType.Continuous, "ES.c.0", "ESH7")));
            using(DatabentoLiveClient client = await ConnectedAsync(gateway))
            {
                await client.SubscribeAsync(Schema.Trades, SymbolTypes.Continuous, new[] { "ES.c.0", "NQ.c.0" });
                await client.StartAsync();
                await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => client.UnsubscribeAsync(Schema.Trades, stypeIn, new[] { symbol }));

                await ReadAsync(client, 1);
                await client.UnsubscribeAsync(Schema.Trades, stypeIn, new[] { symbol });

                Assert.AreEqual("unsubscribe|schema=trades|stype_in=" + stypeIn + "|symbols=" + symbol + "|is_last=1", gateway.Lines.Last());
                CollectionAssert.AreEqual(new[] { "NQ.c.0" }, client.ActiveSubscriptions.Single().Symbols.ToArray());
            }
        }

        [TestMethod]
        public async Task Unsubscribe_AContractOfAParent_Throws()
        {
            FakeGatewayStream gateway = Gateway();
            AnswerStart(gateway, LiveStreamBuilder.Build(3, LiveStreamBuilder.Mapping(3, 11, DbnSType.Parent, "ES.FUT", "ESH7")));
            using(DatabentoLiveClient client = await ConnectedAsync(gateway))
            {
                await client.SubscribeAsync(Schema.Trades, SymbolTypes.Parent, new[] { "ES.FUT" });
                await client.StartAsync();
                await ReadAsync(client, 1);

                await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => client.UnsubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ESH7" }));

                Assert.AreEqual(1, client.ActiveSubscriptions.Count);
            }
        }

        [TestMethod]
        public async Task Unsubscribe_Tbbo_Mbp1StaysRefusedInTheSession()
        {
            FakeGatewayStream gateway = Gateway();
            AnswerStart(gateway, LiveStreamBuilder.Build(3));
            using(DatabentoLiveClient client = await StartedAsync(gateway, Schema.Tbbo))
            {
                await client.UnsubscribeAsync(Schema.Tbbo, SymbolTypes.RawSymbol, new[] { "ESH7" });

                await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => client.SubscribeAsync(Schema.Mbp1, SymbolTypes.RawSymbol, new[] { "ESH7" }));
                await client.SubscribeAsync(Schema.Tbbo, SymbolTypes.RawSymbol, new[] { "ESH7" });
            }
        }

        [TestMethod]
        public async Task Unsubscribe_ConnectionReset_ThrowsAndKeepsTheSubscription()
        {
            FakeGatewayStream gateway = Gateway();
            using(DatabentoLiveClient client = await ConnectedAsync(gateway))
            {
                await client.SubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ESH7" });
                gateway.FailWrites = true;

                DatabentoLiveException thrown = await Assert.ThrowsExceptionAsync<DatabentoLiveException>(
                    () => client.UnsubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ESH7" }));

                Assert.AreEqual(LiveFailureReason.ConnectionClosed, thrown.Reason);
                Assert.AreEqual(1, client.ActiveSubscriptions.Count);
            }
        }

        [TestMethod]
        public async Task Unsubscribe_CanceledBetweenChunks_ClosesTheSessionAndKeepsTheSubscription()
        {
            FakeGatewayStream gateway = Gateway();
            using(DatabentoLiveClient client = await ConnectedAsync(gateway))
            using(CancellationTokenSource cancel = new CancellationTokenSource())
            {
                string[] symbols = Enumerable.Range(0, 501).Select(i => "S" + i).ToArray();
                await client.SubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, symbols);
                gateway.OnLine = line => cancel.Cancel();

                await Assert.ThrowsExceptionAsync<OperationCanceledException>(() => client.UnsubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, symbols, cancel.Token));

                Assert.IsTrue(gateway.IsDisposed);
                Assert.AreEqual(501, client.ActiveSubscriptions.Single().Symbols.Count);
            }
        }

        [TestMethod]
        public async Task Unsubscribe_WhileASubscribeIsSending_WaitsForIt()
        {
            FakeGatewayStream gateway = Gateway();
            using(DatabentoLiveClient client = await ConnectedAsync(gateway))
            {
                TaskCompletionSource release = HoldFirstWrite(gateway);
                Task subscribing = client.SubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ESH7" });
                Task unsubscribing = client.UnsubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ESH7" });
                Assert.IsFalse(unsubscribing.IsCompleted);

                release.SetResult();
                await Task.WhenAll(subscribing, unsubscribing);

                Assert.AreEqual(1, gateway.MaxWritesInFlight);
                StringAssert.StartsWith(gateway.Lines.Last(), "unsubscribe|");
                Assert.AreEqual(0, client.ActiveSubscriptions.Count);
            }
        }

        [TestMethod]
        public async Task ActiveSubscriptions_TellWhatWasAskedAndDoNotChange()
        {
            DateTimeOffset start = LiveStreamBuilder.SessionStart;
            using(DatabentoLiveClient client = Client(Gateway()))
            {
                Assert.AreEqual(0, client.ActiveSubscriptions.Count);
                await client.ConnectAsync(Datasets.GlbxMdp3);
                await client.SubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ESH7", "NQH7" }, start);
                await client.SubscribeWithSnapshotAsync(Schema.Mbo, SymbolTypes.Parent, new[] { "ES.FUT" });
                IReadOnlyList<LiveSubscriptionInfo> before = client.ActiveSubscriptions;

                await client.UnsubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ESH7" });

                Assert.AreEqual(2, before.Count);
                Assert.AreEqual(0, before[0].Id);
                Assert.AreEqual(Schema.Trades, before[0].Schema);
                Assert.AreEqual(SymbolTypes.RawSymbol, before[0].STypeIn);
                CollectionAssert.AreEqual(new[] { "ESH7", "NQH7" }, before[0].Symbols.ToArray());
                Assert.AreEqual(start, before[0].Start);
                Assert.IsFalse(before[0].IsMadeWithSnapshot);
                Assert.AreEqual(1, before[1].Id);
                Assert.IsNull(before[1].Start);
                Assert.IsTrue(before[1].IsMadeWithSnapshot);
                Assert.IsFalse(before is LiveSubscriptionInfo[] || before[0].Symbols is string[], "a caller cannot write to the client's lists");
                CollectionAssert.AreEqual(new[] { "NQH7" }, client.ActiveSubscriptions[0].Symbols.ToArray());
            }
        }

        // =====================================================================
        // Helpers
        // =====================================================================

        private static DatabentoLiveOptions Options()
        {
            return new DatabentoLiveOptions { ApiKey = ApiKey };
        }

        private static DatabentoLiveOptions ZstdOptions()
        {
            DatabentoLiveOptions options = Options();
            options.Compression = DataCompression.Zstd;
            return options;
        }

        /// <summary>
        /// The bytes as one whole zstd frame.
        /// </summary>
        private static byte[] Compressed(byte[] plainBytes)
        {
            using(ZstdFrameWriter zstd = new ZstdFrameWriter())
            {
                return LiveStreamBuilder.Concat(zstd.Next(plainBytes), zstd.Finish());
            }
        }

        /// <summary>
        /// A gateway that greets, challenges with <see cref="Challenge"/> and answers the auth line with <paramref name="authReply"/>.
        /// </summary>
        private static FakeGatewayStream Gateway(string authReply = Accepted)
        {
            FakeGatewayStream gateway = new FakeGatewayStream();
            gateway.Handshake(Challenge, authReply);
            return gateway;
        }

        /// <summary>
        /// Has the gateway answer <c>start_session</c> with the stream's bytes, then end its side if <paramref name="endStream"/> is set.
        /// </summary>
        private static void AnswerStart(FakeGatewayStream gateway, byte[] dbnBytes, bool endStream = false)
        {
            Action<string> handleLine = gateway.OnLine;
            gateway.OnLine = line =>
            {
                handleLine?.Invoke(line);
                if(line == "start_session")
                {
                    gateway.Send(dbnBytes);
                    if(endStream)
                    {
                        gateway.End();
                    }
                }
            };
        }

        /// <summary>
        /// Holds the client's next write open until the returned source is set, so the test can call the client again while a send is in progress; later writes go straight through.
        /// </summary>
        private static TaskCompletionSource HoldFirstWrite(FakeGatewayStream gateway)
        {
            TaskCompletionSource release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            int writes = 0;
            gateway.BeforeWrite = text => Interlocked.Increment(ref writes) == 1 ? release.Task : Task.CompletedTask;
            return release;
        }

        private static DatabentoLiveClient Client(FakeGatewayStream gateway, DatabentoLiveOptions options = null)
        {
            return new DatabentoLiveClient(options ?? Options(), (host, port, cancellationToken) => Task.FromResult<Stream>(gateway));
        }

        private static async Task<DatabentoLiveClient> ConnectedAsync(FakeGatewayStream gateway, DatabentoLiveOptions options = null)
        {
            DatabentoLiveClient client = Client(gateway, options);
            await client.ConnectAsync(Datasets.GlbxMdp3);
            return client;
        }

        private static async Task<DatabentoLiveClient> StartedAsync(FakeGatewayStream gateway, string schema, DatabentoLiveOptions options = null)
        {
            DatabentoLiveClient client = await ConnectedAsync(gateway, options);
            await client.SubscribeAsync(schema, SymbolTypes.RawSymbol, new[] { "ESH7" });
            await client.StartAsync();
            return client;
        }

        /// <summary>
        /// Reads a session's records on another task, so the test can act while a read is pending; fails the read after 10 seconds so a broken test cannot hang.
        /// </summary>
        private sealed class BackgroundReader
        {
            private readonly List<IRecord> records = new List<IRecord>();

            public BackgroundReader(DatabentoLiveClient client)
            {
                this.Reading = Task.Run(async () =>
                {
                    using(CancellationTokenSource backstop = new CancellationTokenSource(TimeSpan.FromSeconds(10)))
                    {
                        await foreach(IRecord record in client.ReadAllAsync(backstop.Token))
                        {
                            lock(this.records)
                            {
                                this.records.Add(record);
                            }
                        }
                    }
                });
            }

            public Task Reading { get; }

            /// <summary>
            /// Waits until the given number of records were read, failing the test if they do not come within 5 seconds.
            /// </summary>
            public async Task<List<IRecord>> WaitForAsync(int count)
            {
                DateTime deadline = DateTime.UtcNow.AddSeconds(5);
                while(DateTime.UtcNow < deadline)
                {
                    lock(this.records)
                    {
                        if(this.records.Count >= count)
                        {
                            return this.records.ToList();
                        }
                    }

                    if(this.Reading.IsCompleted)
                    {
                        await this.Reading;
                    }

                    await Task.Delay(5);
                }

                Assert.Fail("Expected " + count + " records within 5 seconds.");
                return null;
            }
        }

        /// <summary>
        /// Reads the given number of records, failing the test if they do not come within 5 seconds.
        /// </summary>
        private static async Task<List<IRecord>> ReadAsync(DatabentoLiveClient client, int count)
        {
            List<IRecord> records = new List<IRecord>();
            using(CancellationTokenSource cancel = new CancellationTokenSource(TimeSpan.FromSeconds(5)))
            {
                await foreach(IRecord record in client.ReadAllAsync(cancel.Token))
                {
                    records.Add(record);
                    if(records.Count == count)
                    {
                        break;
                    }
                }
            }

            Assert.AreEqual(count, records.Count);
            return records;
        }
    }
}
