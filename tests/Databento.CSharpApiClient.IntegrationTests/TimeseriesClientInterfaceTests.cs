// Ignore Spelling: Databento Mbo Mbp Tbbo Cmbp Dbn Json

using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

using Databento.CSharpApiClient.DataModel;
using Databento.CSharpApiClient.Exceptions;

using Xunit;

namespace Databento.CSharpApiClient.IntegrationTests
{
    /// <summary>
    /// For each call of <see cref="IDatabentoTimeseriesClient"/> on MBO, MBP-1, MBP-10, TBBO, CMBP-1, imbalance, status and definition records, the same request through both clients gives records
    /// that read the same on every member of the record interface, the symbol included, so the DBN records find their symbol in the stream's mappings as the JSON records are given it.
    /// </summary>
    public class TimeseriesClientInterfaceTests : IntegrationTestBase
    {
        private const string OpraPut = "SPY   240501P00501000";

        private const string DefinitionLegs = "LegCount,LegIndex,LegInstrumentId,LegRawSymbol,LegInstrumentClass,LegSide,LegPrice,LegDelta,"
            + "LegRatioPriceNumerator,LegRatioPriceDenominator,LegRatioQtyNumerator,LegRatioQtyDenominator,LegUnderlyingId";

        private const string DefinitionV1Only = "TradingReferencePrice,TradingReferenceDate,MdSecurityTradingStatus,SettlementPriceType";

        [SkippableTheory]
        [InlineData("GetMboAsync", Datasets.XnasItch, "SPY", "2022-05-16T13:30:00Z", "2022-05-16T13:30:02Z", "")]
        [InlineData("GetMbp1Async", Datasets.XnasItch, "SPY", "2022-05-16T13:30:00Z", "2022-05-16T13:30:02Z", "")]
        [InlineData("GetMbp10Async", Datasets.XnasItch, "SPY", "2022-05-16T13:30:00Z", "2022-05-16T13:30:01Z", "")]
        [InlineData("GetTbboAsync", Datasets.XnasItch, "SPY", "2022-05-16T13:30:00Z", "2022-05-16T13:31:00Z", "")]
        [InlineData("GetCmbp1Async", Datasets.OpraPillar, OpraPut, "2024-05-01T14:00:00Z", "2024-05-01T14:01:00Z", "")]
        [InlineData("GetImbalanceAsync", Datasets.XnasItch, "SPY", "2024-05-01T19:55:00Z", "2024-05-01T20:00:00Z", "")]
        [InlineData("GetStatusAsync", Datasets.XnasItch, "SPY", "2022-05-16T00:00:00Z", "2022-05-17T00:00:00Z", "")]
        [InlineData("GetDefinitionsAsync", Datasets.OpraPillar, "SPXW  220207C04295000", "2022-02-07T00:00:00Z", "2022-02-08T00:00:00Z", DefinitionLegs)]
        [InlineData("GetDefinitionsAsync", Datasets.GlbxMdp3, "ESH4 P3350", "2024-03-15T00:00:00Z", "2024-03-16T00:00:00Z", DefinitionV1Only)]
        public async Task BothClients_SameRequestThroughTheInterface_ReadTheSameOnEveryMember(string method, string dataset, string symbol, string start, string end, string ignored)
        {
            this.SkipIfNoApiKey();
            using IDatabentoTimeseriesClient binaryClient = this.CreateBinaryClient();
            using IDatabentoTimeseriesClient jsonClient = this.CreateJsonClient();
            DateTimeOffset startUtc = DateTimeOffset.Parse(start, CultureInfo.InvariantCulture);
            DateTimeOffset endUtc = DateTimeOffset.Parse(end, CultureInfo.InvariantCulture);
            MethodInfo call = typeof(IDatabentoTimeseriesClient).GetMethod(method);
            Assert.True(call != null, "IDatabentoTimeseriesClient has no " + method);

            IList dbnRecords;
            IList jsonRecords;
            try
            {
                dbnRecords = await Fetch(binaryClient, call, dataset, symbol, startUtc, endUtc);
                jsonRecords = await Fetch(jsonClient, call, dataset, symbol, startUtc, endUtc);
            }
            catch(DatabentoHttpException ex)
            {
                SkipIfNoLicense(ex);
                throw;
            }

            Assert.NotEmpty(dbnRecords);
            Assert.Equal(dbnRecords.Count, jsonRecords.Count);
            Type recordInterface = call.ReturnType.GetGenericArguments()[0].GetElementType();
            HashSet<string> skipped = new HashSet<string>(ignored.Split(',', StringSplitOptions.RemoveEmptyEntries), StringComparer.Ordinal);
            List<string> problems = new List<string>();
            for(int i = 0; i < dbnRecords.Count; ++i)
            {
                Compare(recordInterface, dbnRecords[i], jsonRecords[i], "[" + i.ToString(CultureInfo.InvariantCulture) + "]", skipped, problems);
            }

            // one line per kind of disagreement is enough to act on
            List<string> distinct = problems.GroupBy(p => p.Substring(p.IndexOf(' ', StringComparison.Ordinal) + 1)).Select(g => g.First()).ToList();
            Assert.True(distinct.Count == 0, method + " " + dataset + ":" + Environment.NewLine + string.Join(Environment.NewLine, distinct));
            Assert.All(dbnRecords.Cast<IRecord>(), record => Assert.Equal(symbol, record.Symbol));
        }

