using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using Databento.CSharpApiClient.DataModel;
using Databento.CSharpApiClient.DataModel.Dbn;
using Databento.CSharpApiClient.DataModel.Symbology;
using Databento.CSharpApiClient.Exceptions;

using Xunit;
using Xunit.Abstractions;

namespace Databento.CSharpApiClient.IntegrationTests
{
    /// <summary>
    /// Live sessions on GLBX.MDP3's gateway, a few seconds each, keeping nothing they read. They need a CME live license: without one they end skipped, as does the mbo test while the license
    /// does not cover mbo. Outside trading hours a session may send only its acknowledgment and mappings, so the tests assert what a session sends whenever it runs.
    /// </summary>
    public class DatabentoLiveClientTests : IntegrationTestBase
    {
        private static readonly TimeSpan ReadFor = TimeSpan.FromSeconds(20);

        private readonly ITestOutputHelper output;

        public DatabentoLiveClientTests(ITestOutputHelper output)
        {
            this.output = output;
        }

        [SkippableFact]
        public async Task Tbbo_FrontEsContract_SendsTheAckTheMappingAndRecordsWithTheSymbol()
        {
            this.SkipIfNoApiKey();
            string contract = await this.FrontEsContractAsync();

            List<IRecord> records = await this.ReadSessionAsync(
                (client, cancellationToken) => client.SubscribeAsync(Schema.Tbbo, SymbolTypes.RawSymbol, new[] { contract }, null, cancellationToken),
                received => received.OfType<TbboRecordDbn>().Any(),
                (client, metadata) =>
                {
                    Assert.Equal((byte)3, metadata.Version);
                    Assert.Equal(Datasets.GlbxMdp3, metadata.Dataset);
                    Assert.False(string.IsNullOrEmpty(client.SessionId));
                });

            Assert.Contains(records, r => r is SystemRecordDbn system && system.Code == LiveSystemCode.SubscriptionAck);
            SymbolMappingRecordDbn mapping = Assert.Single(records.OfType<SymbolMappingRecordDbn>());
            Assert.Equal(DbnSType.RawSymbol, mapping.STypeIn);
            Assert.Equal(contract, mapping.STypeOutSymbol);
            Assert.All(records.OfType<TbboRecordDbn>(), tbbo => Assert.Equal(contract, tbbo.Symbol));
        }

        [SkippableFact]
        public async Task Trades_ParentEsFut_MapsEveryContractToItsRawSymbol()
        {
            this.SkipIfNoApiKey();

            List<IRecord> records = await this.ReadSessionAsync(
                (client, cancellationToken) => client.SubscribeAsync(Schema.Trades, SymbolTypes.Parent, new[] { "ES.FUT" }, null, cancellationToken),
                received => received.OfType<TradeRecordDbn>().Any());

            List<SymbolMappingRecordDbn> mappings = records.OfType<SymbolMappingRecordDbn>().ToList();
            Assert.True(mappings.Select(m => m.STypeOutSymbol).Distinct().Count() > 1, "A parent subscription maps each of its contracts.");
            Assert.All(mappings, m =>
            {
                Assert.Equal(DbnSType.Parent, m.STypeIn);
                Assert.Equal("ES.FUT", m.STypeInSymbol);
                Assert.StartsWith("ES", m.STypeOutSymbol);
            });
            HashSet<string> contracts = mappings.Select(m => m.STypeOutSymbol).ToHashSet();
            Assert.All(records.OfType<TradeRecordDbn>(), trade => Assert.Contains(trade.Symbol, contracts));
        }

        [SkippableFact]
        public async Task Ohlcv1m_FromTheReplayWindowStart_ReplaysBarsThenSaysTheReplayCompleted()
        {
            this.SkipIfNoApiKey();
            string contract = await this.FrontEsContractAsync();
            DateTime sessionStart = DateTime.UtcNow;

            // the metadata's start is the replay's, 0 (read as MinValue) for the whole window, so the bars are checked against the session's own start
            List<IRecord> records = await this.ReadSessionAsync(
                (client, cancellationToken) => client.SubscribeAsync(Schema.Ohlcv1Min, SymbolTypes.RawSymbol, new[] { contract }, DatabentoLiveClient.ReplayWindowStart, cancellationToken),
                received => received.OfType<SystemRecordDbn>().Any(system => system.Code == LiveSystemCode.ReplayCompleted),
                (client, metadata) => Assert.Equal(DateTimeOffset.MinValue, metadata.Start),
                TimeSpan.FromSeconds(60));

            int completed = records.FindIndex(r => r is SystemRecordDbn system && system.Code == LiveSystemCode.ReplayCompleted);
            Assert.True(completed >= 0, "The replay ends with a ReplayCompleted system record.");
            List<OhlcvRecordDbn> replayed = records.Take(completed).OfType<OhlcvRecordDbn>().ToList();
            Assert.NotEmpty(replayed);
            Assert.True(
                replayed[0].TsEventUtc < sessionStart.AddHours(-1),
                "The replay goes back more than an hour: its first bar is at " + replayed[0].TsEventUtc.ToString("O") + ", the session started at " + sessionStart.ToString("O") + ".");
            Assert.All(replayed, bar => Assert.Equal(contract, bar.Symbol));
        }

