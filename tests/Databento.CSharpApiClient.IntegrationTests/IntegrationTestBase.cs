using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading.Tasks;

using Databento.CSharpApiClient.Exceptions;

using Xunit;

namespace Databento.CSharpApiClient.IntegrationTests
{
    /// <summary>
    /// Base class for all integration tests. Reads the API key from the <c>DATABENTO_API_KEY</c> environment variable. Individual tests must call <see cref="SkipIfNoApiKey"/> at their start so that
    /// tests are cleanly skipped in CI environments without credentials.
    /// </summary>
    public abstract class IntegrationTestBase : IDisposable
    {
        protected readonly string ApiKey;

        private readonly List<CapturingHttpTransport> capturingTransports = new List<CapturingHttpTransport>();

        protected IntegrationTestBase()
        {
            this.ApiKey = Environment.GetEnvironmentVariable("DATABENTO_API_KEY") ?? string.Empty;
        }

        /// <summary>
        /// Skips the test when <c>DATABENTO_API_KEY</c> is not set. Call at the very start of every <c>[SkippableFact]</c> test body.
        /// </summary>
        protected void SkipIfNoApiKey()
        {
            Skip.If(string.IsNullOrWhiteSpace(this.ApiKey), "DATABENTO_API_KEY environment variable not set.");
        }

        /// <summary>
        /// Skips the test when the exception indicates a missing data subscription (403) or a schema the dataset doesn't serve. Call in a catch block around calls that may fail for either reason.
        /// A 404 is not skipped: it means the client calls an endpoint that doesn't exist.
        /// </summary>
        protected static void SkipIfNoLicense(DatabentoHttpException ex)
        {
            Skip.If(
                ex.StatusCode == 403
                    || ex.ErrorCase == "license_not_found_unauthorized"
                    || ex.ErrorCase == "dataset_schema_not_supported",
                "Skipped — dataset/schema not available on this subscription: " + ex.Message);
        }

        /// <summary>
        /// Skips the test when the live gateway refused for a missing license: the login for a dataset without a live license, or a schema the license does not cover. Call in a catch block
        /// around the live calls; xUnit has no inconclusive outcome, so a skip shows it, as it does for <see cref="SkipIfNoLicense"/>.
        /// </summary>
        protected static void SkipIfNoLiveLicense(DatabentoLiveException ex)
        {
            Skip.If(ex.Reason == LiveFailureReason.LicenseRequired, "Skipped — not covered by this account's live license: " + ex.Message);
        }

        /// <summary>
        /// Creates a JSON client whose responses are captured, so <see cref="Dispose"/> can check each one against its response model with <see cref="ResponseModelGuard"/>.
        /// The capturing transport mirrors the client's default one (decompression, headers); <see cref="CreateDefaultJsonClient"/> keeps that one under test.
        /// </summary>
        protected DatabentoHistoricalJsonClient CreateJsonClient()
        {
            DatabentoHistoricalOptions options = new DatabentoHistoricalOptions { ApiKey = this.ApiKey };
            HttpClient http = new HttpClient(new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All }, disposeHandler: true)
            {
                BaseAddress = options.BaseUri,
                Timeout = options.Timeout,
            };
            http.DefaultRequestHeaders.UserAgent.ParseAdd(options.UserAgent ?? "DatabentoJsonClient/1.0");
            http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.ASCII.GetBytes(this.ApiKey + ":")));

            CapturingHttpTransport transport = new CapturingHttpTransport(http);
            this.capturingTransports.Add(transport);
            return new DatabentoHistoricalJsonClient(options, transport);
        }

        /// <summary>
        /// Creates a JSON client on its own default transport, which the response guard doesn't see.
        /// </summary>
        protected DatabentoHistoricalJsonClient CreateDefaultJsonClient()
            => new DatabentoHistoricalJsonClient(new DatabentoHistoricalOptions { ApiKey = this.ApiKey });

        protected DatabentoHistoricalClient CreateBinaryClient()
            => new DatabentoHistoricalClient(new DatabentoHistoricalOptions { ApiKey = this.ApiKey });

        /// <summary>
        /// Fetches the raw response body for a <c>timeseries.get_range</c> request. Used by diagnostic tests to expose the actual API JSON when deserialization fails.
        /// </summary>
        protected string FetchRawTimeseries(string dataset, string schema, string symbol, string start, string end)
        {
            using(HttpClient http = new HttpClient())
            {
                string auth = Convert.ToBase64String(Encoding.ASCII.GetBytes(this.ApiKey + ":"));
                http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", auth);

                string requestUrl = "https://hist.databento.com/v0/timeseries.get_range"
                    + "?dataset=" + Uri.EscapeDataString(dataset)
                    + "&schema=" + Uri.EscapeDataString(schema)
                    + "&symbols=" + Uri.EscapeDataString(symbol)
                    + "&start=" + Uri.EscapeDataString(start)
                    + "&end=" + Uri.EscapeDataString(end)
                    + "&stype_in=raw_symbol&pretty_px=true&pretty_ts=true&encoding=json&compression=none";

                return http.GetStringAsync(requestUrl).GetAwaiter().GetResult();
            }
        }

        /// <summary>
        /// Fetches a <c>timeseries.get_range</c> request as JSON without pretty prices and timestamps, as a batch job writes it by default, with each record naming its symbol.
        /// </summary>
        protected async Task<byte[]> FetchPlainJsonTimeseriesAsync(string dataset, string schema, string symbol, string start, string end)
        {
            using(HttpClient http = new HttpClient())
            {
                string auth = Convert.ToBase64String(Encoding.ASCII.GetBytes(this.ApiKey + ":"));
                http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", auth);

                string requestUrl = "https://hist.databento.com/v0/timeseries.get_range"
                    + "?dataset=" + Uri.EscapeDataString(dataset)
                    + "&schema=" + Uri.EscapeDataString(schema)
                    + "&symbols=" + Uri.EscapeDataString(symbol)
                    + "&start=" + Uri.EscapeDataString(start)
                    + "&end=" + Uri.EscapeDataString(end)
                    + "&stype_in=raw_symbol&pretty_px=false&pretty_ts=false&map_symbols=true&encoding=json&compression=none";

                return await http.GetByteArrayAsync(requestUrl).ConfigureAwait(false);
            }
        }

        /// <summary>
        /// Fails the test when a response it received doesn't match its model: a key the API sent that no property maps, or a mapped property that never arrived.
        /// </summary>
        public void Dispose()
        {
            List<string> problems = new List<string>();
            foreach(CapturingHttpTransport transport in this.capturingTransports)
            {
                foreach(CapturedResponse response in transport.Responses)
                {
                    problems.AddRange(ResponseModelGuard.Check(response));
                }
            }

            GC.SuppressFinalize(this);
            if(problems.Count > 0)
            {
                throw new InvalidOperationException("The API's responses don't match the response models:" + Environment.NewLine
                    + string.Join(Environment.NewLine, problems.Distinct()));
            }
        }
    }
}
