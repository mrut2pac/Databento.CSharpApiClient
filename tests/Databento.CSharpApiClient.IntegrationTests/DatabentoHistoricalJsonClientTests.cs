using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

using Databento.CSharpApiClient.DataModel;
using Databento.CSharpApiClient.DataModel.Batch;
using Databento.CSharpApiClient.DataModel.Json;
using Databento.CSharpApiClient.DataModel.Metadata;
using Databento.CSharpApiClient.DataModel.Symbology;
using Databento.CSharpApiClient.Exceptions;

using Xunit;

namespace Databento.CSharpApiClient.IntegrationTests
{
    public class DatabentoHistoricalJsonClientTests : IntegrationTestBase
    {
        // =====================================================================
        // Metadata
        // =====================================================================

        [SkippableFact]
        public async Task ListDatasets_ReturnsNonEmptyArrayContainingOpraPillar()
        {
            this.SkipIfNoApiKey();
            using DatabentoHistoricalJsonClient client = this.CreateJsonClient();

            string[] datasets = await client.ListDatasetsAsync();

            Assert.NotNull(datasets);
            Assert.NotEmpty(datasets);
            Assert.Contains(Datasets.OpraPillar, datasets);
        }

        [SkippableFact]
        public async Task ListSchemas_OpraPillar_ReturnsNonEmptyArray()
        {
            this.SkipIfNoApiKey();
            using DatabentoHistoricalJsonClient client = this.CreateJsonClient();

            string[] schemas = await client.ListSchemasAsync(Datasets.OpraPillar);

            Assert.NotNull(schemas);
            Assert.NotEmpty(schemas);
        }

        [SkippableFact]
        public async Task ListPublishers_ReturnsNonEmptyArray()
        {
            this.SkipIfNoApiKey();
            using DatabentoHistoricalJsonClient client = this.CreateJsonClient();

            PublisherInfo[] publishers = await client.ListPublishersAsync();

            Assert.NotNull(publishers);
            Assert.NotEmpty(publishers);
        }

        [SkippableFact]
        public async Task ListFields_Trades_ReturnsNonEmptyArray()
        {
            this.SkipIfNoApiKey();
            using DatabentoHistoricalJsonClient client = this.CreateJsonClient();

            FieldInfo[] fields = await client.ListFieldsAsync(Schema.Trades);

            Assert.NotNull(fields);
            Assert.NotEmpty(fields);
        }

        [SkippableFact]
        public async Task ListUnitPrices_XnasItch_ReturnsNonEmptyArray()
        {
            this.SkipIfNoApiKey();
            using DatabentoHistoricalJsonClient client = this.CreateJsonClient();

            UnitPriceInfo[] prices = await client.ListUnitPricesAsync(Datasets.XnasItch);

            Assert.NotNull(prices);
            Assert.NotEmpty(prices);
            Assert.All(prices, p => Assert.False(string.IsNullOrEmpty(p.Mode)));
            UnitPriceInfo historical = Assert.Single(prices, p => p.Mode == "historical");
            Assert.True(historical.UnitPrices[Schema.Trades] > 0m);
        }

