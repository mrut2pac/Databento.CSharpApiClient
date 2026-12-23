// Ignore Spelling: Databento Mbo Mbp Bbo Tbbo Tcbbo Cmbp Json Cbbo Ohlcv

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using Databento.CSharpApiClient.DataModel;
using Databento.CSharpApiClient.DataModel.Batch;
using Databento.CSharpApiClient.DataModel.Json;
using Databento.CSharpApiClient.DataModel.Metadata;
using Databento.CSharpApiClient.DataModel.Symbology;
using Databento.CSharpApiClient.Exceptions;
using Databento.CSharpApiClient.Transport;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using Moq;

namespace Databento.CSharpApiClient.UnitTests
{
    /// <summary>
    /// Unit tests for <see cref="DatabentoHistoricalJsonClient"/>: JSON deserialization, path construction, and no-data (empty-array) behavior for every supported schema and metadata endpoint.
    /// Each test uses a mock <see cref="IHttpTransport"/> so no network calls are made.
    /// </summary>
    [TestClass]
    public class DatabentoHistoricalJsonClientTests
    {
        private const string AnyDataset = "XNAS.ITCH";
        private const string AnySymbol = "SPY";
        private const string AnyApiKey = "test-api-key-0000";

        private static readonly DateTimeOffset AnyStart = new DateTimeOffset(2022, 5, 16, 13, 30, 0, TimeSpan.Zero);
        private static readonly DateTimeOffset AnyEnd   = new DateTimeOffset(2022, 5, 16, 14, 30, 0, TimeSpan.Zero);

        private static readonly DateTimeOffset BatchStart = new DateTimeOffset(2022, 5, 16, 13, 30, 0, TimeSpan.Zero);
        private static readonly DateTimeOffset BatchEnd = new DateTimeOffset(2022, 5, 16, 13, 31, 0, TimeSpan.Zero);

        // the fields SubmitBatchJobAsync sent before it took the split options
        private static readonly string[] BeforeSplitOptions =
        {
            "dataset", "symbols", "schema", "start", "end", "encoding", "compression", "pretty_px", "pretty_ts", "map_symbols",
        };

        // a batch.submit_job response, in the layout of a live batch.get_job_details response
        private const string SubmittedJobJson = "{\"id\":\"XNAS-20261123-ABCDEFGHIJ\",\"user_id\":\"USER\",\"bill_id\":null,\"cost_usd\":2.5e-6,"
            + "\"dataset\":\"XNAS.ITCH\",\"symbols\":\"SPY,QQQ\",\"stype_in\":\"raw_symbol\",\"stype_out\":\"instrument_id\","
            + "\"schema\":\"trades\",\"start\":\"2022-05-16T13:30:00.000000000Z\",\"end\":\"2022-05-16T13:31:00.000000000Z\","
            + "\"limit\":null,\"encoding\":\"json\",\"compression\":\"none\",\"pretty_px\":false,\"pretty_ts\":false,\"map_symbols\":true,"
            + "\"split_symbols\":true,\"split_duration\":\"week\",\"split_size\":2000000000,\"packaging\":null,\"delivery\":\"download\","
            + "\"record_count\":null,\"billed_size\":null,\"actual_size\":null,\"package_size\":null,\"state\":\"received\","
            + "\"ts_received\":\"2026-11-23T10:00:00.000000000Z\",\"ts_queued\":null,\"ts_process_start\":null,\"ts_process_done\":null,"
            + "\"ts_expiration\":null,\"progress\":null}";

        // =====================================================================
        // Helpers
        // =====================================================================