        [SkippableFact]
        public async Task Unsubscribe_ContinuousAndUnresolvedSymbols_StopsTheOneAndReportsTheOther()
        {
            this.SkipIfNoApiKey();
            const string unresolvable = "ZZZZ9";
            string contract = await this.FrontEsContractAsync();
            DatabentoLiveClient session = null;
            string removedContract = null;

            // the NQ contract is removed by the raw symbol its continuous one resolved to; the client knows of the unresolvable symbol, so only the gateway refuses to remove it
            List<IRecord> records = await this.ReadSessionAsync(
                async (client, cancellationToken) =>
                {
                    session = client;
                    await client.SubscribeAsync(Schema.Bbo1Sec, SymbolTypes.RawSymbol, new[] { contract, unresolvable }, null, cancellationToken);
                    await client.SubscribeAsync(Schema.Bbo1Sec, SymbolTypes.Continuous, new[] { "NQ.c.0" }, null, cancellationToken);
                },
                received =>
                {
                    if(removedContract == null)
                    {
                        SymbolMappingRecordDbn mapping = received.OfType<SymbolMappingRecordDbn>().FirstOrDefault(m => m.STypeInSymbol == "NQ.c.0");
                        if(mapping != null && received.OfType<BboRecordDbn>().Any(bbo => bbo.Symbol == mapping.STypeOutSymbol))
                        {
                            removedContract = mapping.STypeOutSymbol;
                            session.Unsubscribe(Schema.Bbo1Sec, SymbolTypes.RawSymbol, new[] { removedContract, unresolvable });
                        }

                        return false;
                    }

                    int acknowledged = AcknowledgedAt(received);
                    return acknowledged >= 0 && received.Skip(acknowledged).OfType<BboRecordDbn>().Count() >= 5;
                });

            foreach(IRecord record in records.Where(r => r is ErrorRecordDbn || (r is SystemRecordDbn system && system.Code != LiveSystemCode.EndOfInterval)))
            {
                this.output.WriteLine(record is ErrorRecordDbn error ? "error " + error.Code + ": " + error.Message : ((SystemRecordDbn)record).Code + ": " + ((SystemRecordDbn)record).Message);
            }

            Skip.If(removedContract == null, "No NQ quote came, so the market is closed and there is nothing to see stop.");
            int acknowledgedAt = AcknowledgedAt(records);
            Assert.True(acknowledgedAt >= 0, "The gateway acknowledges the unsubscribe request.");
            List<BboRecordDbn> laterQuotes = records.Skip(acknowledgedAt).OfType<BboRecordDbn>().ToList();
            Assert.True(laterQuotes.Count >= 5, "The other symbol's quotes go on after the error.");
            Assert.All(laterQuotes, bbo => Assert.Equal(contract, bbo.Symbol));
            Assert.Equal(2, records.OfType<ErrorRecordDbn>().Count(error => error.Message.Contains(unresolvable, StringComparison.Ordinal)));
            Assert.Equal(contract, Assert.Single(Assert.Single(session.ActiveSubscriptions).Symbols));
        }

        [SkippableFact]
        public async Task Mbo_NotCoveredByTheLicense_EndsSkipped()
        {
            this.SkipIfNoApiKey();
            string contract = await this.FrontEsContractAsync();

            // the Standard plan has mbo historical only, so the gateway refuses it with an error record and closes, which the helper turns into a skip
            List<IRecord> records = await this.ReadSessionAsync(
                (client, cancellationToken) => client.SubscribeAsync(Schema.Mbo, SymbolTypes.RawSymbol, new[] { contract }, null, cancellationToken),
                received => received.OfType<MboRecordDbn>().Any());

            Assert.All(records.OfType<MboRecordDbn>(), mbo => Assert.Equal(contract, mbo.Symbol));
        }