        private static async Task<IList> Fetch(IDatabentoTimeseriesClient client, MethodInfo call, string dataset, string symbol, DateTimeOffset startUtc, DateTimeOffset endUtc)
        {
            Task task = (Task)call.Invoke(client, new object[] { dataset, new[] { symbol }, startUtc, endUtc, CancellationToken.None });
            await task.ConfigureAwait(false);
            return (IList)task.GetType().GetProperty("Result").GetValue(task);
        }

        // every member of the record interface and of the interfaces it extends, a book's levels item by item
        private static void Compare(Type recordInterface, object dbnRecord, object jsonRecord, string path, HashSet<string> skipped, List<string> problems)
        {
            IEnumerable<PropertyInfo> members = new[] { recordInterface }.Concat(recordInterface.GetInterfaces()).SelectMany(type => type.GetProperties());
            foreach(PropertyInfo member in members.Where(member => !skipped.Contains(member.Name)))
            {
                object dbnValue = member.GetValue(dbnRecord);
                object jsonValue = member.GetValue(jsonRecord);
                if(dbnValue is IReadOnlyList<IBookLevel> dbnLevels && jsonValue is IReadOnlyList<IBookLevel> jsonLevels)
                {
                    if(dbnLevels.Count != jsonLevels.Count)
                    {
                        problems.Add($"{path} {member.Name}: DBN has {dbnLevels.Count} levels, JSON {jsonLevels.Count}");
                        continue;
                    }

                    for(int k = 0; k < dbnLevels.Count; ++k)
                    {
                        Compare(typeof(IBookLevel), dbnLevels[k], jsonLevels[k], $"{path}.{member.Name}[{k}]", skipped, problems);
                    }

                    continue;
                }

                if(!SameValue(dbnValue, jsonValue))
                {
                    problems.Add($"{path} {member.DeclaringType.Name}.{member.Name}: DBN {Show(dbnValue)}, JSON {Show(jsonValue)}");
                }
            }
        }

        // a price the DBN decoder divides out of nanos and one the JSON client parses from decimal text may differ in the last bit
        private static bool SameValue(object dbnValue, object jsonValue)
        {
            if(dbnValue is double dbnNumber && jsonValue is double jsonNumber)
            {
                return Math.Abs(dbnNumber - jsonNumber) <= 1e-9 * Math.Max(1.0, Math.Abs(dbnNumber));
            }

            return Equals(dbnValue, jsonValue);
        }

        private static string Show(object value) => value switch
        {
            null => "null",
            string text => "\"" + text + "\"",
            DateTime time => time.ToString("O", CultureInfo.InvariantCulture),
            _ => Convert.ToString(value, CultureInfo.InvariantCulture),
        };
    }
}