        private static DatabentoHistoricalJsonClient BuildClient(string jsonLinesResponse)
        {
            Mock<IHttpTransport> transport = new Mock<IHttpTransport>(MockBehavior.Strict);
            transport
                .Setup(t => t.SendAsync(It.IsAny<HttpRequestMessage>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(() => new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(jsonLinesResponse, Encoding.UTF8, "application/json"),
                });
            transport.Setup(t => t.Dispose());

            return new DatabentoHistoricalJsonClient(new DatabentoHistoricalOptions { ApiKey = AnyApiKey }, transport.Object);
        }

        private static DatabentoHistoricalJsonClient BuildClientWithStatusCode(HttpStatusCode status, string body)
        {
            Mock<IHttpTransport> transport = new Mock<IHttpTransport>(MockBehavior.Strict);
            transport
                .Setup(t => t.SendAsync(It.IsAny<HttpRequestMessage>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(() => new HttpResponseMessage(status)
                {
                    Content = new StringContent(body, Encoding.UTF8, "application/json"),
                });
            transport.Setup(t => t.Dispose());

            return new DatabentoHistoricalJsonClient(new DatabentoHistoricalOptions { ApiKey = AnyApiKey }, transport.Object);
        }

        private static DatabentoHistoricalJsonClient BuildClientCapturingRequest(out List<HttpRequestMessage> captured)
            => BuildClientCapturingRequest(string.Empty, out captured);

        private static DatabentoHistoricalJsonClient BuildClientCapturingRequest(string responseBody, out List<HttpRequestMessage> captured)
        {
            List<HttpRequestMessage> requests = new List<HttpRequestMessage>();
            captured = requests;

            Mock<IHttpTransport> transport = new Mock<IHttpTransport>(MockBehavior.Strict);
            transport
                .Setup(t => t.SendAsync(It.IsAny<HttpRequestMessage>(), It.IsAny<CancellationToken>()))
                .Callback<HttpRequestMessage, CancellationToken>((request, _) => requests.Add(request))
                .ReturnsAsync(() => new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(responseBody, Encoding.UTF8, "application/json"),
                });
            transport.Setup(t => t.Dispose());

            return new DatabentoHistoricalJsonClient(new DatabentoHistoricalOptions { ApiKey = AnyApiKey }, transport.Object);
        }

        // a batch job request that passes validation, with what a test sets on it
        private static BatchJobRequest ValidRequest(Action<BatchJobRequest> changeRequest)
        {
            BatchJobRequest request = new BatchJobRequest
            {
                Dataset = Datasets.XnasItch,
                Symbols = new[] { "SPY" },
                Schema = Schema.Trades,
                StartUtc = BatchStart,
                EndUtc = BatchEnd,
            };
            changeRequest(request);
            return request;
        }

        // the form a batch job request is submitted with
        private static async Task<Dictionary<string, string>> SubmitAsync(BatchJobRequest request)
        {
            using DatabentoHistoricalJsonClient client = BuildClientCapturingForms(SubmittedJobJson, out List<Dictionary<string, string>> forms);
            await client.SubmitBatchJobAsync(request);
            return forms.Single();
        }

        // captures each request's form body as its decoded fields
        private static DatabentoHistoricalJsonClient BuildClientCapturingForms(string responseBody, out List<Dictionary<string, string>> forms)
        {
            List<Dictionary<string, string>> captured = new List<Dictionary<string, string>>();
            forms = captured;

            Mock<IHttpTransport> transport = new Mock<IHttpTransport>(MockBehavior.Strict);
            transport
                .Setup(t => t.SendAsync(It.IsAny<HttpRequestMessage>(), It.IsAny<CancellationToken>()))
                .Callback<HttpRequestMessage, CancellationToken>((request, _) => captured.Add(
                    request.Content.ReadAsStringAsync().GetAwaiter().GetResult()
                        .Split('&')
                        .Select(field => field.Split('=', 2))
                        .ToDictionary(pair => WebUtility.UrlDecode(pair[0]), pair => WebUtility.UrlDecode(pair[1]))))
                .ReturnsAsync(() => new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(responseBody, Encoding.UTF8, "application/json"),
                });
            transport.Setup(t => t.Dispose());

            return new DatabentoHistoricalJsonClient(new DatabentoHistoricalOptions { ApiKey = AnyApiKey }, transport.Object);
        }

        private static string MakeHeader(int publisherId = 1, int instrumentId = 42, string tsEvent = "2022-05-16T13:30:00.000000000Z", int rtype = 10)
            => $"\"hd\":{{\"rtype\":{rtype},\"publisher_id\":{publisherId},\"instrument_id\":{instrumentId},\"ts_event\":\"{tsEvent}\"}}";

        // =====================================================================
        // MBO
        // =====================================================================

        [TestMethod]
        public async Task GetMboAsync_ValidJsonLine_ReturnsParsedRecord()
        {
            string json = "{" + MakeHeader(rtype: 160) + ",\"price\":\"419.50\",\"size\":100,\"action\":\"A\",\"side\":\"A\","
                + "\"flags\":0,\"channel_id\":1,\"order_id\":123456,\"ts_recv\":\"2022-05-16T13:30:00.000000100Z\","
                + "\"ts_in_delta\":100,\"sequence\":1}";

            using DatabentoHistoricalJsonClient client = BuildClient(json);
            MboRecordJson[] records = await client.GetMboAsync(AnyDataset, AnySymbol, AnyStart, AnyEnd);

            Assert.AreEqual(1, records.Length);
            Assert.AreEqual((ushort)1, records[0].Header.PublisherId);
            Assert.AreEqual(42u, records[0].Header.InstrumentId);
            Assert.AreEqual(100u, records[0].Size);
            Assert.AreEqual(123456UL, records[0].OrderId);
            Assert.AreEqual((ushort)1, records[0].ChannelId);
        }

        [TestMethod]
        public async Task GetMboAsync_EmptyResponse_ReturnsEmptyArray()
        {
            using DatabentoHistoricalJsonClient client = BuildClient(string.Empty);

            MboRecordJson[] records = await client.GetMboAsync(AnyDataset, AnySymbol, AnyStart, AnyEnd);

            Assert.AreEqual(0, records.Length);
        }

        [TestMethod]
        public async Task GetMboAsync_DataEndAfterAvailableEnd_ThrowsWithTheStatusAndCase()
        {
            string errorBody = "{\"detail\":{\"case\":\"data_end_after_available_end\",\"message\":\"end is after available range\"}}";
            using DatabentoHistoricalJsonClient client = BuildClientWithStatusCode(HttpStatusCode.UnprocessableEntity, errorBody);

            DatabentoHttpException ex = await Assert.ThrowsExceptionAsync<DatabentoHttpException>(() =>
                client.GetMboAsync(AnyDataset, AnySymbol, AnyStart, AnyEnd));

            Assert.AreEqual(422, ex.StatusCode);
            Assert.AreEqual(DatabentoErrorCase.DataEndAfterAvailableEnd, ex.Code);
        }

        // =====================================================================
        // MBP-10
        // =====================================================================

        [TestMethod]
        public async Task GetMbp10Async_ValidJsonLine_ReturnsParsedRecord()
        {
            string level = "{\"bid_px\":\"419.49\",\"ask_px\":\"419.51\",\"bid_sz\":10,\"ask_sz\":5,\"bid_ct\":2,\"ask_ct\":3}";
            string json = "{" + MakeHeader(rtype: 11) + ",\"price\":\"419.50\",\"size\":1,\"action\":\"A\",\"side\":\"A\","
                + "\"flags\":0,\"depth\":0,\"ts_recv\":\"2022-05-16T13:30:00.000000100Z\","
                + "\"ts_in_delta\":50,\"sequence\":1,\"levels\":[" + level + "]}";

            using DatabentoHistoricalJsonClient client = BuildClient(json);
            Mbp10RecordJson[] records = await client.GetMbp10Async(AnyDataset, AnySymbol, AnyStart, AnyEnd);

            Assert.AreEqual(1, records.Length);
            Assert.IsNotNull(records[0].Level1);
            Assert.AreEqual(10u, records[0].Level1.BidSize);
            Assert.AreEqual(5u, records[0].Level1.AskSize);
        }

        // =====================================================================
        // BBO-1s / BBO-1m
        // =====================================================================

        [TestMethod]
        public async Task GetBbo1sAsync_ValidJsonLine_ReturnsParsedRecord()
        {
            string level = "{\"bid_px\":\"419.49\",\"ask_px\":\"419.51\",\"bid_sz\":10,\"ask_sz\":5,\"bid_ct\":2,\"ask_ct\":3}";
            string json = "{" + MakeHeader(rtype: 70) + ",\"size\":0,\"side\":\"N\","
                + "\"flags\":0,\"ts_recv\":\"2022-05-16T13:30:01.000000000Z\","
                + "\"ts_in_delta\":0,\"sequence\":1,\"levels\":[" + level + "]}";

            using DatabentoHistoricalJsonClient client = BuildClient(json);
            BboRecordJson[] records = await client.GetBbo1sAsync(AnyDataset, AnySymbol, AnyStart, AnyEnd);

            Assert.AreEqual(1, records.Length);
            Assert.IsNotNull(records[0].Level1);
            Assert.IsTrue(records[0].Level1.AskPrice > 0);
        }

        [TestMethod]
        public async Task GetBbo1mAsync_ValidJsonLine_ReturnsParsedRecord()
        {
            string level = "{\"bid_px\":\"419.49\",\"ask_px\":\"419.51\",\"bid_sz\":100,\"ask_sz\":50,\"bid_ct\":5,\"ask_ct\":8}";
            string json = "{" + MakeHeader(rtype: 71) + ",\"size\":0,\"side\":\"N\","
                + "\"flags\":0,\"ts_recv\":\"2022-05-16T13:31:00.000000000Z\","
                + "\"ts_in_delta\":0,\"sequence\":2,\"levels\":[" + level + "]}";

            using DatabentoHistoricalJsonClient client = BuildClient(json);
            BboRecordJson[] records = await client.GetBbo1mAsync(AnyDataset, AnySymbol, AnyStart, AnyEnd);

            Assert.AreEqual(1, records.Length);
            Assert.AreEqual(100u, records[0].Level1.BidSize);
        }

        [TestMethod]
        public async Task GetBbo1sAsync_DataEndAfterAvailableEnd_ThrowsDatabentoHttpException()
        {
            string errorBody = "{\"detail\":{\"case\":\"data_end_after_available_end\",\"message\":\"end is after available range\"}}";
            using DatabentoHistoricalJsonClient client = BuildClientWithStatusCode(HttpStatusCode.UnprocessableEntity, errorBody);

            DatabentoHttpException ex = await Assert.ThrowsExceptionAsync<DatabentoHttpException>(() =>
                client.GetBbo1sAsync(AnyDataset, AnySymbol, AnyStart, AnyEnd));

            Assert.AreEqual(422, ex.StatusCode);
            Assert.AreEqual(DatabentoErrorCase.DataEndAfterAvailableEnd, ex.Code);
        }

        // =====================================================================
        // TBBO
        // =====================================================================

        [TestMethod]
        public async Task GetTbboAsync_ValidJsonLine_ReturnsParsedRecord()
        {
            string level = "{\"bid_px\":\"419.49\",\"ask_px\":\"419.51\",\"bid_sz\":10,\"ask_sz\":5,\"bid_ct\":2,\"ask_ct\":3}";
            string json = "{" + MakeHeader(rtype: 19) + ",\"price\":\"419.50\",\"size\":200,\"action\":\"T\",\"side\":\"A\","
                + "\"flags\":0,\"depth\":0,\"ts_recv\":\"2022-05-16T13:30:00.000000100Z\","
                + "\"ts_in_delta\":75,\"sequence\":10,\"levels\":[" + level + "]}";

            using DatabentoHistoricalJsonClient client = BuildClient(json);
            TbboRecordJson[] records = await client.GetTbboAsync(AnyDataset, AnySymbol, AnyStart, AnyEnd);

            Assert.AreEqual(1, records.Length);
            Assert.IsTrue(records[0].Price > 0);
            Assert.AreEqual(200u, records[0].Size);
            Assert.IsNotNull(records[0].Level1);
        }

        // =====================================================================
        // TCBBO
        // =====================================================================

        [TestMethod]
        public async Task GetTcbboAsync_ValidJsonLine_ReturnsParsedRecord()
        {
            string level = "{\"bid_px\":\"419.48\",\"ask_px\":\"419.52\",\"bid_sz\":15,\"ask_sz\":20,\"bid_pb\":1,\"ask_pb\":2}";
            string json = "{" + MakeHeader(rtype: 20) + ",\"price\":\"419.50\",\"size\":100,\"action\":\"T\",\"side\":\"B\","
                + "\"flags\":0,\"depth\":0,\"ts_recv\":\"2022-05-16T13:30:00.000000100Z\","
                + "\"ts_in_delta\":50,\"sequence\":5,\"levels\":[" + level + "]}";

            using DatabentoHistoricalJsonClient client = BuildClient(json);
            TcbboRecordJson[] records = await client.GetTcbboAsync(AnyDataset, AnySymbol, AnyStart, AnyEnd);

            Assert.AreEqual(1, records.Length);
            Assert.IsNotNull(records[0].Level1);
            Assert.AreEqual(1, records[0].Level1.BidPublisherId);
            Assert.AreEqual(2, records[0].Level1.AskPublisherId);
        }

        // =====================================================================
        // CMBP-1
        // =====================================================================

        [TestMethod]
        public async Task GetCmbp1Async_ValidJsonLine_ReturnsParsedRecord()
        {
            string level = "{\"bid_px\":\"419.48\",\"ask_px\":\"419.52\",\"bid_sz\":25,\"ask_sz\":30,\"bid_pb\":3,\"ask_pb\":4}";
            string json = "{" + MakeHeader(rtype: 21) + ",\"price\":\"419.50\",\"size\":1,\"action\":\"M\",\"side\":\"A\","
                + "\"flags\":0,\"depth\":0,\"ts_recv\":\"2022-05-16T13:30:00.000000100Z\","
                + "\"ts_in_delta\":25,\"sequence\":7,\"levels\":[" + level + "]}";

            using DatabentoHistoricalJsonClient client = BuildClient(json);
            Cmbp1RecordJson[] records = await client.GetCmbp1Async(AnyDataset, AnySymbol, AnyStart, AnyEnd);

            Assert.AreEqual(1, records.Length);
            Assert.AreEqual(25, records[0].Level1.BidSize);
        }

        // =====================================================================
        // Status
        // =====================================================================

        [TestMethod]
        public async Task GetStatusAsync_ValidJsonLine_ReturnsParsedRecord()
        {
            // Shape of an XNAS.ITCH status record: action, reason and trading_event are numeric codes.
            string json = "{" + MakeHeader(rtype: 18) + ",\"ts_recv\":\"2022-05-16T13:30:00.000000000Z\","
                + "\"action\":7,\"reason\":2,\"trading_event\":1,"
                + "\"is_trading\":\"N\",\"is_quoting\":\"~\",\"is_short_sell_restricted\":\"N\"}";

            using DatabentoHistoricalJsonClient client = BuildClient(json);
            StatusRecordJson[] records = await client.GetStatusAsync(AnyDataset, AnySymbol, AnyStart, AnyEnd);

            Assert.AreEqual(1, records.Length);
            Assert.AreEqual((ushort)7, records[0].Action);
            Assert.AreEqual((ushort)2, records[0].Reason);
            Assert.AreEqual((ushort)1, records[0].TradingEvent);
            Assert.AreEqual("N", records[0].IsTrading);
            Assert.AreEqual("~", records[0].IsQuoting);
        }

        // =====================================================================
        // Statistics
        // =====================================================================

        [TestMethod]
        public async Task GetStatisticsAsync_UndefinedQuantity_ParsesTheInt64Sentinel()
        {
            // A GLBX.MDP3 statistics record in the form the client requests (pretty timestamps and prices), values invented: quantity is a 64-bit integer sent
            // as a string, INT64_MAX when undefined, and an undefined ts_ref is null.
            string json = "{\"ts_recv\":\"2024-03-15T00:22:48.012560037Z\",\"hd\":{\"ts_event\":\"2024-03-15T00:22:48.012340073Z\",\"rtype\":24,"
                + "\"publisher_id\":1,\"instrument_id\":17077},\"ts_ref\":null,\"price\":\"4321.750000000\",\"quantity\":\"9223372036854775807\","
                + "\"sequence\":12345678,\"ts_in_delta\":9000,\"stat_type\":5,\"channel_id\":0,\"update_action\":1,\"stat_flags\":0}";

            using DatabentoHistoricalJsonClient client = BuildClient(json);
            StatisticsRecordJson[] records = await client.GetStatisticsAsync(AnyDataset, AnySymbol, AnyStart, AnyEnd);

            Assert.AreEqual(1, records.Length);
            Assert.AreEqual(long.MaxValue, records[0].Quantity);
            Assert.IsNull(records[0].TsRefUtc);
            Assert.AreEqual(12345678u, records[0].Sequence);
            Assert.AreEqual((ushort)5, records[0].StatType);
        }

        [TestMethod]
        public async Task GetStatisticsAsync_QuantityBeyondInt32_ParsesIt()
        {
            string json = "{" + MakeHeader(rtype: 24) + ",\"ts_recv\":\"2024-03-15T00:22:48.012560037Z\","
                + "\"price\":\"4321.75\",\"quantity\":\"4294967296\",\"sequence\":1,\"ts_in_delta\":0,"
                + "\"stat_type\":6,\"channel_id\":0,\"update_action\":1,\"stat_flags\":0}";

            using DatabentoHistoricalJsonClient client = BuildClient(json);
            StatisticsRecordJson[] records = await client.GetStatisticsAsync(AnyDataset, AnySymbol, AnyStart, AnyEnd);

            Assert.AreEqual(4294967296L, records[0].Quantity);
        }

        // =====================================================================
        // Definition
        // =====================================================================

        [TestMethod]
        public async Task GetDefinitionsAsync_OptionDefinition_ReadsTheSecurityUpdateAction()
        {
            // An OPRA.PILLAR definition in the form the client requests (pretty timestamps and prices), trimmed to the fields under test.
            string json = "{\"ts_recv\":\"2022-02-07T14:31:00.000000000Z\",\"hd\":{\"ts_event\":\"2022-02-07T14:31:00.000000000Z\",\"rtype\":19,"
                + "\"publisher_id\":30,\"instrument_id\":1310693},\"raw_symbol\":\"SPXW  220207C04295000\",\"security_update_action\":\"A\","
                + "\"instrument_class\":\"C\",\"expiration\":\"2022-02-07T00:00:00.000000000Z\",\"activation\":null,\"exchange\":\"OPRA\","
                + "\"asset\":\"SPXW\",\"security_type\":\"OPT\",\"underlying\":\"SPXW\",\"strike_price\":\"4295.000000000\"}";

            using DatabentoHistoricalJsonClient client = BuildClient(json);
            DefinitionRecordJson[] records = await client.GetDefinitionsAsync(AnyDataset, AnySymbol, AnyStart, AnyEnd);

            Assert.AreEqual(1, records.Length);
            Assert.AreEqual("A", records[0].Action);
            Assert.AreEqual("C", records[0].InstrumentClass);
            Assert.AreEqual(4295.0, records[0].StrikePrice, 1e-9);
        }

        [TestMethod]
        public async Task GetDefinitionsAsync_GlbxFutureInDbnV3Layout_ReadsEveryField()
        {
            // a GLBX.MDP3 definition in the form the API serves it, in the DBN v3 layout, values invented: it carries the leg fields, and raw_instrument_id as a string
            string json = "{\"ts_recv\":\"2024-05-01T00:00:00.000000000Z\",\"hd\":{\"ts_event\":\"2024-04-28T11:03:56.000000300Z\","
                + "\"rtype\":19,\"publisher_id\":1,\"instrument_id\":5602},\"raw_symbol\":\"ESM4\","
                + "\"security_update_action\":\"A\",\"instrument_class\":\"F\",\"min_price_increment\":\"0.250000000\","
                + "\"display_factor\":\"0.010000000\",\"expiration\":\"2024-06-21T13:30:00.000000000Z\","
                + "\"activation\":\"2022-03-18T13:30:00.000000000Z\",\"high_limit_price\":\"6000.000000000\","
                + "\"low_limit_price\":\"4500.250000000\",\"max_price_variation\":\"6.000000000\","
                + "\"unit_of_measure_qty\":\"50.000000000\",\"min_price_increment_amount\":\"0.125000000\",\"price_ratio\":null,"
                + "\"inst_attrib_value\":270351,\"underlying_id\":0,\"raw_instrument_id\":\"5602\",\"market_depth_implied\":0,"
                + "\"market_depth\":10,\"market_segment_id\":64,\"max_trade_vol\":3000,\"min_lot_size\":0,"
                + "\"min_lot_size_block\":0,\"min_lot_size_round_lot\":0,\"min_trade_vol\":1,\"contract_multiplier\":2147483647,"
                + "\"decay_quantity\":2147483647,\"original_contract_size\":2147483647,\"appl_id\":310,\"maturity_year\":2024,"
                + "\"decay_start_date\":65535,\"channel_id\":0,\"currency\":\"USD\",\"settl_currency\":\"\",\"secsubtype\":\"\","
                + "\"group\":\"ES\",\"exchange\":\"XCME\",\"asset\":\"ES\",\"cfi\":\"FFIXSX\",\"security_type\":\"FUT\","
                + "\"unit_of_measure\":\"IPNT\",\"underlying\":\"\",\"strike_price_currency\":\"\",\"strike_price\":null,"
                + "\"match_algorithm\":\"F\",\"main_fraction\":255,\"price_display_format\":255,\"sub_fraction\":255,"
                + "\"underlying_product\":5,\"maturity_month\":6,\"maturity_day\":255,\"maturity_week\":255,"
                + "\"user_defined_instrument\":\"N\",\"contract_multiplier_unit\":127,\"flow_schedule_type\":127,"
                + "\"tick_rule\":255,\"leg_count\":0,\"leg_index\":0,\"leg_instrument_id\":0,\"leg_raw_symbol\":\"\","
                + "\"leg_instrument_class\":null,\"leg_side\":\"N\",\"leg_price\":null,\"leg_delta\":null,"
                + "\"leg_ratio_price_numerator\":0,\"leg_ratio_price_denominator\":0,\"leg_ratio_qty_numerator\":0,"
                + "\"leg_ratio_qty_denominator\":0,\"leg_underlying_id\":0}";

            using DatabentoHistoricalJsonClient client = BuildClient(json);
            DefinitionRecordJson record = (await client.GetDefinitionsAsync(AnyDataset, AnySymbol, AnyStart, AnyEnd))[0];

            Assert.AreEqual(5602UL, record.RawInstrumentId);
            Assert.IsTrue(double.IsNaN(record.ContractMultiplier));
            Assert.AreEqual(0.125, record.MinPriceIncrementAmount, 1e-9);
            Assert.IsTrue(double.IsNaN(record.PriceRatio));
            Assert.AreEqual(270351, record.InstrumentAttributeValue);
            Assert.AreEqual(10, record.MarketDepth);
            Assert.AreEqual(64u, record.MarketSegmentId);
            Assert.AreEqual(3000u, record.MaxTradeVolume);
            Assert.AreEqual((short)310, record.ApplId);
            Assert.AreEqual((ushort)2024, record.MaturityYear);
            Assert.AreEqual((byte)6, record.MaturityMonth);
            Assert.AreEqual("USD", record.Currency);
            Assert.AreEqual("ES", record.Group);
            Assert.AreEqual("IPNT", record.UnitOfMeasure);
            Assert.AreEqual("F", record.MatchAlgorithm);
            Assert.AreEqual((byte)5, record.UnderlyingProduct);
            Assert.AreEqual((sbyte)127, record.ContractMultiplierUnit);
            Assert.AreEqual((ushort)0, record.LegCount);
            Assert.AreEqual("N", record.LegSide);
            Assert.IsNull(record.LegInstrumentClass);
            Assert.IsTrue(double.IsNaN(record.LegPrice));
        }

        [TestMethod]
        public async Task GetDefinitionsAsync_OpraOptionInDbnV1Layout_ReadsEveryField()
        {
            // an OPRA.PILLAR definition in the form the API serves it, in the DBN v1 layout, values invented: no leg fields, raw_instrument_id as a number
            string json = "{\"ts_recv\":\"2024-05-01T10:30:00.500000300Z\",\"hd\":{\"ts_event\":\"2024-05-01T10:30:00.500000100Z\","
                + "\"rtype\":19,\"publisher_id\":30,\"instrument_id\":1275000001},\"raw_symbol\":\"SPY   240501P00501000\","
                + "\"security_update_action\":\"A\",\"instrument_class\":\"P\",\"min_price_increment\":null,"
                + "\"display_factor\":null,\"expiration\":\"2024-05-01T00:00:00.000000000Z\",\"activation\":null,"
                + "\"high_limit_price\":null,\"low_limit_price\":null,\"max_price_variation\":null,"
                + "\"trading_reference_price\":null,\"unit_of_measure_qty\":null,\"min_price_increment_amount\":null,"
                + "\"price_ratio\":null,\"inst_attrib_value\":2147483647,\"underlying_id\":1308600002,"
                + "\"raw_instrument_id\":1275000001,\"market_depth_implied\":2147483647,\"market_depth\":2147483647,"
                + "\"market_segment_id\":4294967295,\"max_trade_vol\":4294967295,\"min_lot_size\":2147483647,"
                + "\"min_lot_size_block\":2147483647,\"min_lot_size_round_lot\":2147483647,\"min_trade_vol\":4294967295,"
                + "\"contract_multiplier\":2147483647,\"decay_quantity\":2147483647,\"original_contract_size\":2147483647,"
                + "\"trading_reference_date\":65535,\"appl_id\":32767,\"maturity_year\":65535,\"decay_start_date\":65535,"
                + "\"channel_id\":76,\"currency\":\"USD\",\"settl_currency\":\"\",\"secsubtype\":\"\",\"group\":\"popra-77\","
                + "\"exchange\":\"OPRA\",\"asset\":\"SPY\",\"cfi\":\"\",\"security_type\":\"OPT\",\"unit_of_measure\":\"USD\","
                + "\"underlying\":\"SPY\",\"strike_price_currency\":\"USD\",\"strike_price\":\"501.000000000\","
                + "\"match_algorithm\":\" \",\"md_security_trading_status\":255,\"main_fraction\":255,"
                + "\"price_display_format\":255,\"settl_price_type\":255,\"sub_fraction\":255,\"underlying_product\":255,"
                + "\"maturity_month\":255,\"maturity_day\":255,\"maturity_week\":255,\"user_defined_instrument\":\"N\","
                + "\"contract_multiplier_unit\":127,\"flow_schedule_type\":127,\"tick_rule\":255}";

            using DatabentoHistoricalJsonClient client = BuildClient(json);
            DefinitionRecordJson record = (await client.GetDefinitionsAsync(AnyDataset, AnySymbol, AnyStart, AnyEnd))[0];

            Assert.AreEqual(1275000001UL, record.RawInstrumentId);
            Assert.IsTrue(double.IsNaN(record.ContractMultiplier));
            Assert.AreEqual(1308600002u, record.UnderlyingId);
            Assert.IsTrue(double.IsNaN(record.TradingReferencePrice));
            Assert.AreEqual((ushort)65535, record.TradingReferenceDate);
            Assert.AreEqual((ushort)76, record.ChannelId);
            Assert.AreEqual("popra-77", record.Group);
            Assert.AreEqual("USD", record.StrikePriceCurrency);
            Assert.AreEqual((byte)255, record.MdSecurityTradingStatus);
            Assert.AreEqual((byte)255, record.SettlementPriceType);
            Assert.AreEqual("N", record.UserDefinedInstrument);
            Assert.AreEqual(501.0, record.StrikePrice, 1e-9);
        }

        // =====================================================================
        // Imbalance
        // =====================================================================

        [TestMethod]
        public async Task GetImbalanceAsync_ValidJsonLine_ReturnsParsedRecord()
        {
            string json = "{" + MakeHeader(rtype: 14) + ",\"ts_recv\":\"2022-05-16T19:59:58.000000000Z\","
                + "\"ref_price\":\"419.50\",\"cont_book_clr_price\":\"419.48\",\"auct_interest_clr_price\":\"419.47\","
                + "\"ssr_filling_price\":\"0\",\"ind_match_price\":\"419.50\",\"upper_collar\":\"420.00\","
                + "\"lower_collar\":\"419.00\",\"paired_qty\":1000,\"total_imbalance_qty\":5000,"
                + "\"market_imbalance_qty\":0,\"unpaired_qty\":5000,\"auction_type\":\"C\","
                + "\"side\":\"B\",\"auction_status\":0,\"freeze_status\":0,\"num_extensions\":0,"
                + "\"unpaired_side\":\"B\",\"significant_imbalance\":\"N\"}";

            using DatabentoHistoricalJsonClient client = BuildClient(json);
            ImbalanceRecordJson[] records = await client.GetImbalanceAsync(AnyDataset, AnySymbol, AnyStart, AnyEnd);

            Assert.AreEqual(1, records.Length);
            Assert.AreEqual("C", records[0].AuctionType);
            Assert.AreEqual("B", records[0].Side);
            Assert.AreEqual(1000u, records[0].PairedQty);
            Assert.AreEqual(5000u, records[0].TotalImbalanceQty);
        }

        [TestMethod]
        public async Task GetImbalanceAsync_AuctionTime_ReadsTheScheduledTimeOrNull()
        {
            // the two auction_time forms ARCX.PILLAR (closing auction) and XNAS.ITCH send: a time, or null
            string json = "{\"ts_recv\":\"2024-05-01T19:55:00.000000000Z\",\"hd\":{\"ts_event\":\"2024-05-01T19:55:00.000000000Z\",\"rtype\":20,"
                + "\"publisher_id\":12,\"instrument_id\":1},\"auction_time\":\"2024-05-01T16:00:00.000000000Z\"}\n"
                + "{\"ts_recv\":\"2024-05-01T19:50:00.000000700Z\",\"hd\":{\"ts_event\":\"2024-05-01T19:50:00.000000500Z\",\"rtype\":20,"
                + "\"publisher_id\":2,\"instrument_id\":15144},\"auction_time\":null}";

            using DatabentoHistoricalJsonClient client = BuildClient(json);
            ImbalanceRecordJson[] records = await client.GetImbalanceAsync(AnyDataset, AnySymbol, AnyStart, AnyEnd);

            Assert.AreEqual(new DateTime(2024, 5, 1, 16, 0, 0, DateTimeKind.Utc), records[0].AuctionTime.Value.ToUniversalTime());
            Assert.IsNull(records[1].AuctionTime);
        }

        // =====================================================================
        // SymbolMapping
        // =====================================================================

        [TestMethod]
        public void SymbolTypes_TheHistoricalApiTakesOnlyFour_TheRestAreObsolete()
        {
            // symbology.resolve refuses any other stype_in or stype_out: "Use any of [instrument_id, raw_symbol, parent, continuous]"
            System.Reflection.FieldInfo[] constants = typeof(SymbolTypes).GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
            string[] usable = constants
                .Where(field => Attribute.GetCustomAttribute(field, typeof(ObsoleteAttribute)) == null)
                .Select(field => (string)field.GetRawConstantValue())
                .OrderBy(value => value, StringComparer.Ordinal)
                .ToArray();
            string[] obsolete = constants
                .Where(field => Attribute.GetCustomAttribute(field, typeof(ObsoleteAttribute)) != null)
                .Select(field => field.Name)
                .OrderBy(name => name, StringComparer.Ordinal)
                .ToArray();

            CollectionAssert.AreEqual(new[] { "continuous", "instrument_id", "parent", "raw_symbol" }, usable);
            CollectionAssert.AreEqual(new[] { "Isin", "Nasdaq" }, obsolete);
        }

        [TestMethod]
        public void BatchJobStates_AreTheStatesTheApiNames()
        {
            Assert.AreEqual("queued", BatchJobStates.Queued);
            Assert.AreEqual("processing", BatchJobStates.Processing);
            Assert.AreEqual("done", BatchJobStates.Done);
            Assert.AreEqual("expired", BatchJobStates.Expired);
        }

        [TestMethod]
        public void MethodsTheHistoricalApiCannotServe_AreObsolete()
        {
            // timeseries.get_range has no symbol_mapping schema, and no dataset lists ohlcv-eod
            string[] names = { "GetSymbolMappings", "GetSymbolMappingsAsync", "GetOhlcvEod", "GetOhlcvEodAsync" };
            int checkedMethods = 0;
            foreach(Type type in new[] { typeof(DatabentoHistoricalJsonClient), typeof(DatabentoHistoricalClient) })
            {
                foreach(System.Reflection.MethodInfo method in type.GetMethods())
                {
                    if(Array.IndexOf(names, method.Name) >= 0)
                    {
                        Assert.IsNotNull(Attribute.GetCustomAttribute(method, typeof(ObsoleteAttribute)), type.Name + "." + method.Name);
                        checkedMethods++;
                    }
                }
            }

            Assert.AreEqual(12, checkedMethods);
        }

        [TestMethod]
        public void PropertiesTheApiNeverSends_AreObsolete()
        {
            (Type Type, string Property)[] neverSent =
            {
                (typeof(UnitPriceInfo), "UnitPrice"),
                (typeof(DatasetCondition), "DateGenerated"),
                (typeof(PublisherInfo), "Name"),
                (typeof(FieldInfo), "Description"),
                (typeof(BboRecordJson), "TsInDelta"),
                (typeof(TcbboRecordJson), "Depth"),
                (typeof(TcbboRecordJson), "Sequence"),
                (typeof(Cmbp1RecordJson), "Depth"),
                (typeof(Cmbp1RecordJson), "Sequence"),
                (typeof(DataModel.Dbn.BboRecordDbn), "TsInDelta"),
                (typeof(DataModel.Dbn.TcbboRecordDbn), "Depth"),
                (typeof(DataModel.Dbn.TcbboRecordDbn), "Sequence"),
                (typeof(DataModel.Dbn.Cmbp1RecordDbn), "Depth"),
                (typeof(DataModel.Dbn.Cmbp1RecordDbn), "Sequence"),
            };

            foreach((Type type, string property) in neverSent)
            {
                Assert.IsNotNull(Attribute.GetCustomAttribute(type.GetProperty(property), typeof(ObsoleteAttribute)), type.Name + "." + property);
            }
        }

        // =====================================================================
        // Multi-record JSON-lines stream
        // =====================================================================

        [TestMethod]
        public async Task GetTbboAsync_MultiRecordStream_ReturnsAllRecords()
        {
            string level = "{\"bid_px\":\"419.49\",\"ask_px\":\"419.51\",\"bid_sz\":10,\"ask_sz\":5,\"bid_ct\":1,\"ask_ct\":2}";
            string line1 = "{" + MakeHeader() + ",\"price\":\"419.50\",\"size\":100,\"action\":\"T\",\"side\":\"A\","
                + "\"flags\":0,\"depth\":0,\"ts_recv\":\"2022-05-16T13:30:00.000000100Z\","
                + "\"ts_in_delta\":50,\"sequence\":1,\"levels\":[" + level + "]}";
            string line2 = "{" + MakeHeader() + ",\"price\":\"419.51\",\"size\":200,\"action\":\"T\",\"side\":\"B\","
                + "\"flags\":0,\"depth\":0,\"ts_recv\":\"2022-05-16T13:30:01.000000100Z\","
                + "\"ts_in_delta\":60,\"sequence\":2,\"levels\":[" + level + "]}";

            using DatabentoHistoricalJsonClient client = BuildClient(line1 + "\n" + line2);
            TbboRecordJson[] records = await client.GetTbboAsync(AnyDataset, AnySymbol, AnyStart, AnyEnd);

            Assert.AreEqual(2, records.Length);
        }

        // =====================================================================
        // Metadata: GetRecordCount
        // =====================================================================

        [TestMethod]
        public async Task GetRecordCountAsync_BareLong_ReturnsParsedValue()
        {
            using DatabentoHistoricalJsonClient client = BuildClient("22010");
            long count = await client.GetRecordCountAsync(AnyDataset, new[] { AnySymbol }, Schema.Trades, AnyStart, AnyEnd);

            Assert.AreEqual(22010L, count);
        }

        // =====================================================================
        // Metadata: GetBillableSize
        // =====================================================================

        [TestMethod]
        public async Task GetBillableSizeAsync_BareLong_ReturnsParsedValue()
        {
            using DatabentoHistoricalJsonClient client = BuildClient("4842200");
            long billableBytes = await client.GetBillableSizeAsync(AnyDataset, new[] { AnySymbol }, Schema.Trades, AnyStart, AnyEnd);

            Assert.AreEqual(4842200L, billableBytes);
        }

        // =====================================================================
        // Metadata: GetCost
        // =====================================================================

        [TestMethod]
        public async Task GetCostAsync_BareDouble_ReturnsParsedValue()
        {
            using DatabentoHistoricalJsonClient client = BuildClient("3.75");
            double cost = await client.GetCostAsync(AnyDataset, new[] { AnySymbol }, Schema.Trades, AnyStart, AnyEnd);

            Assert.AreEqual(3.75, cost, delta: 0.0001);
        }

        // =====================================================================
        // Metadata: ListConditions
        // =====================================================================

        // A live metadata.get_dataset_condition response: one element per day, oldest first
        private const string TwoDayConditions = "[{\"date\":\"2026-10-06\",\"condition\":\"available\",\"last_modified_date\":\"2026-10-07\"},"
            + "{\"date\":\"2026-10-07\",\"condition\":\"degraded\",\"last_modified_date\":\"2026-10-07\"}]";

        [TestMethod]
        public async Task ListConditionsAsync_ArrayResponse_ReturnsParsedConditions()
        {
            using DatabentoHistoricalJsonClient client = BuildClient(TwoDayConditions);
            DatasetCondition[] conditions = await client.ListConditionsAsync("OPRA.PILLAR");

            Assert.AreEqual(2, conditions.Length);
            Assert.AreEqual("OPRA.PILLAR", conditions[0].Dataset);
            Assert.AreEqual("2026-10-06", conditions[0].Date);
            Assert.AreEqual("2026-10-07", conditions[1].Date);
        }

        [TestMethod]
        public async Task ListConditionsAsync_DateRange_RequestsGetDatasetConditionWithTheRange()
        {
            // metadata.list_conditions doesn't exist; the per-day list comes from get_dataset_condition
            using DatabentoHistoricalJsonClient client = BuildClientCapturingRequest("[]", out List<HttpRequestMessage> captured);
            await client.ListConditionsAsync("XNAS.ITCH", "2026-09-30", "2026-10-02");

            Assert.AreEqual(1, captured.Count);
            string requestUri = captured[0].RequestUri.ToString();
            StringAssert.Contains(requestUri, "metadata.get_dataset_condition?dataset=XNAS.ITCH");
            StringAssert.Contains(requestUri, "start_date=2026-09-30");
            StringAssert.Contains(requestUri, "end_date=2026-10-02");
        }

        // =====================================================================
        // Metadata: GetDatasetCondition
        // =====================================================================

        [TestMethod]
        public async Task GetDatasetConditionAsync_Date_RequestsThatDayOnly()
        {
            // the endpoint ignores "date" and answers every day of the dataset
            using DatabentoHistoricalJsonClient client = BuildClientCapturingRequest("[]", out List<HttpRequestMessage> captured);
            await client.GetDatasetConditionAsync("XNAS.ITCH", "2022-05-16");

            Assert.AreEqual(1, captured.Count);
            string requestUri = captured[0].RequestUri.ToString();
            StringAssert.Contains(requestUri, "start_date=2022-05-16");
            StringAssert.Contains(requestUri, "end_date=2022-05-16");
            Assert.IsFalse(requestUri.Contains("&date="), requestUri);
        }

        [TestMethod]
        public async Task GetDatasetConditionAsync_Date_ReturnsThatDay()
        {
            string json = "[{\"date\":\"2022-05-16\",\"condition\":\"available\",\"last_modified_date\":\"2025-11-27\"}]";

            using DatabentoHistoricalJsonClient client = BuildClient(json);
            DatasetCondition condition = await client.GetDatasetConditionAsync("XNAS.ITCH", "2022-05-16");

            Assert.AreEqual("2022-05-16", condition.Date);
            Assert.AreEqual("available", condition.Condition);
            Assert.AreEqual("2025-11-27", condition.LastModifiedDate);
            Assert.AreEqual("XNAS.ITCH", condition.Dataset);
        }

        [TestMethod]
        public async Task GetDatasetConditionAsync_NoDate_ReturnsTheMostRecentDay()
        {
            using DatabentoHistoricalJsonClient client = BuildClient(TwoDayConditions);
            DatasetCondition condition = await client.GetDatasetConditionAsync("XNAS.ITCH");

            Assert.AreEqual("2026-10-07", condition.Date);
            Assert.AreEqual("degraded", condition.Condition);
        }

        [TestMethod]
        public async Task GetDatasetConditionAsync_NoDate_ReturnsTheMostRecentDayWhateverTheOrder()
        {
            string newestFirst = "[{\"date\":\"2026-10-07\",\"condition\":\"degraded\",\"last_modified_date\":\"2026-10-07\"},"
                + "{\"date\":\"2026-10-06\",\"condition\":\"available\",\"last_modified_date\":\"2026-10-07\"}]";

            using DatabentoHistoricalJsonClient client = BuildClient(newestFirst);
            DatasetCondition condition = await client.GetDatasetConditionAsync("XNAS.ITCH");

            Assert.AreEqual("2026-10-07", condition.Date);
        }

        [TestMethod]
        public async Task GetDatasetConditionAsync_NoDate_RequestsNoRange()
        {
            using DatabentoHistoricalJsonClient client = BuildClientCapturingRequest("[]", out List<HttpRequestMessage> captured);
            await client.GetDatasetConditionAsync("XNAS.ITCH");

            Assert.AreEqual(1, captured.Count);
            string requestUri = captured[0].RequestUri.ToString();
            Assert.IsFalse(requestUri.Contains("start_date"), requestUri);
            Assert.IsFalse(requestUri.Contains("end_date"), requestUri);
        }

        [TestMethod]
        public async Task GetDatasetConditionAsync_NoDays_ReturnsNull()
        {
            using DatabentoHistoricalJsonClient client = BuildClient("[]");

            Assert.IsNull(await client.GetDatasetConditionAsync("XNAS.ITCH", "2022-05-15"));
        }

        // =====================================================================
        // Metadata: GetDatasetRange
        // =====================================================================

        [TestMethod]
        public async Task GetDatasetRangeAsync_LiveResponse_MapsTheRangeOfEachSchema()
        {
            // a live metadata.get_dataset_range response, shortened to two schemas
            string json = "{\"start\":\"2018-05-01T00:00:00.000000000Z\",\"end\":\"2026-10-07T04:00:00.000000000Z\",\"schema\":{"
                + "\"mbo\":{\"start\":\"2018-05-01T00:00:00.000000000Z\",\"end\":\"2026-10-07T04:00:00.000000000Z\"},"
                + "\"ohlcv-1d\":{\"start\":\"2018-05-01T00:00:00.000000000Z\",\"end\":\"2026-10-06T00:00:00.000000000Z\"}}}";

            using DatabentoHistoricalJsonClient client = BuildClient(json);
            DateRange range = await client.GetDatasetRangeAsync("XNAS.ITCH");

            Assert.AreEqual(new DateTimeOffset(2018, 5, 1, 0, 0, 0, TimeSpan.Zero), range.Start);
            Assert.AreEqual(2, range.Schemas.Count);
            Assert.AreEqual(new DateTimeOffset(2026, 10, 7, 4, 0, 0, TimeSpan.Zero), range.Schemas[Schema.Mbo].End);
            Assert.AreEqual(new DateTimeOffset(2026, 10, 6, 0, 0, 0, TimeSpan.Zero), range.Schemas[Schema.Ohlcv1Day].End);
        }

        // =====================================================================
        // Metadata: ListUnitPrices
        // =====================================================================

        [TestMethod]
        public async Task ListUnitPricesAsync_LiveResponse_MapsThePricePerSchema()
        {
            // a live metadata.list_unit_prices response (shortened): one map of schema -> price per mode
            string json = "[{\"mode\":\"historical\",\"unit_prices\":{\"mbo\":1.2,\"trades\":6.0,\"ohlcv-1d\":30.0}},"
                + "{\"mode\":\"live\",\"unit_prices\":{\"mbo\":0.6,\"trades\":3.0}}]";

            using DatabentoHistoricalJsonClient client = BuildClient(json);
            UnitPriceInfo[] prices = await client.ListUnitPricesAsync("XNAS.ITCH");

            Assert.AreEqual(2, prices.Length);
            Assert.AreEqual("historical", prices[0].Mode);
            Assert.AreEqual(3, prices[0].UnitPrices.Count);
            Assert.AreEqual(1.2m, prices[0].UnitPrices["mbo"]);
            Assert.AreEqual(30.0m, prices[0].UnitPrices["ohlcv-1d"]);
            Assert.AreEqual(3.0m, prices[1].UnitPrices[Schema.Trades]);
        }

        // =====================================================================
        // Error: unrecognized 422 is rethrown
        // =====================================================================

        [TestMethod]
        public async Task GetMboAsync_UnrecognizedError422_ThrowsDatabentoHttpException()
        {
            string errorBody = "{\"detail\":{\"case\":\"symbology_invalid_request\",\"message\":\"none resolved\"}}";
            using DatabentoHistoricalJsonClient client = BuildClientWithStatusCode(HttpStatusCode.UnprocessableEntity, errorBody);

            await Assert.ThrowsExceptionAsync<DatabentoHttpException>(() =>
                client.GetMboAsync(AnyDataset, AnySymbol, AnyStart, AnyEnd));
        }

        // =====================================================================
        // Error: an unparseable record throws instead of being silently dropped
        // =====================================================================

        [TestMethod]
        public async Task GetCbbo1mAsync_UnparseableRecord_ThrowsDatabentoException()
        {
            // A record whose numeric field cannot be parsed is a real error, not "no data". It must
            // surface as an exception rather than being silently skipped, which previously caused the
            // client to return zero rows for responses that actually contained data.
            string json = "{" + MakeHeader(rtype: 193) + ",\"side\":\"N\",\"price\":\"not_a_number\",\"size\":1,\"flags\":200}";

            using DatabentoHistoricalJsonClient client = BuildClient(json);

            await Assert.ThrowsExceptionAsync<DatabentoException>(() =>
                client.GetCbbo1mAsync(AnyDataset, AnySymbol, AnyStart, AnyEnd));
        }

        [TestMethod]
        public async Task GetCbbo1mAsync_MalformedJsonArray_ThrowsDatabentoException()
        {
            // a response read whole as a JSON array fails as a malformed line does
            string json = "[{" + MakeHeader(rtype: 193) + ",\"side\":\"N\",\"size\":1},{\"hd\":";

            using DatabentoHistoricalJsonClient client = BuildClient(json);

            await Assert.ThrowsExceptionAsync<DatabentoException>(() =>
                client.GetCbbo1mAsync(AnyDataset, AnySymbol, AnyStart, AnyEnd));
        }

        // =====================================================================
        // Regression: string-encoded numeric fields parse (offline, runs in CI)
        // =====================================================================

        [TestMethod]
        public async Task GetCbbo1mAsync_StringEncodedPrice_ParsesIntoNumericField()
        {
            // The headline regression (#19): with pretty_px=true the API returns prices as JSON
            // strings ("price":"4.000000000"). They must read into the numeric DTO properties and the
            // record must survive — previously the whole response collapsed to zero records.
            string level = "{\"bid_px\":\"3.700000000\",\"ask_px\":\"3.900000000\",\"bid_sz\":185,\"ask_sz\":147,\"bid_pb\":0,\"ask_pb\":0}";
            string json = "{" + MakeHeader(rtype: 193) + ",\"side\":\"N\",\"price\":\"4.000000000\",\"size\":18,\"flags\":200,"
                + "\"ts_recv\":\"2023-11-08T14:31:00.000000000Z\",\"levels\":[" + level + "]}";

            using DatabentoHistoricalJsonClient client = BuildClient(json);
            CbboRecordJson[] records = await client.GetCbbo1mAsync(AnyDataset, AnySymbol, AnyStart, AnyEnd);

            Assert.AreEqual(1, records.Length);
            Assert.IsTrue(records[0].Price.HasValue);
            Assert.AreEqual(4.0, records[0].Price.Value);
            Assert.IsNotNull(records[0].Level1);
            Assert.AreEqual(3.7, records[0].Level1.BidPrice);
        }
        // =====================================================================
        // map_symbols
        // =====================================================================

        [TestMethod]
        public async Task GetCbbo1mAsync_SingleSymbol_DoesNotRequestMapSymbols()
        {
            // The caller already knows the symbol, and map_symbols repeats it on every record rather
            // than sending it once - so asking for it here is pure payload for no information.
            using DatabentoHistoricalJsonClient client = BuildClientCapturingForms(string.Empty, out List<Dictionary<string, string>> forms);
            await client.GetCbbo1mAsync(AnyDataset, AnySymbol, AnyStart, AnyEnd);

            Assert.AreEqual(1, forms.Count);
            Assert.AreEqual("SPY", forms[0]["symbols"]);
            Assert.IsFalse(forms[0].ContainsKey("map_symbols"));
        }

        [TestMethod]
        public async Task GetCbbo1mAsync_SeveralSymbols_RequestsMapSymbols()
        {
            // The response interleaves the symbols, so without this each record could only be attributed
            // by resolving instrument ids through a second symbology call.
            using DatabentoHistoricalJsonClient client = BuildClientCapturingForms(string.Empty, out List<Dictionary<string, string>> forms);
            await client.GetCbbo1mAsync(AnyDataset, new[] { "SPY", "QQQ" }, AnyStart, AnyEnd);

            Assert.AreEqual(1, forms.Count);
            Assert.AreEqual("true", forms[0]["map_symbols"]);
        }

        [TestMethod]
        public async Task GetCbbo1mAsync_AllSymbols_RequestsMapSymbols()
        {
            // One entry, but it stands for the whole dataset - so the response is multi-symbol.
            using DatabentoHistoricalJsonClient client = BuildClientCapturingForms(string.Empty, out List<Dictionary<string, string>> forms);
            await client.GetCbbo1mAsync(AnyDataset, new[] { "ALL_SYMBOLS" }, AnyStart, AnyEnd);

            Assert.AreEqual(1, forms.Count);
            Assert.AreEqual("true", forms[0]["map_symbols"]);
        }

        [TestMethod]
        public async Task GetCbbo1mAsync_AllSymbolsThroughTheSingleSymbolOverload_RequestsMapSymbols()
        {
            // The single-symbol overload wraps its argument into a one-element list, so ALL_SYMBOLS has to
            // be recognized there too - it is one entry that stands for the whole dataset.
            using DatabentoHistoricalJsonClient client = BuildClientCapturingForms(string.Empty, out List<Dictionary<string, string>> forms);
            await client.GetCbbo1mAsync(AnyDataset, "ALL_SYMBOLS", AnyStart, AnyEnd);

            Assert.AreEqual(1, forms.Count);
            Assert.AreEqual("true", forms[0]["map_symbols"]);
        }

        [TestMethod]
        public async Task GetCbbo1mAsync_AllSymbolsMixedWithAnother_RequestsMapSymbols()
        {
            // ALL_SYMBOLS is documented as the sole entry, but a list carrying it alongside another symbol
            // is still multi-symbol, so the records must name themselves either way.
            using DatabentoHistoricalJsonClient client = BuildClientCapturingForms(string.Empty, out List<Dictionary<string, string>> forms);
            await client.GetCbbo1mAsync(AnyDataset, new[] { "SPY", "ALL_SYMBOLS" }, AnyStart, AnyEnd);

            Assert.AreEqual(1, forms.Count);
            Assert.AreEqual("true", forms[0]["map_symbols"]);
        }

        [TestMethod]
        public async Task GetOhlcv1mAsync_SeveralSymbols_RequestsMapSymbols()
        {
            // The rule lives in the shared form builder, so it holds for every timeseries schema.
            using DatabentoHistoricalJsonClient client = BuildClientCapturingForms(string.Empty, out List<Dictionary<string, string>> forms);
            await client.GetOhlcv1mAsync(AnyDataset, new[] { "SPY", "QQQ" }, AnyStart, AnyEnd);

            Assert.AreEqual(1, forms.Count);
            Assert.AreEqual("true", forms[0]["map_symbols"]);
        }

        [TestMethod]
        public async Task GetCbbo1mAsync_ResponseCarriesSymbol_PopulatesIt()
        {
            string level = "{\"bid_px\":\"3.70\",\"ask_px\":\"3.90\",\"bid_sz\":185,\"ask_sz\":147,\"bid_pb\":0,\"ask_pb\":0}";
            string json = "{" + MakeHeader(rtype: 193) + ",\"side\":\"N\",\"price\":\"4.00\",\"size\":18,\"flags\":200,"
                + "\"ts_recv\":\"2023-11-08T14:31:00.000000000Z\",\"levels\":[" + level + "],\"symbol\":\"QQQ\"}";

            using DatabentoHistoricalJsonClient client = BuildClient(json);
            CbboRecordJson[] records = await client.GetCbbo1mAsync(AnyDataset, new[] { "SPY", "QQQ" }, AnyStart, AnyEnd);

            Assert.AreEqual(1, records.Length);
            Assert.AreEqual("QQQ", records[0].Symbol);
        }

        [TestMethod]
        public async Task GetCbbo1mAsync_SingleSymbol_TakesTheRequestedSymbol()
        {
            // A single-symbol request never asks for the field, so every record gets the symbol requested, as the DBN
            // client's symbol mappings would give it.
            string level = "{\"bid_px\":\"3.70\",\"ask_px\":\"3.90\",\"bid_sz\":185,\"ask_sz\":147,\"bid_pb\":0,\"ask_pb\":0}";
            string json = "{" + MakeHeader(rtype: 193) + ",\"side\":\"N\",\"price\":\"4.00\",\"size\":18,\"flags\":200,"
                + "\"ts_recv\":\"2023-11-08T14:31:00.000000000Z\",\"levels\":[" + level + "]}";

            using DatabentoHistoricalJsonClient client = BuildClient(json);
            CbboRecordJson[] records = await client.GetCbbo1mAsync(AnyDataset, AnySymbol, AnyStart, AnyEnd);

            Assert.AreEqual(1, records.Length);
            Assert.AreEqual(AnySymbol, records[0].Symbol);
        }

        [TestMethod]
        public async Task GetOhlcv1mAsync_SingleSymbol_TakesTheRequestedSymbol()
        {
            string json = "{" + MakeHeader(rtype: 33) + ",\"open\":\"1.00\",\"high\":\"2.00\",\"low\":\"0.50\",\"close\":\"1.50\",\"volume\":10}";

            using DatabentoHistoricalJsonClient client = BuildClient(json);
            OhlcvRecordJson[] records = await client.GetOhlcv1mAsync(AnyDataset, AnySymbol, AnyStart, AnyEnd);

            Assert.AreEqual(AnySymbol, records[0].Symbol);
        }

        [TestMethod]
        public async Task GetTradesAsync_SingleSymbol_TakesTheRequestedSymbol()
        {
            string json = "{" + MakeHeader(rtype: 0) + ",\"price\":\"4.00\",\"size\":1,\"action\":\"T\",\"side\":\"N\",\"flags\":0,\"depth\":0,"
                + "\"ts_recv\":\"2023-11-08T14:31:00.000000000Z\",\"ts_in_delta\":0,\"sequence\":1}";

            using DatabentoHistoricalJsonClient client = BuildClient(json);
            TradeRecordJson[] records = await client.GetTradesAsync(AnyDataset, AnySymbol, AnyStart, AnyEnd);

            Assert.AreEqual(AnySymbol, records[0].Symbol);
        }

        [TestMethod]
        public async Task GetCbbo1mAsync_AllSymbolsResponseWithoutSymbol_LeavesItNull()
        {
            // ALL_SYMBOLS names no one symbol, so a record the response leaves unmapped stays without one
            string level = "{\"bid_px\":\"3.70\",\"ask_px\":\"3.90\",\"bid_sz\":185,\"ask_sz\":147,\"bid_pb\":0,\"ask_pb\":0}";
            string json = "{" + MakeHeader(rtype: 193) + ",\"side\":\"N\",\"price\":\"4.00\",\"size\":18,\"flags\":200,"
                + "\"ts_recv\":\"2023-11-08T14:31:00.000000000Z\",\"levels\":[" + level + "]}";

            using DatabentoHistoricalJsonClient client = BuildClient(json);
            CbboRecordJson[] records = await client.GetCbbo1mAsync(AnyDataset, "ALL_SYMBOLS", AnyStart, AnyEnd);

            Assert.IsNull(records[0].Symbol);
        }

        // =====================================================================
        // Actions
        // =====================================================================

        [TestMethod]
        public async Task GetMbp1Async_CancelAndNoneActions_ReadAsSuch()
        {
            string level = "{\"bid_px\":\"419.49\",\"ask_px\":\"419.51\",\"bid_sz\":10,\"ask_sz\":5,\"bid_ct\":1,\"ask_ct\":2}";
            string cancel = "{" + MakeHeader(rtype: 1) + ",\"price\":\"419.50\",\"size\":100,\"action\":\"C\",\"side\":\"A\","
                + "\"flags\":0,\"depth\":0,\"ts_recv\":\"2022-05-16T13:30:00.000000100Z\",\"ts_in_delta\":50,\"sequence\":1,\"levels\":[" + level + "]}";
            string none = cancel.Replace("\"action\":\"C\"", "\"action\":\"N\"", StringComparison.Ordinal);

            using DatabentoHistoricalJsonClient client = BuildClient(cancel + "\n" + none);
            Mbp1RecordJson[] records = await client.GetMbp1Async(AnyDataset, AnySymbol, AnyStart, AnyEnd);

            Assert.AreEqual(OrderBookAction.Cancel, records[0].Action);
            Assert.AreEqual(OrderBookAction.None, records[1].Action);
        }

        // =====================================================================
        // Batch
        // =====================================================================

        [TestMethod]
        public async Task GetBatchJobDetailsAsync_LiveResponse_MapsIdSymbolsAndSizes()
        {
            // a live batch.get_job_details response: the ID is "id", and symbols arrive comma-joined in one string
            string json = "{\"id\":\"XNAS-20261007-QNNA8K8TYH\",\"user_id\":\"USER\",\"bill_id\":null,\"cost_usd\":1.56462193e-6,"
                + "\"dataset\":\"XNAS.ITCH\",\"symbols\":\"SPY,QQQ\",\"stype_in\":\"raw_symbol\",\"stype_out\":\"instrument_id\","
                + "\"schema\":\"ohlcv-1d\",\"start\":\"2024-05-01T00:00:00.000000000Z\",\"end\":\"2024-05-02T00:00:00.000000000Z\","
                + "\"limit\":null,\"encoding\":\"json\",\"compression\":null,\"pretty_px\":false,\"pretty_ts\":false,\"map_symbols\":false,"
                + "\"split_symbols\":false,\"split_duration\":\"day\",\"split_size\":null,\"packaging\":null,\"delivery\":\"download\","
                + "\"record_count\":1,\"billed_size\":56,\"actual_size\":56,\"package_size\":3359,\"state\":\"done\","
                + "\"ts_received\":\"2026-10-07T15:27:59.842454000Z\",\"ts_queued\":\"2026-10-07T15:32:20.205087000Z\","
                + "\"ts_process_start\":\"2026-10-07T15:32:41.530682000Z\",\"ts_process_done\":\"2026-10-07T15:32:52.567753000Z\","
                + "\"ts_expiration\":\"2026-11-06T15:40:00.000000000Z\",\"progress\":100}";

            using DatabentoHistoricalJsonClient client = BuildClient(json);
            BatchJob job = await client.GetBatchJobDetailsAsync("XNAS-20261007-QNNA8K8TYH");

            Assert.AreEqual("XNAS-20261007-QNNA8K8TYH", job.JobId);
            CollectionAssert.AreEqual(new[] { "SPY", "QQQ" }, job.Symbols);
            Assert.AreEqual(1.56462193e-6m, job.CostUsd);
            Assert.AreEqual("download", job.Delivery);
            Assert.AreEqual(3359L, job.PackageSize);
            Assert.AreEqual(100, job.Progress);
        }

        [TestMethod]
        public async Task ListBatchFilesAsync_LiveResponse_ReadsTheNestedUrls()
        {
            string json = "[{\"filename\":\"manifest.json\",\"size\":1925,\"hash\":\"sha256:ada9\","
                + "\"urls\":{\"https\":\"https://api.databento.com/v0/batch/download/U/J/manifest.json\",\"ftp\":\"ftp://ftp.databento.com/U/J/manifest.json\"}}]";

            using DatabentoHistoricalJsonClient client = BuildClient(json);
            BatchFile file = (await client.ListBatchFilesAsync("J"))[0];

            Assert.AreEqual("https://api.databento.com/v0/batch/download/U/J/manifest.json", file.HttpsUrl);
            Assert.AreEqual("ftp://ftp.databento.com/U/J/manifest.json", file.FtpUrl);
        }

        [TestMethod]
        public async Task ListBatchJobsAsync_NoFilter_SendsNoQuery()
        {
            using DatabentoHistoricalJsonClient client = BuildClientCapturingRequest("[]", out List<HttpRequestMessage> captured);
            await client.ListBatchJobsAsync();

            StringAssert.EndsWith(captured[0].RequestUri.ToString(), "batch.list_jobs");
        }

        [TestMethod]
        public async Task ListBatchJobsAsync_ObsoleteOverload_SendsTheStateAsStatesAndNoDataset()
        {
            using DatabentoHistoricalJsonClient client = BuildClientCapturingRequest("[]", out List<HttpRequestMessage> captured);
#pragma warning disable CS0618 // the obsolete overload's forwarding is what is under test
            await client.ListBatchJobsAsync("XNAS.ITCH", "done");
            await client.ListBatchJobsAsync("XNAS.ITCH");
#pragma warning restore CS0618

            StringAssert.EndsWith(captured[0].RequestUri.ToString(), "batch.list_jobs?states=done");
            StringAssert.EndsWith(captured[1].RequestUri.ToString(), "batch.list_jobs");
        }

        [TestMethod]
        public async Task ListBatchJobsAsync_States_SendsThemAsStates()
        {
            // the API ignores "state" and has no dataset filter
            using DatabentoHistoricalJsonClient client = BuildClientCapturingRequest("[]", out List<HttpRequestMessage> captured);
            await client.ListBatchJobsAsync(new[] { "queued", "done" }, new DateTimeOffset(2026, 10, 1, 0, 0, 0, TimeSpan.Zero));

            string requestUri = WebUtility.UrlDecode(captured[0].RequestUri.ToString());
            StringAssert.Contains(requestUri, "batch.list_jobs?states=queued,done&since=2026-10-01T00:00:00Z");
        }

        [TestMethod]
        public async Task SubmitBatchJobAsync_SplitOptions_SendsThemInTheForm()
        {
            using DatabentoHistoricalJsonClient client = BuildClientCapturingForms(SubmittedJobJson, out List<Dictionary<string, string>> forms);
            await client.SubmitBatchJobAsync(new BatchJobRequest
            {
                Dataset = Datasets.XnasItch,
                Symbols = new[] { "SPY", "QQQ" },
                Schema = Schema.Trades,
                StartUtc = BatchStart,
                EndUtc = BatchEnd,
                Encoding = BatchEncoding.Json,
                Compression = BatchCompression.None,
                MapSymbols = true,
                SplitDuration = BatchSplitDuration.Week,
                SplitSymbols = true,
                SplitSize = 2_000_000_000,
            });

            Dictionary<string, string> form = forms.Single();
            Assert.AreEqual("week", form["split_duration"]);
            Assert.AreEqual("true", form["split_symbols"]);
            Assert.AreEqual("2000000000", form["split_size"]);
            Assert.AreEqual("SPY,QQQ", form["symbols"]);
            Assert.AreEqual("json", form["encoding"]);
            Assert.AreEqual("none", form["compression"]);
            Assert.AreEqual("true", form["map_symbols"]);
        }

        [TestMethod]
        public async Task SubmitBatchJobAsync_NoSplitOptions_LeavesThemToTheApi()
        {
            using DatabentoHistoricalJsonClient client = BuildClientCapturingForms(SubmittedJobJson, out List<Dictionary<string, string>> forms);
            await client.SubmitBatchJobAsync(new BatchJobRequest
            {
                Dataset = Datasets.XnasItch,
                Symbols = new[] { "SPY" },
                Schema = Schema.Trades,
                StartUtc = BatchStart,
                EndUtc = BatchEnd,
            });

            CollectionAssert.AreEquivalent(BeforeSplitOptions, forms.Single().Keys.ToArray());

            // a request left at its defaults asks for what the positional overloads' defaults ask for: DBN, zstd-compressed
            Assert.AreEqual("dbn", forms.Single()["encoding"]);
            Assert.AreEqual("zstd", forms.Single()["compression"]);
        }

        // the API's own values for each, as Databento's clients send them
        [TestMethod]
        [DataRow(BatchEncoding.Dbn, "dbn")]
        [DataRow(BatchEncoding.Csv, "csv")]
        [DataRow(BatchEncoding.Json, "json")]
        public async Task SubmitBatchJobAsync_Encoding_SendsTheApiValue(BatchEncoding encoding, string sent)
        {
            Dictionary<string, string> form = await SubmitAsync(ValidRequest(r => r.Encoding = encoding));
            Assert.AreEqual(sent, form["encoding"]);
        }

        [TestMethod]
        [DataRow(BatchCompression.None, "none")]
        [DataRow(BatchCompression.Zstd, "zstd")]
        public async Task SubmitBatchJobAsync_Compression_SendsTheApiValue(BatchCompression compression, string sent)
        {
            Dictionary<string, string> form = await SubmitAsync(ValidRequest(r => r.Compression = compression));
            Assert.AreEqual(sent, form["compression"]);
        }

        [TestMethod]
        [DataRow(BatchSplitDuration.Day, "day")]
        [DataRow(BatchSplitDuration.Week, "week")]
        [DataRow(BatchSplitDuration.Month, "month")]
        [DataRow(BatchSplitDuration.Year, "year")]
        [DataRow(BatchSplitDuration.None, "none")]
        public async Task SubmitBatchJobAsync_SplitDuration_SendsTheApiValue(BatchSplitDuration splitDuration, string sent)
        {
            Dictionary<string, string> form = await SubmitAsync(ValidRequest(r => r.SplitDuration = splitDuration));
            Assert.AreEqual(sent, form["split_duration"]);
        }

        [TestMethod]
        public async Task SubmitBatchJobAsync_EveryEnumValue_IsSent()
        {
            // a value added to an enum without its API value would fail every request that uses it
            foreach(BatchEncoding encoding in Enum.GetValues<BatchEncoding>())
            {
                Assert.IsFalse(string.IsNullOrEmpty((await SubmitAsync(ValidRequest(r => r.Encoding = encoding)))["encoding"]), encoding.ToString());
            }

            foreach(BatchCompression compression in Enum.GetValues<BatchCompression>())
            {
                Assert.IsFalse(string.IsNullOrEmpty((await SubmitAsync(ValidRequest(r => r.Compression = compression)))["compression"]), compression.ToString());
            }

            foreach(BatchSplitDuration splitDuration in Enum.GetValues<BatchSplitDuration>())
            {
                Assert.IsFalse(string.IsNullOrEmpty((await SubmitAsync(ValidRequest(r => r.SplitDuration = splitDuration)))["split_duration"]), splitDuration.ToString());
            }
        }

        [TestMethod]
        public async Task SubmitBatchJobAsync_UndefinedEnumValue_ThrowsBeforeSending()
        {
            using DatabentoHistoricalJsonClient client = BuildClientCapturingForms(SubmittedJobJson, out List<Dictionary<string, string>> forms);

            ArgumentOutOfRangeException encoding = await Assert.ThrowsExceptionAsync<ArgumentOutOfRangeException>(
                () => client.SubmitBatchJobAsync(ValidRequest(r => r.Encoding = (BatchEncoding)99)));
            ArgumentOutOfRangeException compression = await Assert.ThrowsExceptionAsync<ArgumentOutOfRangeException>(
                () => client.SubmitBatchJobAsync(ValidRequest(r => r.Compression = (BatchCompression)99)));
            ArgumentOutOfRangeException splitDuration = await Assert.ThrowsExceptionAsync<ArgumentOutOfRangeException>(
                () => client.SubmitBatchJobAsync(ValidRequest(r => r.SplitDuration = (BatchSplitDuration)99)));

            Assert.AreEqual(0, forms.Count);
            Assert.AreEqual("request", encoding.ParamName);
            Assert.AreEqual("request", compression.ParamName);
            Assert.AreEqual("request", splitDuration.ParamName);
            StringAssert.Contains(encoding.Message, "Encoding");
        }

        [TestMethod]
        [DataRow(true, false, false)]
        [DataRow(false, true, false)]
        [DataRow(false, false, true)]
        public async Task SubmitBatchJobAsync_PositionalArguments_SendTheFormTheySentBefore(bool prettyPx, bool prettyTs, bool mapSymbols)
        {
            using DatabentoHistoricalJsonClient client = BuildClientCapturingForms(SubmittedJobJson, out List<Dictionary<string, string>> forms);
            await client.SubmitBatchJobAsync(Datasets.XnasItch, new[] { "SPY", "QQQ" }, Schema.Trades, BatchStart, BatchEnd, "json", "none", prettyPx, prettyTs, mapSymbols);

            Dictionary<string, string> expected = new Dictionary<string, string>
            {
                ["dataset"] = "XNAS.ITCH",
                ["symbols"] = "SPY,QQQ",
                ["schema"] = "trades",
                ["start"] = "2022-05-16T13:30:00Z",
                ["end"] = "2022-05-16T13:31:00Z",
                ["encoding"] = "json",
                ["compression"] = "none",
                ["pretty_px"] = prettyPx ? "true" : "false",
                ["pretty_ts"] = prettyTs ? "true" : "false",
                ["map_symbols"] = mapSymbols ? "true" : "false",
            };
            CollectionAssert.AreEquivalent(expected.ToArray(), forms.Single().ToArray());
        }

        [TestMethod]
        [DataRow("JSON", "Zstd")]
        [DataRow("parquet", "gzip")]
        [DataRow(null, null)]
        public async Task SubmitBatchJobAsync_PositionalStringsNoEnumHolds_AreSentAsGiven(string encoding, string compression)
        {
            // the positional overloads pass their strings through, so a value only the API knows (or doesn't) still goes out as given
            using DatabentoHistoricalJsonClient client = BuildClientCapturingForms(SubmittedJobJson, out List<Dictionary<string, string>> forms);
            await client.SubmitBatchJobAsync(Datasets.XnasItch, new[] { "SPY" }, Schema.Trades, BatchStart, BatchEnd, encoding, compression);

            Assert.AreEqual(encoding ?? string.Empty, forms.Single()["encoding"]);
            Assert.AreEqual(compression ?? string.Empty, forms.Single()["compression"]);
        }

        [TestMethod]
        public async Task SubmitBatchJobAsync_PositionalDefaults_SendDbnZstdAndNoSplitOptions()
        {
            using DatabentoHistoricalJsonClient client = BuildClientCapturingForms(SubmittedJobJson, out List<Dictionary<string, string>> forms);
            await client.SubmitBatchJobAsync(Datasets.XnasItch, new[] { "SPY" }, Schema.Trades, BatchStart, BatchEnd);

            Dictionary<string, string> form = forms.Single();
            CollectionAssert.AreEquivalent(BeforeSplitOptions, form.Keys.ToArray());
            Assert.AreEqual("dbn", form["encoding"]);
            Assert.AreEqual("zstd", form["compression"]);
            Assert.AreEqual("false", form["map_symbols"]);
        }

        [TestMethod]
        public async Task SubmitBatchJobAsync_PositionalArgumentsWithoutDatasetOrSymbol_NameTheArgument()
        {
            using DatabentoHistoricalJsonClient client = BuildClientCapturingForms(SubmittedJobJson, out List<Dictionary<string, string>> forms);

            ArgumentException noDataset = await Assert.ThrowsExceptionAsync<ArgumentException>(
                () => client.SubmitBatchJobAsync(" ", new[] { "SPY" }, Schema.Trades, BatchStart, BatchEnd));
            ArgumentException noSymbol = await Assert.ThrowsExceptionAsync<ArgumentException>(
                () => client.SubmitBatchJobAsync(Datasets.XnasItch, Array.Empty<string>(), Schema.Trades, BatchStart, BatchEnd));

            Assert.AreEqual("dataset", noDataset.ParamName);
            Assert.AreEqual("symbols", noSymbol.ParamName);
            Assert.AreEqual(0, forms.Count);
        }

        [TestMethod]
        public void SubmitBatchJob_Sync_SendsTheSplitOptions()
        {
            using DatabentoHistoricalJsonClient client = BuildClientCapturingForms(SubmittedJobJson, out List<Dictionary<string, string>> forms);
            BatchJob job = client.SubmitBatchJob(new BatchJobRequest
            {
                Dataset = Datasets.XnasItch,
                Symbols = new[] { "SPY", "QQQ" },
                Schema = Schema.Trades,
                StartUtc = BatchStart,
                EndUtc = BatchEnd,
                SplitDuration = BatchSplitDuration.None,
            });

            Assert.AreEqual("none", forms.Single()["split_duration"]);
            Assert.AreEqual("XNAS-20261123-ABCDEFGHIJ", job.JobId);
        }

        [TestMethod]
        public async Task SubmitBatchJobAsync_SubmittedJob_ReadsItsSplitOptions()
        {
            using DatabentoHistoricalJsonClient client = BuildClient(SubmittedJobJson);
            BatchJob job = await client.SubmitBatchJobAsync(new BatchJobRequest
            {
                Dataset = Datasets.XnasItch,
                Symbols = new[] { "SPY", "QQQ" },
                Schema = Schema.Trades,
                StartUtc = BatchStart,
                EndUtc = BatchEnd,
            });

            Assert.AreEqual("week", job.SplitDuration);
            Assert.IsTrue(job.SplitSymbols);
            Assert.AreEqual(2_000_000_000L, job.SplitSize);
        }

        [TestMethod]
        public async Task SubmitBatchJobAsync_InvalidRequest_ThrowsBeforeSending()
        {
            using DatabentoHistoricalJsonClient client = BuildClientCapturingForms(SubmittedJobJson, out List<Dictionary<string, string>> forms);

            await Assert.ThrowsExceptionAsync<ArgumentNullException>(() => client.SubmitBatchJobAsync((BatchJobRequest)null));
            await Assert.ThrowsExceptionAsync<ArgumentException>(() => client.SubmitBatchJobAsync(new BatchJobRequest
            {
                Dataset = Datasets.XnasItch,
                Schema = Schema.Trades,
                StartUtc = BatchStart,
                EndUtc = BatchEnd,
            }));
            Assert.AreEqual(0, forms.Count);
        }

        // =====================================================================
        // Symbology
        // =====================================================================

        [TestMethod]
        public async Task ResolveSymbolsAsync_SeveralSymbols_SendsThemInOneCommaJoinedField()
        {
            // symbology.resolve keeps only the last of repeated "symbols" fields, so every symbol has to travel in one field
            List<string> capturedBodies = new List<string>();
            Mock<IHttpTransport> transport = new Mock<IHttpTransport>(MockBehavior.Strict);
            transport
                .Setup(t => t.SendAsync(It.IsAny<HttpRequestMessage>(), It.IsAny<CancellationToken>()))
                .Callback<HttpRequestMessage, CancellationToken>((request, _) => capturedBodies.Add(request.Content.ReadAsStringAsync().GetAwaiter().GetResult()))
                .ReturnsAsync(() => new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("{\"result\":{}}", Encoding.UTF8, "application/json"),
                });
            transport.Setup(t => t.Dispose());

            using DatabentoHistoricalJsonClient client = new DatabentoHistoricalJsonClient(new DatabentoHistoricalOptions { ApiKey = AnyApiKey }, transport.Object);
            await client.ResolveSymbolsAsync(new SymbologyRequest
            {
                Dataset = Datasets.OpraPillar,
                Symbols = new[] { "SPXW  140207C01275000", "SPXW  140207P02050000" },
                StartDate = "2014-02-07",
                EndDate = "2014-02-08",
            });

            Assert.AreEqual(1, capturedBodies.Count);
            string[] symbolFields = Array.FindAll(capturedBodies[0].Split('&'), field => field.StartsWith("symbols=", StringComparison.Ordinal));
            Assert.AreEqual(1, symbolFields.Length);
            Assert.AreEqual("SPXW  140207C01275000,SPXW  140207P02050000", WebUtility.UrlDecode(symbolFields[0].Substring("symbols=".Length)));
        }