        [SkippableFact]
        public async Task GetDatasetCondition_OpraPillar_ReturnsNonNullWithDataset()
        {
            this.SkipIfNoApiKey();
            using DatabentoHistoricalJsonClient client = this.CreateJsonClient();

            DatasetCondition condition = await client.GetDatasetConditionAsync(Datasets.OpraPillar);

            Assert.NotNull(condition);
            Assert.False(string.IsNullOrEmpty(condition.Dataset));
            Assert.False(string.IsNullOrEmpty(condition.Condition));
            // the most recent day, not the dataset's first
            DateTime day = DateTime.ParseExact(condition.Date, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            Assert.InRange(day, DateTime.UtcNow.Date.AddDays(-10), DateTime.UtcNow.Date.AddDays(1));
        }

        [SkippableFact]
        public async Task GetDatasetCondition_XnasItchOnADate_ReturnsThatDay()
        {
            this.SkipIfNoApiKey();
            using DatabentoHistoricalJsonClient client = this.CreateJsonClient();

            DatasetCondition condition = await client.GetDatasetConditionAsync(Datasets.XnasItch, "2022-05-16");

            Assert.NotNull(condition);
            Assert.Equal("2022-05-16", condition.Date);
            Assert.False(string.IsNullOrEmpty(condition.Condition));
        }

        [SkippableFact]
        public async Task GetDatasetCondition_XnasItchOnASunday_ReturnsNull()
        {
            this.SkipIfNoApiKey();
            using DatabentoHistoricalJsonClient client = this.CreateJsonClient();

            Assert.Null(await client.GetDatasetConditionAsync(Datasets.XnasItch, "2022-05-15"));
        }

        [SkippableFact]
        public async Task GetDatasetCondition_XnasItchAfterItsAvailableEnd_Throws()
        {
            this.SkipIfNoApiKey();
            using DatabentoHistoricalJsonClient client = this.CreateJsonClient();

            DatabentoHttpException ex = await Assert.ThrowsAsync<DatabentoHttpException>(
                () => client.GetDatasetConditionAsync(Datasets.XnasItch, "2099-01-02"));

            Assert.Equal("data_start_date_after_available_end_date", ex.ErrorCase);
        }

        [SkippableFact]
        public async Task GetDatasetRange_OpraPillar_ReturnsValidRange()
        {
            this.SkipIfNoApiKey();
            using DatabentoHistoricalJsonClient client = this.CreateJsonClient();

            DateRange range = await client.GetDatasetRangeAsync(Datasets.OpraPillar);

            Assert.NotNull(range);
            Assert.True(range.Start < range.End);
        }

        // =====================================================================
        // Symbology
        // =====================================================================

        [SkippableFact]
        public async Task ResolveSymbols_SpxwOption_ReturnsResolution()
        {
            this.SkipIfNoApiKey();
            using DatabentoHistoricalJsonClient client = this.CreateJsonClient();

            DateTimeOffset start = new DateTimeOffset(2025, 9, 5, 0, 0, 0, TimeSpan.Zero);
            DateTimeOffset end   = new DateTimeOffset(2025, 9, 6, 0, 0, 0, TimeSpan.Zero);

            SymbologyResolution resolution;
            try
            {
                resolution = await client.ResolveSymbolsAsync(new SymbologyRequest
                {
                    Dataset   = Datasets.OpraPillar,
                    Symbols   = ["SPXW  250908C06475000"],
                    StypeIn   = SymbolTypes.RawSymbol,
                    StypeOut  = SymbolTypes.InstrumentId,
                    StartDate = start.ToString("yyyy-MM-dd"),
                    EndDate   = end.ToString("yyyy-MM-dd"),
                });
            }
            catch(DatabentoHttpException ex)
            {
                SkipIfNoLicense(ex);
                throw;
            }

            Assert.NotNull(resolution);
            Assert.NotNull(resolution.Result);
        }

        [SkippableFact]
        public async Task ResolveSymbols_UnknownSymbolType_IsRefusedNamingExactlyTheTypesSymbolTypesOffers()
        {
            // symbology.resolve is not billed; refusing a symbology type, it lists the ones it takes, which are what SymbolTypes
            // offers without [Obsolete]. A type the API adds shows up here.
            this.SkipIfNoApiKey();
            using DatabentoHistoricalJsonClient client = this.CreateJsonClient();

            DatabentoHttpException ex = await Assert.ThrowsAsync<DatabentoHttpException>(() => client.ResolveSymbolsAsync(new SymbologyRequest
            {
                Dataset   = Datasets.XnasItch,
                Symbols   = ["SPY"],
                StypeIn   = SymbolTypes.RawSymbol,
                StypeOut  = "not_a_symbol_type",
                StartDate = "2024-05-01",
                EndDate   = "2024-05-02",
            }));

            Assert.Equal(400, ex.StatusCode);
            string detail = System.Text.Json.JsonDocument.Parse(ex.ResponseBody).RootElement.GetProperty("detail").GetString();
            Assert.Contains("Use any of [", detail, StringComparison.Ordinal);
            string[] taken = System.Text.RegularExpressions.Regex.Matches(detail.Substring(detail.IndexOf('[', StringComparison.Ordinal)), "'([a-z_]+)'")
                .Select(match => match.Groups[1].Value)
                .OrderBy(value => value, StringComparer.Ordinal)
                .ToArray();
            string[] offered = typeof(SymbolTypes).GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
                .Where(field => Attribute.GetCustomAttribute(field, typeof(ObsoleteAttribute)) == null)
                .Select(field => (string)field.GetRawConstantValue())
                .OrderBy(value => value, StringComparer.Ordinal)
                .ToArray();
            Assert.Equal(offered, taken);
        }

        [SkippableFact]
        public async Task ResolveSymbols_SeveralListedOptions_ResolvesEveryOne()
        {
            this.SkipIfNoApiKey();
            using DatabentoHistoricalJsonClient client = this.CreateJsonClient();

            // three contracts listed on their 2014-02-07 expiration; a request carrying only the last would resolve one
            string[] symbols = ["SPXW  140207C01275000", "SPXW  140207C01300000", "SPXW  140207P02050000"];

            SymbologyResolution resolution;
            try
            {
                resolution = await client.ResolveSymbolsAsync(new SymbologyRequest
                {
                    Dataset   = Datasets.OpraPillar,
                    Symbols   = symbols,
                    StypeIn   = SymbolTypes.RawSymbol,
                    StypeOut  = SymbolTypes.InstrumentId,
                    StartDate = "2014-02-07",
                    EndDate   = "2014-02-08",
                });
            }
            catch(DatabentoHttpException ex)
            {
                SkipIfNoLicense(ex);
                throw;
            }

            Assert.NotNull(resolution.Result);
            foreach(string symbol in symbols)
            {
                Assert.True(resolution.Result.TryGetValue(symbol, out MappedSymbol[] mappings) && mappings.Length > 0, $"{symbol} was not resolved");

                // each interval read in full: the instrument it maps to and the day it starts and ends on
                Assert.False(string.IsNullOrEmpty(mappings[0].Symbol), $"{symbol} resolved without an instrument");
                Assert.Equal("2014-02-07", mappings[0].StartDate);
                Assert.Equal("2014-02-08", mappings[0].EndDate);
            }
        }

        // =====================================================================
        // Batch
        // =====================================================================

        [SkippableFact]
        public async Task ListBatchJobs_StatesFilter_ReturnsOnlyThoseStates()
        {
            this.SkipIfNoApiKey();
            using DatabentoHistoricalJsonClient client = this.CreateJsonClient();

            BatchJob[] allJobs = await client.ListBatchJobsAsync();
            Skip.If(allJobs.Length == 0, "The account has no batch jobs.");
            BatchJob[] notDone = await client.ListBatchJobsAsync(new[] { "queued", "processing", "expired" });

            // a job can change state between the calls, so only what the filter returned is pinned
            Assert.All(allJobs, job => Assert.False(string.IsNullOrEmpty(job.JobId)));
            Assert.All(notDone, job => Assert.NotEqual("done", job.State));
        }

        [SkippableFact]
        public async Task BatchJob_DoneJob_HasItsDetailsAndDownloadableFiles()
        {
            // reads a job the account already has; submitting one per run would be billed every run
            this.SkipIfNoApiKey();
            using DatabentoHistoricalJsonClient client = this.CreateJsonClient();

            BatchJob summary = (await client.ListBatchJobsAsync(new[] { "done" })).FirstOrDefault();
            Skip.If(summary == null, "The account has no batch job in state done.");

            BatchJob job = await client.GetBatchJobDetailsAsync(summary.JobId);
            BatchFile[] files = await client.ListBatchFilesAsync(job.JobId);

            Assert.Equal(summary.JobId, job.JobId);
            Assert.NotEmpty(job.Symbols);
            Assert.NotEmpty(files);
            Assert.All(files, file => Assert.StartsWith("https://", file.HttpsUrl, StringComparison.Ordinal));

            BatchFile smallest = files.OrderBy(file => file.Size).First();
            using Stream contentStream = await client.DownloadBatchFileAsync(smallest.HttpsUrl);
            using MemoryStream copyStream = new MemoryStream();
            await contentStream.CopyToAsync(copyStream);
            Assert.Equal(smallest.Size, copyStream.Length);
        }

        [SkippableFact]
        public async Task SubmitBatchJob_JsonSplitBySymbol_FilesReadBackAsTheTimeseriesRecords()
        {
            // submitting a job is billed every run, so this runs only when asked for
            this.SkipIfNoApiKey();
            Skip.IfNot(Environment.GetEnvironmentVariable(SubmitBatchJobVariable) == "1", "Set " + SubmitBatchJobVariable + "=1 to submit a billed batch job.");
            using DatabentoHistoricalJsonClient client = this.CreateJsonClient();

            DateTimeOffset start = new DateTimeOffset(2022, 5, 16, 13, 30, 0, TimeSpan.Zero);
            DateTimeOffset end = start.AddMinutes(1);
            BatchJob submitted = await client.SubmitBatchJobAsync(new BatchJobRequest
            {
                Dataset = Datasets.XnasItch,
                Symbols = new[] { "SPY", "QQQ" },
                Schema = Schema.Trades,
                StartUtc = start,
                EndUtc = end,
                Encoding = BatchEncoding.Json,
                Compression = BatchCompression.None,
                MapSymbols = true,
                SplitDuration = BatchSplitDuration.Day,
                SplitSymbols = true,
                SplitSize = 1_000_000_000,
            });

            Assert.Equal("day", submitted.SplitDuration);
            Assert.True(submitted.SplitSymbols);
            Assert.Equal(1_000_000_000L, submitted.SplitSize);

            // the job is written without pretty prices and timestamps, the API's default, and split into one file per symbol
            await WaitUntilDoneAsync(client, submitted.JobId, TimeSpan.FromMinutes(20));
            BatchFile[] files = await client.ListBatchFilesAsync(submitted.JobId);
            BatchFile[] dataFiles = files.Where(file => file.Filename.EndsWith(".json", StringComparison.Ordinal) && !BatchMetadataFiles.Contains(file.Filename)).ToArray();
            Assert.True(dataFiles.Length == 2, string.Join(", ", files.Select(file => file.Filename)));

            foreach(BatchFile file in dataFiles)
            {
                using Stream contentStream = await client.DownloadBatchFileAsync(file.HttpsUrl);
                TradeRecordJson[] fromFile = JsonRecordReader.ReadTrades(contentStream).ToArray();
                string symbol = Assert.Single(fromFile.Select(record => record.Symbol).Distinct());

                TradeRecordJson[] fromTimeseries = await client.GetTradesAsync(Datasets.XnasItch, symbol, start, end);
                Assert.NotEmpty(fromTimeseries);
                Assert.Equal(
                    fromTimeseries.Select(record => System.Text.Json.JsonSerializer.Serialize(record)),
                    fromFile.Select(record => System.Text.Json.JsonSerializer.Serialize(record)));
            }
        }

        private const string SubmitBatchJobVariable = "DATABENTO_SUBMIT_BATCH_JOB";

        // the files a batch job writes beside its data
        private static readonly string[] BatchMetadataFiles = { "metadata.json", "symbology.json", "condition.json", "manifest.json" };

        private static async Task WaitUntilDoneAsync(DatabentoHistoricalJsonClient client, string jobId, TimeSpan timeout)
        {
            DateTime giveUp = DateTime.UtcNow + timeout;
            while(true)
            {
                BatchJob job = await client.GetBatchJobDetailsAsync(jobId);
                if(job.State == "done")
                {
                    return;
                }

                Assert.True(job.State != "expired", "Batch job " + jobId + " expired before it was done.");
                Assert.True(DateTime.UtcNow < giveUp, "Batch job " + jobId + " is still " + job.State + " after " + timeout + ".");
                await Task.Delay(TimeSpan.FromSeconds(15));
            }
        }

        // =====================================================================
        // Timeseries: CBBO
        // =====================================================================

        [SkippableFact]
        public async Task GetCbbo1s_SpxwOption_ReturnsRecords()
        {
            this.SkipIfNoApiKey();
            using DatabentoHistoricalJsonClient client = this.CreateJsonClient();

            DateTimeOffset start = new DateTimeOffset(2025, 9, 5, 0, 0, 0, TimeSpan.Zero);
            DateTimeOffset end   = new DateTimeOffset(2025, 9, 6, 0, 0, 0, TimeSpan.Zero);

            CbboRecordJson[] records;
            try
            {
                records = await client.GetCbbo1sAsync(Datasets.OpraPillar, "SPXW  250908C06475000", start, end);
            }
            catch(DatabentoHttpException ex)
            {
                SkipIfNoLicense(ex);
                throw;
            }

            Assert.NotNull(records);
            Assert.NotEmpty(records);
        }

        [SkippableFact]
        public async Task GetCbbo1m_SpxwOption_ReturnsRecords()
        {
            this.SkipIfNoApiKey();
            using DatabentoHistoricalJsonClient client = this.CreateJsonClient();

            DateTimeOffset start = new DateTimeOffset(2025, 9, 5, 0, 0, 0, TimeSpan.Zero);
            DateTimeOffset end   = new DateTimeOffset(2025, 9, 6, 0, 0, 0, TimeSpan.Zero);

            CbboRecordJson[] records;
            try
            {
                records = await client.GetCbbo1mAsync(Datasets.OpraPillar, "SPXW  250908C06475000", start, end);
            }
            catch(DatabentoHttpException ex)
            {
                SkipIfNoLicense(ex);
                throw;
            }

            Assert.NotNull(records);
            Assert.NotEmpty(records);
        }

        // Regression for issue #19: a 1-DTE option whose CBBO records carry string-encoded prices
        // (e.g. "price":"4.000000000") previously deserialized to ZERO records, because the numeric
        // DTO fields could not read from a JSON string and the per-line parse error was silently
        // swallowed. The byte-identical HTTP request returns ~405 records for this window.
        [SkippableFact]
        public async Task GetCbbo1m_SpxwOption_StringEncodedPrices_ReturnsRecords()
        {
            this.SkipIfNoApiKey();
            using DatabentoHistoricalJsonClient client = this.CreateJsonClient();

            DateTimeOffset start = new DateTimeOffset(2023, 11, 8, 5, 0, 0, TimeSpan.Zero);
            DateTimeOffset end   = new DateTimeOffset(2023, 11, 9, 4, 59, 59, TimeSpan.Zero);

            CbboRecordJson[] records;
            try
            {
                records = await client.GetCbbo1mAsync(Datasets.OpraPillar, "SPXW  231109P04350000", start, end);
            }
            catch(DatabentoHttpException ex)
            {
                SkipIfNoLicense(ex);
                throw;
            }

            Assert.NotNull(records);
            Assert.NotEmpty(records);
            // Prove a record actually decoded its prices (the regression dropped records entirely);
            // every CBBO record carries a two-sided quote in its level.
            Assert.Contains(records, r => r.Level1 != null && r.Level1.BidPrice > 0);
        }

        [SkippableFact]
        public async Task GetCbbo1m_MultiSymbol_ReturnsRecords()
        {
            this.SkipIfNoApiKey();
            using DatabentoHistoricalJsonClient client = this.CreateJsonClient();

            DateTimeOffset start = new DateTimeOffset(2025, 9, 5, 0, 0, 0, TimeSpan.Zero);
            DateTimeOffset end   = new DateTimeOffset(2025, 9, 6, 0, 0, 0, TimeSpan.Zero);

            CbboRecordJson[] records;
            try
            {
                records = await client.GetCbbo1mAsync(
                    Datasets.OpraPillar,
                    ["SPXW  250908C06475000", "SPXW  250908P06475000"],
                    start,
                    end);
            }
            catch(DatabentoHttpException ex)
            {
                SkipIfNoLicense(ex);
                throw;
            }

            Assert.NotNull(records);
            Assert.NotEmpty(records);
        }

        [SkippableFact]
        public async Task GetCbbo1m_MultiSymbol_RecordsCarryTheirSymbol()
        {
            // A multi-symbol response interleaves the symbols, so each record must name its own or the
            // caller cannot attribute it without a second symbology call.
            this.SkipIfNoApiKey();
            using DatabentoHistoricalJsonClient client = this.CreateJsonClient();

            DateTimeOffset start = new DateTimeOffset(2025, 9, 5, 0, 0, 0, TimeSpan.Zero);
            DateTimeOffset end   = new DateTimeOffset(2025, 9, 6, 0, 0, 0, TimeSpan.Zero);

            const string Call = "SPXW  250908C06475000";
            const string Put  = "SPXW  250908P06475000";

            CbboRecordJson[] records;
            try
            {
                records = await client.GetCbbo1mAsync(Datasets.OpraPillar, [Call, Put], start, end);
            }
            catch(DatabentoHttpException ex)
            {
                SkipIfNoLicense(ex);
                throw;
            }

            Assert.NotEmpty(records);
            Assert.All(records, r => Assert.False(string.IsNullOrEmpty(r.Symbol)));
            Assert.Contains(records, r => r.Symbol == Call);
            Assert.Contains(records, r => r.Symbol == Put);
        }

        [SkippableFact]
        public async Task GetCbbo1m_AllSymbolsMixedWithAnother_IsRejectedBySymbology()
        {
            // ALL_SYMBOLS is documented as the sole entry, and the API enforces that: the request is
            // refused during symbology resolution, so the full-universe query is never run and no data is
            // transferred. Pinned here because the client does not pre-validate the combination - this
            // records what a caller actually gets back if they try it.
            this.SkipIfNoApiKey();
            using DatabentoHistoricalJsonClient client = this.CreateJsonClient();

            DateTimeOffset start = new DateTimeOffset(2025, 9, 5, 14, 30, 0, TimeSpan.Zero);
            DateTimeOffset end   = new DateTimeOffset(2025, 9, 5, 14, 31, 0, TimeSpan.Zero);

            DatabentoHttpException ex = await Assert.ThrowsAsync<DatabentoHttpException>(
                () => client.GetCbbo1mAsync(
                    Datasets.OpraPillar,
                    ["SPXW  250908C06475000", "ALL_SYMBOLS"],
                    start,
                    end));

            Assert.Equal(422, ex.StatusCode);
            Assert.Equal(DatabentoErrorCase.SymbologyInvalidRequest, ex.Code);
        }

        [SkippableFact]
        public async Task GetCbbo1m_SingleSymbol_CarriesTheRequestedSymbol()
        {
            // The field is not requested for a single symbol, so the extra bytes are not paid on every record; the client
            // fills in the symbol requested, which is the one every record belongs to.
            this.SkipIfNoApiKey();
            using DatabentoHistoricalJsonClient client = this.CreateJsonClient();

            DateTimeOffset start = new DateTimeOffset(2025, 9, 5, 0, 0, 0, TimeSpan.Zero);
            DateTimeOffset end   = new DateTimeOffset(2025, 9, 6, 0, 0, 0, TimeSpan.Zero);

            CbboRecordJson[] records;
            try
            {
                records = await client.GetCbbo1mAsync(Datasets.OpraPillar, "SPXW  250908C06475000", start, end);
            }
            catch(DatabentoHttpException ex)
            {
                SkipIfNoLicense(ex);
                throw;
            }

            Assert.NotEmpty(records);
            Assert.All(records, r => Assert.Equal("SPXW  250908C06475000", r.Symbol));
        }

        [SkippableFact]
        public async Task GetCbbo1m_SpxwOption_SundayReturnsEmpty()
        {
            this.SkipIfNoApiKey();
            using DatabentoHistoricalJsonClient client = this.CreateJsonClient();

            // Sept 7 2025 is a Sunday — options market is closed, no data expected.
            DateTimeOffset start = new DateTimeOffset(2025, 9, 7, 0, 0, 0, TimeSpan.Zero);
            DateTimeOffset end   = new DateTimeOffset(2025, 9, 8, 0, 0, 0, TimeSpan.Zero);

            CbboRecordJson[] records;
            try
            {
                records = await client.GetCbbo1mAsync(Datasets.OpraPillar, "SPXW  250908C06475000", start, end);
            }
            catch(DatabentoHttpException ex)
            {
                SkipIfNoLicense(ex);
                throw;
            }

            Assert.NotNull(records);
            Assert.Empty(records);
        }

        [SkippableFact]
        public async Task GetCbbo1s_MostRecentTradingDate_ThrowsDataStartAfterAvailableEnd()
        {
            this.SkipIfNoApiKey();
            using DatabentoHistoricalJsonClient client = this.CreateJsonClient();

            // Historical data for tomorrow is never available — the API pushes back with a
            // descriptive 422 rather than a generic error. This documents that behavior.
            DateTimeOffset tomorrow = new DateTimeOffset(DateTime.UtcNow.Date.AddDays(1), TimeSpan.Zero);
            DateTimeOffset dayAfter = tomorrow.AddDays(1);

            DatabentoHttpException ex = await Assert.ThrowsAsync<DatabentoHttpException>(() =>
                client.GetCbbo1sAsync(Datasets.OpraPillar, "SPXW  250908C06475000", tomorrow, dayAfter));

            Assert.Equal(422, ex.StatusCode);
            Assert.Equal("data_start_after_available_end", ex.ErrorCase);
        }

        // =====================================================================
        // Timeseries: OHLCV
        // =====================================================================

        [SkippableFact]
        public async Task GetOhlcv1s_Spy_ReturnsRecords()
        {
            this.SkipIfNoApiKey();
            using DatabentoHistoricalJsonClient client = this.CreateJsonClient();

            DateTimeOffset start = new DateTimeOffset(2022, 5, 16, 0, 0, 0, TimeSpan.Zero);
            DateTimeOffset end   = new DateTimeOffset(2022, 5, 17, 0, 0, 0, TimeSpan.Zero);

            OhlcvRecordJson[] records;
            try
            {
                records = await client.GetOhlcv1sAsync(Datasets.XnasItch, "SPY", start, end);
            }
            catch(DatabentoHttpException ex)
            {
                SkipIfNoLicense(ex);
                throw;
            }

            if(records.Length == 0)
            {
                string rawJson = this.FetchRawTimeseries(Datasets.XnasItch, Schema.Ohlcv1Sec, "SPY",
                    "2022-05-16T00:00:00Z", "2022-05-17T00:00:00Z");
                throw new Xunit.Sdk.XunitException(
                    "Records empty after deserialization. Raw API response (first 2000 chars):\n"
                    + rawJson.Substring(0, Math.Min(rawJson.Length, 2000)));
            }

            Assert.NotEmpty(records);
            Assert.True(records[0].Open > 0);
            Assert.True(records[0].Volume > 0);
        }

        [SkippableFact]
        public async Task GetOhlcv1m_Spy_ReturnsRecords()
        {
            this.SkipIfNoApiKey();
            using DatabentoHistoricalJsonClient client = this.CreateJsonClient();

            DateTimeOffset start = new DateTimeOffset(2022, 5, 16, 0, 0, 0, TimeSpan.Zero);
            DateTimeOffset end   = new DateTimeOffset(2022, 5, 17, 0, 0, 0, TimeSpan.Zero);

            OhlcvRecordJson[] records;
            try
            {
                records = await client.GetOhlcv1mAsync(Datasets.XnasItch, "SPY", start, end);
            }
            catch(DatabentoHttpException ex)
            {
                SkipIfNoLicense(ex);
                throw;
            }

            Assert.NotNull(records);
            Assert.NotEmpty(records);
            Assert.True(records[0].Open > 0);
        }

        [SkippableFact]
        public async Task GetOhlcv1h_Spy_ReturnsRecords()
        {
            this.SkipIfNoApiKey();
            using DatabentoHistoricalJsonClient client = this.CreateJsonClient();

            DateTimeOffset start = new DateTimeOffset(2022, 5, 16, 0, 0, 0, TimeSpan.Zero);
            DateTimeOffset end   = new DateTimeOffset(2022, 5, 17, 0, 0, 0, TimeSpan.Zero);

            OhlcvRecordJson[] records;
            try
            {
                records = await client.GetOhlcv1hAsync(Datasets.XnasItch, "SPY", start, end);
            }
            catch(DatabentoHttpException ex)
            {
                SkipIfNoLicense(ex);
                throw;
            }

            Assert.NotNull(records);
            Assert.NotEmpty(records);
            Assert.True(records[0].Open > 0);
        }

        [SkippableFact]
        public async Task GetOhlcv1d_Spy_ReturnsRecords()
        {
            this.SkipIfNoApiKey();
            using DatabentoHistoricalJsonClient client = this.CreateJsonClient();

            DateTimeOffset start = new DateTimeOffset(2022, 1, 1, 0, 0, 0, TimeSpan.Zero);
            DateTimeOffset end   = new DateTimeOffset(2022, 6, 1, 0, 0, 0, TimeSpan.Zero);

            OhlcvRecordJson[] records;
            try
            {
                records = await client.GetOhlcv1dAsync(Datasets.XnasItch, "SPY", start, end);
            }
            catch(DatabentoHttpException ex)
            {
                SkipIfNoLicense(ex);
                throw;
            }

            Assert.NotNull(records);
            Assert.NotEmpty(records);
        }

        // =====================================================================
        // Timeseries: Trades
        // =====================================================================

        [SkippableFact]
        public async Task GetTrades_Spy_ReturnsRecordsWithPriceAndSize()
        {
            this.SkipIfNoApiKey();
            using DatabentoHistoricalJsonClient client = this.CreateJsonClient();

            DateTimeOffset start = new DateTimeOffset(2022, 5, 16, 13, 30, 0, TimeSpan.Zero);
            DateTimeOffset end   = new DateTimeOffset(2022, 5, 16, 14, 30, 0, TimeSpan.Zero);

            TradeRecordJson[] records;
            try
            {
                records = await client.GetTradesAsync(Datasets.XnasItch, "SPY", start, end);
            }
            catch(DatabentoHttpException ex)
            {
                SkipIfNoLicense(ex);
                throw;
            }

            Assert.NotNull(records);
            Assert.NotEmpty(records);
            Assert.True(records[0].Price > 0);
            Assert.True(records[0].Size > 0);
        }

        [SkippableFact]
        public async Task GetTrades_DefaultTransport_ReturnsRecordsWithPriceAndSize()
        {
            // the other tests run on a capturing transport for the response guard; this one keeps the client's own under test
            this.SkipIfNoApiKey();
            using DatabentoHistoricalJsonClient client = this.CreateDefaultJsonClient();

            DateTimeOffset start = new DateTimeOffset(2022, 5, 16, 13, 30, 0, TimeSpan.Zero);
            DateTimeOffset end   = new DateTimeOffset(2022, 5, 16, 13, 35, 0, TimeSpan.Zero);

            TradeRecordJson[] records = await client.GetTradesAsync(Datasets.XnasItch, "SPY", start, end);

            Assert.NotEmpty(records);
            Assert.All(records, r => Assert.True(r.Price > 0 && r.Size > 0));
        }

        [SkippableFact]
        public async Task GetTrades_MultiSymbol_ReturnsRecords()
        {
            this.SkipIfNoApiKey();
            using DatabentoHistoricalJsonClient client = this.CreateJsonClient();

            DateTimeOffset start = new DateTimeOffset(2022, 5, 16, 13, 30, 0, TimeSpan.Zero);
            DateTimeOffset end   = new DateTimeOffset(2022, 5, 16, 14, 30, 0, TimeSpan.Zero);

            TradeRecordJson[] records;
            try
            {
                records = await client.GetTradesAsync(
                    Datasets.XnasItch,
                    ["SPY", "QQQ"],
                    start,
                    end);
            }
            catch(DatabentoHttpException ex)
            {
                SkipIfNoLicense(ex);
                throw;
            }

            Assert.NotNull(records);
            Assert.NotEmpty(records);
        }

        // =====================================================================
        // Timeseries: MBP-1
        // =====================================================================

        [SkippableFact]
        public async Task GetMbp1_Spy_ReturnsRecordsWithBidOrAsk()
        {
            this.SkipIfNoApiKey();
            using DatabentoHistoricalJsonClient client = this.CreateJsonClient();

            DateTimeOffset start = new DateTimeOffset(2022, 5, 16, 13, 30, 0, TimeSpan.Zero);
            DateTimeOffset end   = new DateTimeOffset(2022, 5, 16, 13, 35, 0, TimeSpan.Zero);

            Mbp1RecordJson[] records;
            try
            {
                records = await client.GetMbp1Async(Datasets.XnasItch, "SPY", start, end);
            }
            catch(DatabentoHttpException ex)
            {
                SkipIfNoLicense(ex);
                throw;
            }

            Assert.NotNull(records);
            Assert.NotEmpty(records);
            Assert.NotNull(records[0].Level1);
            Assert.True(records[0].Level1.BidPrice > 0 || records[0].Level1.AskPrice > 0);
        }

        [SkippableFact]
        public async Task GetMbp1_MultiSymbol_ReturnsRecords()
        {
            this.SkipIfNoApiKey();
            using DatabentoHistoricalJsonClient client = this.CreateJsonClient();

            DateTimeOffset start = new DateTimeOffset(2022, 5, 16, 13, 30, 0, TimeSpan.Zero);
            DateTimeOffset end   = new DateTimeOffset(2022, 5, 16, 13, 35, 0, TimeSpan.Zero);

            Mbp1RecordJson[] records;
            try
            {
                records = await client.GetMbp1Async(
                    Datasets.XnasItch,
                    ["SPY", "QQQ"],
                    start,
                    end);
            }
            catch(DatabentoHttpException ex)
            {
                SkipIfNoLicense(ex);
                throw;
            }

            Assert.NotNull(records);
            Assert.NotEmpty(records);
        }

        // =====================================================================
        // Timeseries: Statistics
        // =====================================================================

        [SkippableFact]
        public async Task GetStatistics_Es_ReturnsRecords()
        {
            this.SkipIfNoApiKey();
            using DatabentoHistoricalJsonClient client = this.CreateJsonClient();

            // ESH4 = E-mini S&P 500, March 2024 expiry (raw symbol, GLBX.MDP3).
            DateTimeOffset start = new DateTimeOffset(2024, 3, 15, 0, 0, 0, TimeSpan.Zero);
            DateTimeOffset end   = new DateTimeOffset(2024, 3, 16, 0, 0, 0, TimeSpan.Zero);

            StatisticsRecordJson[] records;
            try
            {
                records = await client.GetStatisticsAsync(Datasets.GlbxMdp3, "ESH4", start, end);
            }
            catch(DatabentoHttpException ex)
            {
                SkipIfNoLicense(ex);
                throw;
            }

            Assert.NotNull(records);
            Assert.NotEmpty(records);
        }

        // =====================================================================
        // Timeseries: Definitions
        // =====================================================================

        [SkippableFact]
        public async Task GetDefinitions_SpxwOption_ReturnsRecordsWithRawSymbol()
        {
            this.SkipIfNoApiKey();
            using DatabentoHistoricalJsonClient client = this.CreateJsonClient();

            DateTimeOffset start = new DateTimeOffset(2025, 9, 5, 0, 0, 0, TimeSpan.Zero);
            DateTimeOffset end   = new DateTimeOffset(2025, 9, 6, 0, 0, 0, TimeSpan.Zero);

            DefinitionRecordJson[] records;
            try
            {
                records = await client.GetDefinitionsAsync(
                    Datasets.OpraPillar,
                    "SPXW  250908C06475000",
                    start,
                    end);
            }
            catch(DatabentoHttpException ex)
            {
                SkipIfNoLicense(ex);
                throw;
            }

            Assert.NotNull(records);
            Assert.NotEmpty(records);
            Assert.False(string.IsNullOrEmpty(records[0].RawSymbol));
        }

        [SkippableFact]
        public async Task GetDefinitions_MultiSymbol_ReturnsRecords()
        {
            this.SkipIfNoApiKey();
            using DatabentoHistoricalJsonClient client = this.CreateJsonClient();

            DateTimeOffset start = new DateTimeOffset(2025, 9, 5, 0, 0, 0, TimeSpan.Zero);
            DateTimeOffset end   = new DateTimeOffset(2025, 9, 6, 0, 0, 0, TimeSpan.Zero);

            DefinitionRecordJson[] records;
            try
            {
                records = await client.GetDefinitionsAsync(
                    Datasets.OpraPillar,
                    ["SPXW  250908C06475000", "SPXW  250908P06475000"],
                    start,
                    end);
            }
            catch(DatabentoHttpException ex)
            {
                SkipIfNoLicense(ex);
                throw;
            }

            Assert.NotNull(records);
            Assert.NotEmpty(records);
        }

        // =====================================================================
        // Timeseries: MBO
        // =====================================================================

        [SkippableFact]
        public async Task GetMbo_Es_ReturnsRecordsWithOrderId()
        {
            this.SkipIfNoApiKey();
            using DatabentoHistoricalJsonClient client = this.CreateJsonClient();

            // ESH4 on GLBX.MDP3 — CME has full MBO (L3) data.
            DateTimeOffset start = new DateTimeOffset(2024, 3, 15, 13, 30, 0, TimeSpan.Zero);
            DateTimeOffset end   = new DateTimeOffset(2024, 3, 15, 13, 31, 0, TimeSpan.Zero);

            MboRecordJson[] records;
            try
            {
                records = await client.GetMboAsync(Datasets.GlbxMdp3, "ESH4", start, end);
            }
            catch(DatabentoHttpException ex)
            {
                SkipIfNoLicense(ex);
                throw;
            }

            Assert.NotNull(records);
            Assert.NotEmpty(records);
            Assert.True(records[0].OrderId > 0);
        }

        // =====================================================================
        // Timeseries: MBP-10
        // =====================================================================

        [SkippableFact]
        public async Task GetMbp10_Spy_ReturnsRecordsWithLevels()
        {
            this.SkipIfNoApiKey();
            using DatabentoHistoricalJsonClient client = this.CreateJsonClient();

            DateTimeOffset start = new DateTimeOffset(2022, 5, 16, 13, 30, 0, TimeSpan.Zero);
            DateTimeOffset end   = new DateTimeOffset(2022, 5, 16, 13, 31, 0, TimeSpan.Zero);

            Mbp10RecordJson[] records;
            try
            {
                records = await client.GetMbp10Async(Datasets.XnasItch, "SPY", start, end);
            }
            catch(DatabentoHttpException ex)
            {
                SkipIfNoLicense(ex);
                throw;
            }

            Assert.NotNull(records);
            Assert.NotEmpty(records);
            Assert.NotNull(records[0].Level1);
        }

        // =====================================================================
        // Timeseries: BBO-1s / BBO-1m
        // =====================================================================

        [SkippableFact]
        public async Task GetBbo1s_Spy_ReturnsRecords()
        {
            this.SkipIfNoApiKey();
            using DatabentoHistoricalJsonClient client = this.CreateJsonClient();

            DateTimeOffset start = new DateTimeOffset(2022, 5, 16, 13, 30, 0, TimeSpan.Zero);
            DateTimeOffset end   = new DateTimeOffset(2022, 5, 16, 14, 30, 0, TimeSpan.Zero);

            BboRecordJson[] records;
            try
            {
                records = await client.GetBbo1sAsync(Datasets.XnasItch, "SPY", start, end);
            }
            catch(DatabentoHttpException ex)
            {
                SkipIfNoLicense(ex);
                throw;
            }

            Assert.NotNull(records);
            Skip.If(records.Length == 0, "No BBO-1s records returned — schema may not be available on this subscription or date range.");
            Assert.NotNull(records[0].Level1);
            Assert.True(records[0].Level1.BidPrice > 0 || records[0].Level1.AskPrice > 0);
        }

        [SkippableFact]
        public async Task GetBbo1m_Spy_ReturnsRecords()
        {
            this.SkipIfNoApiKey();
            using DatabentoHistoricalJsonClient client = this.CreateJsonClient();

            DateTimeOffset start = new DateTimeOffset(2022, 5, 16, 13, 30, 0, TimeSpan.Zero);
            DateTimeOffset end   = new DateTimeOffset(2022, 5, 16, 14, 30, 0, TimeSpan.Zero);

            BboRecordJson[] records;
            try
            {
                records = await client.GetBbo1mAsync(Datasets.XnasItch, "SPY", start, end);
            }
            catch(DatabentoHttpException ex)
            {
                SkipIfNoLicense(ex);
                throw;
            }

            Assert.NotNull(records);
            Skip.If(records.Length == 0, "No BBO-1m records returned — schema may not be available on this subscription or date range.");
        }

        // =====================================================================
        // Timeseries: TBBO
        // =====================================================================

        [SkippableFact]
        public async Task GetTbbo_Spy_ReturnsRecordsWithBboLevel()
        {
            this.SkipIfNoApiKey();
            using DatabentoHistoricalJsonClient client = this.CreateJsonClient();

            DateTimeOffset start = new DateTimeOffset(2022, 5, 16, 13, 30, 0, TimeSpan.Zero);
            DateTimeOffset end   = new DateTimeOffset(2022, 5, 16, 14, 30, 0, TimeSpan.Zero);

            TbboRecordJson[] records;
            try
            {
                records = await client.GetTbboAsync(Datasets.XnasItch, "SPY", start, end);
            }
            catch(DatabentoHttpException ex)
            {
                SkipIfNoLicense(ex);
                throw;
            }

            Assert.NotNull(records);
            Assert.NotEmpty(records);
            Assert.True(records[0].Price > 0);
            Assert.NotNull(records[0].Level1);
        }

        // =====================================================================
        // Timeseries: TCBBO
        // =====================================================================

        [SkippableFact]
        public async Task GetTcbbo_SpxwOption_ReturnsRecords()
        {
            this.SkipIfNoApiKey();
            using DatabentoHistoricalJsonClient client = this.CreateJsonClient();

            DateTimeOffset start = new DateTimeOffset(2025, 9, 5, 0, 0, 0, TimeSpan.Zero);
            DateTimeOffset end   = new DateTimeOffset(2025, 9, 6, 0, 0, 0, TimeSpan.Zero);

            TcbboRecordJson[] records;
            try
            {
                records = await client.GetTcbboAsync(Datasets.OpraPillar, "SPXW  250908C06475000", start, end);
            }
            catch(DatabentoHttpException ex)
            {
                SkipIfNoLicense(ex);
                throw;
            }

            Assert.NotNull(records);
            Assert.NotEmpty(records);
            Assert.NotNull(records[0].Level1);
        }

        // =====================================================================
        // Timeseries: CMBP-1
        // =====================================================================

        [SkippableFact]
        public async Task GetCmbp1_SpxwOption_ReturnsRecords()
        {
            this.SkipIfNoApiKey();
            using DatabentoHistoricalJsonClient client = this.CreateJsonClient();

            DateTimeOffset start = new DateTimeOffset(2025, 9, 5, 0, 0, 0, TimeSpan.Zero);
            DateTimeOffset end   = new DateTimeOffset(2025, 9, 6, 0, 0, 0, TimeSpan.Zero);

            Cmbp1RecordJson[] records;
            try
            {
                records = await client.GetCmbp1Async(Datasets.OpraPillar, "SPXW  250908C06475000", start, end);
            }
            catch(DatabentoHttpException ex)
            {
                SkipIfNoLicense(ex);
                throw;
            }

            Assert.NotNull(records);
            Assert.NotEmpty(records);
            Assert.NotNull(records[0].Level1);
        }

        // =====================================================================
        // Timeseries: Status
        // =====================================================================

        [SkippableFact]
        public async Task GetStatus_Spy_ReturnsRecords()
        {
            this.SkipIfNoApiKey();
            using DatabentoHistoricalJsonClient client = this.CreateJsonClient();

            DateTimeOffset start = new DateTimeOffset(2022, 5, 16, 0, 0, 0, TimeSpan.Zero);
            DateTimeOffset end   = new DateTimeOffset(2022, 5, 17, 0, 0, 0, TimeSpan.Zero);

            StatusRecordJson[] records;
            try
            {
                records = await client.GetStatusAsync(Datasets.XnasItch, "SPY", start, end);
            }
            catch(DatabentoHttpException ex)
            {
                SkipIfNoLicense(ex);
                throw;
            }

            Assert.NotNull(records);
            Skip.If(records.Length == 0, "No Status records returned — no trading-halt events for this symbol/date on current subscription.");
            Assert.False(string.IsNullOrEmpty(records[0].IsTrading));
        }

        // =====================================================================
        // Timeseries: Imbalance
        // =====================================================================

        [SkippableFact]
        public async Task GetImbalance_Spy_ReturnsRecords()
        {
            this.SkipIfNoApiKey();
            using DatabentoHistoricalJsonClient client = this.CreateJsonClient();

            // NASDAQ publishes closing-auction imbalance messages for SPY around 16:00 ET.
            DateTimeOffset start = new DateTimeOffset(2022, 5, 16, 0, 0, 0, TimeSpan.Zero);
            DateTimeOffset end   = new DateTimeOffset(2022, 5, 17, 0, 0, 0, TimeSpan.Zero);

            ImbalanceRecordJson[] records;
            try
            {
                records = await client.GetImbalanceAsync(Datasets.XnasItch, "SPY", start, end);
            }
            catch(DatabentoHttpException ex)
            {
                SkipIfNoLicense(ex);
                throw;
            }

            Assert.NotNull(records);
            Assert.NotEmpty(records);
        }

        // =====================================================================
        // Timeseries: SymbolMapping
        // =====================================================================

        [SkippableFact]
        public async Task GetSymbolMappings_ApiHasNoSymbolMappingSchema_Refuses()
        {
            // why GetSymbolMappings is obsolete: this test fails once the API starts serving the schema
            this.SkipIfNoApiKey();
            using DatabentoHistoricalJsonClient client = this.CreateJsonClient();

            DateTimeOffset start = new DateTimeOffset(2025, 9, 5, 0, 0, 0, TimeSpan.Zero);
            DateTimeOffset end   = new DateTimeOffset(2025, 9, 6, 0, 0, 0, TimeSpan.Zero);

#pragma warning disable CS0618 // exercising the obsolete method on purpose
            DatabentoHttpException ex = await Assert.ThrowsAsync<DatabentoHttpException>(
                () => client.GetSymbolMappingsAsync(Datasets.OpraPillar, "SPXW  250908C06475000", start, end));
#pragma warning restore CS0618

            Assert.Equal(400, ex.StatusCode);
            Assert.Equal("validation_invalid_parameter", ex.ErrorCase);
        }

        // =====================================================================
        // Metadata: GetRecordCount / GetBillableSize / GetCost
        // =====================================================================

        [SkippableFact]
        public async Task GetRecordCount_SpyTrades_ReturnsPositiveCount()
        {
            this.SkipIfNoApiKey();
            using DatabentoHistoricalJsonClient client = this.CreateJsonClient();

            DateTimeOffset start = new DateTimeOffset(2022, 5, 16, 13, 30, 0, TimeSpan.Zero);
            DateTimeOffset end   = new DateTimeOffset(2022, 5, 16, 14, 30, 0, TimeSpan.Zero);

            long count;
            try
            {
                count = await client.GetRecordCountAsync(Datasets.XnasItch, ["SPY"], Schema.Trades, start, end);
            }
            catch(DatabentoHttpException ex)
            {
                SkipIfNoLicense(ex);
                throw;
            }

            Assert.True(count > 0);
        }

        [SkippableFact]
        public async Task GetBillableSize_SpyTrades_ReturnsPositiveBytes()
        {
            this.SkipIfNoApiKey();
            using DatabentoHistoricalJsonClient client = this.CreateJsonClient();

            DateTimeOffset start = new DateTimeOffset(2022, 5, 16, 13, 30, 0, TimeSpan.Zero);
            DateTimeOffset end   = new DateTimeOffset(2022, 5, 16, 14, 30, 0, TimeSpan.Zero);

            long billableBytes;
            try
            {
                billableBytes = await client.GetBillableSizeAsync(Datasets.XnasItch, ["SPY"], Schema.Trades, start, end);
            }
            catch(DatabentoHttpException ex)
            {
                SkipIfNoLicense(ex);
                throw;
            }

            Assert.True(billableBytes > 0);
        }

        [SkippableFact]
        public async Task GetCost_SpyTrades_ReturnsNonNegativeCost()
        {
            this.SkipIfNoApiKey();
            using DatabentoHistoricalJsonClient client = this.CreateJsonClient();

            DateTimeOffset start = new DateTimeOffset(2022, 5, 16, 13, 30, 0, TimeSpan.Zero);
            DateTimeOffset end   = new DateTimeOffset(2022, 5, 16, 14, 30, 0, TimeSpan.Zero);

            double cost;
            try
            {
                cost = await client.GetCostAsync(Datasets.XnasItch, ["SPY"], Schema.Trades, start, end);
            }
            catch(DatabentoHttpException ex)
            {
                SkipIfNoLicense(ex);
                throw;
            }

            Assert.True(cost >= 0.0);
        }

        [SkippableFact]
        public async Task GetCost_TwoThousandListedOptions_IsAnswered()
        {
            // Both calls are free: symbology.resolve and metadata.get_cost are not billed. Databento takes 2,000 symbols a request,
            // which fit a POST form; in a GET query string fewer than 300 OPRA symbols already passed what a server accepts.
            this.SkipIfNoApiKey();
            using DatabentoHistoricalJsonClient client = this.CreateJsonClient();

            double cost;
            try
            {
                // OPRA resolves a parent to instrument ids only, and those to raw symbols
                SymbologyResolution chain = await client.ResolveSymbolsAsync(new SymbologyRequest
                {
                    Dataset   = Datasets.OpraPillar,
                    Symbols   = ["SPXW.OPT"],
                    StypeIn   = SymbolTypes.Parent,
                    StypeOut  = SymbolTypes.InstrumentId,
                    StartDate = "2024-05-01",
                    EndDate   = "2024-05-02",
                });
                string[] instrumentIds = chain.Result.Values.SelectMany(mapped => mapped)
                    .Select(mapped => mapped.Symbol)
                    .Distinct(StringComparer.Ordinal)
                    .OrderBy(id => id, StringComparer.Ordinal)
                    .Take(2000)
                    .ToArray();
                Assert.Equal(2000, instrumentIds.Length);

                SymbologyResolution contracts = await client.ResolveSymbolsAsync(new SymbologyRequest
                {
                    Dataset   = Datasets.OpraPillar,
                    Symbols   = instrumentIds,
                    StypeIn   = SymbolTypes.InstrumentId,
                    StypeOut  = SymbolTypes.RawSymbol,
                    StartDate = "2024-05-01",
                    EndDate   = "2024-05-02",
                });
                string[] symbols = contracts.Result.Values.SelectMany(mapped => mapped).Select(mapped => mapped.Symbol).Distinct(StringComparer.Ordinal).ToArray();
                Assert.Equal(2000, symbols.Length);

                cost = await client.GetCostAsync(
                    Datasets.OpraPillar,
                    symbols,
                    Schema.ConsolidatedBBO1Min,
                    new DateTimeOffset(2024, 5, 1, 14, 30, 0, TimeSpan.Zero),
                    new DateTimeOffset(2024, 5, 1, 14, 31, 0, TimeSpan.Zero));
            }
            catch(DatabentoHttpException ex)
            {
                SkipIfNoLicense(ex);
                throw;
            }

            Assert.True(cost > 0.0, "a minute of 2,000 listed contracts' quotes costs something");
        }

        // =====================================================================
        // Metadata: ListConditions
        // =====================================================================

        [SkippableFact]
        public async Task ListConditions_OpraPillar_ReturnsNonEmptyArray()
        {
            this.SkipIfNoApiKey();
            using DatabentoHistoricalJsonClient client = this.CreateJsonClient();

            DatasetCondition[] conditions = await client.ListConditionsAsync(Datasets.OpraPillar);

            Assert.NotNull(conditions);
            Assert.NotEmpty(conditions);
            Assert.All(conditions, c => Assert.False(string.IsNullOrEmpty(c.Condition)));
            Assert.All(conditions, c => Assert.False(string.IsNullOrEmpty(c.Date)));
        }

        [SkippableFact]
        public async Task ListConditions_XnasItchDateRange_ReturnsEachTradingDayInTheRange()
        {
            this.SkipIfNoApiKey();
            using DatabentoHistoricalJsonClient client = this.CreateJsonClient();

            // Friday 2022-05-13 through Tuesday 2022-05-17, both ends inclusive; no weekend entries
            DatasetCondition[] conditions = await client.ListConditionsAsync(Datasets.XnasItch, "2022-05-13", "2022-05-17");

            Assert.Equal(new[] { "2022-05-13", "2022-05-16", "2022-05-17" }, Array.ConvertAll(conditions, c => c.Date));
            Assert.All(conditions, c => Assert.Equal(Datasets.XnasItch, c.Dataset));
        }

        // =====================================================================
        // Streaming (JSON)
        // =====================================================================

        [SkippableFact]
        public async Task StreamTrades_Spy_YieldsRecordsWithPriceAndSymbol()
        {
            this.SkipIfNoApiKey();
            using DatabentoHistoricalJsonClient client = this.CreateJsonClient();

            DateTimeOffset start = new DateTimeOffset(2022, 5, 16, 13, 30, 0, TimeSpan.Zero);
            DateTimeOffset end   = new DateTimeOffset(2022, 5, 16, 14, 30, 0, TimeSpan.Zero);

            int count = 0;
            try
            {
                await foreach(TradeRecordJson record in client.StreamTradesAsync(Datasets.XnasItch, "SPY", start, end))
                {
                    Assert.True(record.Price > 0);
                    Assert.Equal("SPY", record.Symbol);
                    ++count;
                }
            }
            catch(DatabentoHttpException ex)
            {
                SkipIfNoLicense(ex);
                throw;
            }

            Assert.True(count > 0);
        }

    }
}
