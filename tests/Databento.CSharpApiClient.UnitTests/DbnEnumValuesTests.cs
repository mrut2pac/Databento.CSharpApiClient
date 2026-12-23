using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;

using Databento.CSharpApiClient.DataModel;
using Databento.CSharpApiClient.DataModel.Dbn;
using Databento.CSharpApiClient.JsonSupport;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Databento.CSharpApiClient.UnitTests
{
    /// <summary>
    /// The enums that mirror DBN's own carry DBN's names and values, as the DBN source (<c>rust/dbn/src/enums.rs</c> in <c>databento/dbn</c>) defines them.
    /// </summary>
    [TestClass]
    public class DbnEnumValuesTests
    {
        [TestMethod]
        public void DbnSType_Values_MatchDbn()
        {
            Dictionary<string, long> expected = new Dictionary<string, long>
            {
                ["InstrumentId"] = 0,
                ["RawSymbol"] = 1,
                ["Smart"] = 2,
                ["Continuous"] = 3,
                ["Parent"] = 4,
                ["NasdaqSymbol"] = 5,
                ["CmsSymbol"] = 6,
                ["Isin"] = 7,
                ["UsCode"] = 8,
                ["BbgCompId"] = 9,
                ["BbgCompTicker"] = 10,
                ["Figi"] = 11,
                ["FigiTicker"] = 12,
                ["ListingId"] = 13,
                ["IssuerId"] = 14,
                ["SecurityId"] = 15,
                ["Null"] = 0xFF,
            };

            AssertEnum<DbnSType>(expected);
        }

        [TestMethod]
        public void RType_Values_MatchDbn()
        {
            Dictionary<string, long> expected = new Dictionary<string, long>
            {
                ["Mbp0"] = 0x00,
                ["Mbp1"] = 0x01,
                ["Mbp10"] = 0x0A,
                ["OhlcvDeprecated"] = 0x11,
                ["Ohlcv1S"] = 0x20,
                ["Ohlcv1M"] = 0x21,
                ["Ohlcv1H"] = 0x22,
                ["Ohlcv1D"] = 0x23,
                ["OhlcvEod"] = 0x24,
                ["Status"] = 0x12,
                ["InstrumentDef"] = 0x13,
                ["Imbalance"] = 0x14,
                ["Error"] = 0x15,
                ["SymbolMapping"] = 0x16,
                ["System"] = 0x17,
                ["Statistics"] = 0x18,
                ["Mbo"] = 0xA0,
                ["Cmbp1"] = 0xB1,
                ["Cbbo1S"] = 0xC0,
                ["Cbbo1M"] = 0xC1,
                ["Tcbbo"] = 0xC2,
                ["Bbo1S"] = 0xC3,
                ["Bbo1M"] = 0xC4,
                ["Tbbo"] = 0xC5,
            };

            AssertEnum<RType>(expected);
        }

        [TestMethod]
        public void LiveSystemCode_Values_MatchDbnSystemCode()
        {
            // DBN's Unset (255) is not a member: the record's Code is null for it
            Dictionary<string, long> expected = new Dictionary<string, long>
            {
                ["Heartbeat"] = 0,
                ["SubscriptionAck"] = 1,
                ["SlowReaderWarning"] = 2,
                ["ReplayCompleted"] = 3,
                ["EndOfInterval"] = 4,
                ["UnsubscribeAck"] = 5,
            };

            AssertEnum<LiveSystemCode>(expected);
        }

        [TestMethod]
        public void LiveErrorCode_Values_MatchDbnErrorCode()
        {
            // DBN's Unset (255) is not a member: the record's Code is null for it
            Dictionary<string, long> expected = new Dictionary<string, long>
            {
                ["AuthFailed"] = 1,
                ["ApiKeyDeactivated"] = 2,
                ["ConnectionLimitExceeded"] = 3,
                ["SymbolResolutionFailed"] = 4,
                ["InvalidSubscription"] = 5,
                ["InternalError"] = 6,
                ["SkippedRecordsAfterSlowReading"] = 7,
                ["ReplayDataAgedOut"] = 8,
            };

            AssertEnum<LiveErrorCode>(expected);
        }

        [TestMethod]
        public void OrderBookAction_Values_MatchDbnAction()
        {
            // DBN's Action, plus the client's own Unknown for an action a JSON record leaves out or one DBN doesn't define
            Dictionary<string, long> expected = new Dictionary<string, long>
            {
                ["Unknown"] = 0,
                ["Add"] = 'A',
                ["Cancel"] = 'C',
                ["Modify"] = 'M',
                ["Clear"] = 'R',
                ["Trade"] = 'T',
                ["Fill"] = 'F',
                ["None"] = 'N',
            };

            AssertEnum<OrderBookAction>(expected);
        }

        [TestMethod]
        [DataRow("\"A\"", OrderBookAction.Add)]
        [DataRow("\"C\"", OrderBookAction.Cancel)]
        [DataRow("\"M\"", OrderBookAction.Modify)]
        [DataRow("\"T\"", OrderBookAction.Trade)]
        [DataRow("\"F\"", OrderBookAction.Fill)]
        [DataRow("\"N\"", OrderBookAction.None)]
        [DataRow("\"D\"", OrderBookAction.Unknown)]
        [DataRow("\"U\"", OrderBookAction.Unknown)]
        public void OrderBookActionConverter_ReadsOnlyDbnActions(string json, OrderBookAction expected)
        {
            JsonSerializerOptions options = new JsonSerializerOptions();
            options.Converters.Add(new OrderBookActionConverter());

            Assert.AreEqual(expected, JsonSerializer.Deserialize<OrderBookAction>(json, options));
        }

        [TestMethod]
        public void OrderBookActionConverter_ClearAction_ReadsAsClear()
        {
            JsonSerializerOptions options = new JsonSerializerOptions();
            options.Converters.Add(new OrderBookActionConverter());

            Assert.AreEqual("Clear", JsonSerializer.Deserialize<OrderBookAction>("\"R\"", options).ToString());
        }

        [TestMethod]
        public void SymbolTypes_Values_AreDbnSymbolTypes()
        {
            // DBN's SType strings, and the aliases its parser accepts
            string[] dbnSymbolTypes =
            {
                "instrument_id", "raw_symbol", "smart", "continuous", "parent", "nasdaq_symbol", "cms_symbol", "isin", "us_code", "bbg_comp_id", "bbg_comp_ticker",
                "figi", "figi_ticker", "listing_id", "issuer_id", "security_id", "product_id", "native", "nasdaq", "cms",
            };

            List<string> notDbn = typeof(SymbolTypes).GetFields(BindingFlags.Public | BindingFlags.Static)
                .Where(field => field.IsLiteral)
                .Select(field => (string)field.GetRawConstantValue())
                .Where(value => !dbnSymbolTypes.Contains(value))
                .ToList();

            CollectionAssert.AreEqual(new List<string>(), notDbn, "Not DBN symbol types: " + string.Join(", ", notDbn));
        }

        [TestMethod]
        public void ReadTbbo_RecordWithDbnV4TbboRType_IsRead()
        {
            byte[] dbnBytes = DbnBinaryBuilder.BuildTbboStream(new TbboSeed { InstrumentId = 42, TsEvent = new DateTimeOffset(2026, 1, 5, 14, 30, 0, TimeSpan.Zero), Price = 1.5 });
            int recordStart = dbnBytes.Length - 80;
            dbnBytes[recordStart + 1] = 0xC5;

            using(MemoryStream dbnStream = new MemoryStream(dbnBytes))
            {
                TbboRecordDbn record = DbnReader.ReadTbbo(dbnStream).Single();

                Assert.AreEqual(42u, record.InstrumentId);
                Assert.AreEqual((byte)0xC5, (byte)record.RecordType);
            }
        }

        private static void AssertEnum<TEnum>(Dictionary<string, long> expected)
            where TEnum : struct, Enum
        {
            Dictionary<string, long> actual = Enum.GetNames<TEnum>()
                .ToDictionary(name => name, name => Convert.ToInt64(Enum.Parse<TEnum>(name), CultureInfo.InvariantCulture));

            List<string> wrong = expected.Keys.Union(actual.Keys)
                .Where(name => !expected.TryGetValue(name, out long expectedValue) || !actual.TryGetValue(name, out long actualValue) || expectedValue != actualValue)
                .OrderBy(name => name, StringComparer.Ordinal)
                .Select(name => string.Format(
                    CultureInfo.InvariantCulture,
                    "{0}: DBN {1}, repo {2}",
                    name,
                    expected.TryGetValue(name, out long expectedValue) ? expectedValue.ToString(CultureInfo.InvariantCulture) : "-",
                    actual.TryGetValue(name, out long actualValue) ? actualValue.ToString(CultureInfo.InvariantCulture) : "-"))
                .ToList();

            CollectionAssert.AreEqual(new List<string>(), wrong, string.Join("; ", wrong));
        }
    }
}