        [SkippableFact]
        public async Task Zstd_QuietSession_DecodesAndHeartbeatsComeWithinTheSilenceTimeout()
        {
            this.SkipIfNoApiKey();
            string contract = await this.FrontEsContractAsync();

            // ohlcv-1h sends nothing for an hour after its acknowledgment and mapping, so only heartbeats come, every 5 seconds; a decompressor holding them back would trip the
            // 10-second silence timeout, which ReadSessionAsync does not catch
            List<IRecord> records = await this.ReadSessionAsync(
                (client, cancellationToken) => client.SubscribeAsync(Schema.Ohlcv1Hour, SymbolTypes.RawSymbol, new[] { contract }, null, cancellationToken),
                received => received.OfType<SystemRecordDbn>().Count(system => system.IsHeartbeat) >= 2,
                (client, metadata) => Assert.Equal((byte)3, metadata.Version),
                TimeSpan.FromSeconds(30),
                options =>
                {
                    options.Compression = DataCompression.Zstd;
                    options.HeartbeatInterval = TimeSpan.FromSeconds(5);
                    options.DeliverHeartbeats = true;
                });

            Assert.Contains(records, r => r is SystemRecordDbn system && system.Code == LiveSystemCode.SubscriptionAck);
            Assert.Equal(contract, Assert.Single(records.OfType<SymbolMappingRecordDbn>()).STypeOutSymbol);
            Assert.True(records.OfType<SystemRecordDbn>().Count(system => system.IsHeartbeat) >= 2, "Heartbeats come every 5 seconds on a quiet zstd session.");
        }

        /// <summary>
        /// Where the gateway's acknowledgment of an unsubscribe request is among the records, or -1.
        /// </summary>
        private static int AcknowledgedAt(List<IRecord> records)
        {
            return records.FindIndex(r => r is SystemRecordDbn system && system.Code == LiveSystemCode.UnsubscribeAck);
        }

        /// <summary>
        /// Runs a GLBX.MDP3 session: connects, subscribes, starts, and reads until <paramref name="isDone"/> holds or the time is up, then closes; a missing live license skips the test.
        /// </summary>
        private async Task<List<IRecord>> ReadSessionAsync(
            Func<DatabentoLiveClient, CancellationToken, Task> subscribeAsync,
            Func<List<IRecord>, bool> isDone,
            Action<DatabentoLiveClient, DbnMetadata> onStart = null,
            TimeSpan? readFor = null,
            Action<DatabentoLiveOptions> configureOptions = null)
        {
            List<IRecord> records = new List<IRecord>();
            DatabentoLiveOptions options = new DatabentoLiveOptions { ApiKey = this.ApiKey };
            configureOptions?.Invoke(options);
            await using(DatabentoLiveClient client = new DatabentoLiveClient(options))
            using(CancellationTokenSource time = new CancellationTokenSource(readFor ?? ReadFor))
            {
                try
                {
                    await client.ConnectAsync(Datasets.GlbxMdp3, time.Token);
                    await subscribeAsync(client, time.Token);
                    DbnMetadata metadata = await client.StartAsync(time.Token);
                    onStart?.Invoke(client, metadata);
                    await foreach(IRecord record in client.ReadAllAsync(time.Token))
                    {
                        records.Add(record);
                        if(isDone(records))
                        {
                            break;
                        }
                    }
                }
                catch(OperationCanceledException) when(time.IsCancellationRequested)
                {
                    // the time is up: the test asserts what came
                }
                catch(DatabentoLiveException ex)
                {
                    SkipIfNoLiveLicense(ex);
                    throw;
                }
            }

            return records;
        }

        /// <summary>
        /// The front ES contract, such as <c>ESH7</c>, from the symbology of the last few days (<c>symbology.resolve</c> is not billed). GLBX.MDP3 resolves a continuous symbol to instrument
        /// IDs only, so the ID is resolved to its raw symbol in a second call.
        /// </summary>
        private async Task<string> FrontEsContractAsync()
        {
            using DatabentoHistoricalJsonClient client = this.CreateJsonClient();
            DateTime today = DateTime.UtcNow.Date;
            string startDate = today.AddDays(-5).ToString("yyyy-MM-dd");
            string endDate = today.AddDays(-1).ToString("yyyy-MM-dd");
            SymbologyResolution continuous = await client.ResolveSymbolsAsync(new SymbologyRequest
            {
                Dataset   = Datasets.GlbxMdp3,
                Symbols   = ["ES.c.0"],
                StypeIn   = SymbolTypes.Continuous,
                StypeOut  = SymbolTypes.InstrumentId,
                StartDate = startDate,
                EndDate   = endDate,
            });
            string instrumentId = continuous.Result["ES.c.0"].Last().Symbol;

            SymbologyResolution rawResolution = await client.ResolveSymbolsAsync(new SymbologyRequest
            {
                Dataset   = Datasets.GlbxMdp3,
                Symbols   = [instrumentId],
                StypeIn   = SymbolTypes.InstrumentId,
                StypeOut  = SymbolTypes.RawSymbol,
                StartDate = startDate,
                EndDate   = endDate,
            });

            return rawResolution.Result[instrumentId].Last().Symbol;
        }
    }
}