        [TestMethod]
        public async Task ResolveSymbolsAsync_IntervalsAsTheApiSendsThem_MapTheirSymbolAndDates()
        {
            // a live symbology.resolve response: each interval is {"d0","d1","s"}, not named after the request's fields
            string json = "{\"result\":{\"SPY   220520P00450000\":[{\"d0\":\"2021-10-27\",\"d1\":\"2022-05-21\",\"s\":\"240846\"}]},"
                + "\"symbols\":[\"SPY   220520P00450000\"],\"stype_in\":\"raw_symbol\",\"stype_out\":\"instrument_id\","
                + "\"start_date\":\"2016-05-20\",\"end_date\":\"2022-05-21\",\"partial\":[\"SPY   220520P00450000\"],\"not_found\":[],"
                + "\"message\":\"Partially resolved\",\"status\":1}";

            using DatabentoHistoricalJsonClient client = BuildClient(json);
            SymbologyResolution resolution = await client.ResolveSymbolsAsync(new SymbologyRequest
            {
                Dataset = Datasets.OpraPillar,
                Symbols = new[] { "SPY   220520P00450000" },
                StartDate = "2016-05-20",
                EndDate = "2022-05-21",
            });

            MappedSymbol[] intervals = resolution.Result["SPY   220520P00450000"];
            Assert.AreEqual(1, intervals.Length);
            Assert.AreEqual("240846", intervals[0].Symbol);
            Assert.AreEqual("2021-10-27", intervals[0].StartDate);
            Assert.AreEqual("2022-05-21", intervals[0].EndDate);
            Assert.AreEqual("Partially resolved", resolution.Message);
            Assert.AreEqual(1, resolution.Status);
        }
    }
}
