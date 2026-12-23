// Ignore Spelling: Databento Dbn Zstd gzip

using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

using Databento.CSharpApiClient.DataModel.Dbn;
using Databento.CSharpApiClient.DataModel.Json;
using Databento.CSharpApiClient.Transport;

using Xunit;
using Xunit.Abstractions;

namespace Databento.CSharpApiClient.IntegrationTests
{
    /// <summary>
    /// Zstd timeseries responses against the live API: the same request asked for with today's gzip negotiation and with <see cref="DataCompression.Zstd"/> gives the same records, and the
    /// test reports the bytes on the wire, the encoding the API answered with and the time of each, the comparison that decides the default. Each test sends two billed requests.
    /// </summary>
    public class ZstdTests : IntegrationTestBase
    {
        private static readonly DateTimeOffset Start = new DateTimeOffset(2022, 5, 16, 13, 30, 0, TimeSpan.Zero);
        private static readonly DateTimeOffset End = new DateTimeOffset(2022, 5, 16, 14, 30, 0, TimeSpan.Zero);

        private readonly ITestOutputHelper testOutput;

        public ZstdTests(ITestOutputHelper testOutput)
        {
            this.testOutput = testOutput;
        }

        [SkippableFact]
        public async Task GetTrades_Dbn_ZstdGivesTheSameRecordsAsTheDefaultNegotiation()
        {
            this.SkipIfNoApiKey();

            WireCountingTransport gzipWire = new WireCountingTransport(this.ApiKey, "application/octet-stream");
            WireCountingTransport zstdWire = new WireCountingTransport(this.ApiKey, "application/octet-stream");
            using DatabentoHistoricalClient gzip = new DatabentoHistoricalClient(this.Options(DataCompression.None), gzipWire);
            using DatabentoHistoricalClient zstd = new DatabentoHistoricalClient(this.Options(DataCompression.Zstd), zstdWire);

            Stopwatch gzipTime = Stopwatch.StartNew();
            TradeRecordDbn[] fromGzip = await gzip.GetTradesAsync(Datasets.XnasItch, "SPY", Start, End);
            gzipTime.Stop();
            Stopwatch zstdTime = Stopwatch.StartNew();
            TradeRecordDbn[] fromZstd = await zstd.GetTradesAsync(Datasets.XnasItch, "SPY", Start, End);
            zstdTime.Stop();

            Assert.NotEmpty(fromGzip);
            Assert.Equal(fromGzip.Select(Describe), fromZstd.Select(Describe));
            this.Report("DBN trades", fromGzip.Length, gzipWire, gzipTime, zstdWire, zstdTime);
        }

        [SkippableFact]
        public async Task GetTrades_Json_ZstdGivesTheSameRecordsAsTheDefaultNegotiation()
        {
            this.SkipIfNoApiKey();

            WireCountingTransport gzipWire = new WireCountingTransport(this.ApiKey, "application/json");
            WireCountingTransport zstdWire = new WireCountingTransport(this.ApiKey, "application/json");
            using DatabentoHistoricalJsonClient gzip = new DatabentoHistoricalJsonClient(this.Options(DataCompression.None), gzipWire);
            using DatabentoHistoricalJsonClient zstd = new DatabentoHistoricalJsonClient(this.Options(DataCompression.Zstd), zstdWire);

            Stopwatch gzipTime = Stopwatch.StartNew();
            TradeRecordJson[] fromGzip = await gzip.GetTradesAsync(Datasets.XnasItch, "SPY", Start, End);
            gzipTime.Stop();
            Stopwatch zstdTime = Stopwatch.StartNew();
            TradeRecordJson[] fromZstd = await zstd.GetTradesAsync(Datasets.XnasItch, "SPY", Start, End);
            zstdTime.Stop();

            Assert.NotEmpty(fromGzip);
            Assert.Equal(fromGzip.Select(record => JsonSerializer.Serialize(record)), fromZstd.Select(record => JsonSerializer.Serialize(record)));
            this.Report("JSON trades", fromGzip.Length, gzipWire, gzipTime, zstdWire, zstdTime);
        }

        private DatabentoHistoricalOptions Options(DataCompression compression)
        {
            return new DatabentoHistoricalOptions
            {
                ApiKey = this.ApiKey,
                Compression = compression,
            };
        }

        private static string Describe(TradeRecordDbn record)
        {
            return string.Join("|", record.InstrumentId, record.TsEventUtc.Ticks, record.TsReceivedUtc.Ticks, record.Sequence, record.Price, record.Size);
        }

        private void Report(string what, int recordCount, WireCountingTransport gzip, Stopwatch gzipTime, WireCountingTransport zstd, Stopwatch zstdTime)
        {
            this.testOutput.WriteLine(
                "{0}, {1} records: gzip asked {2:N0} bytes on the wire (Content-Encoding: {3}) in {4:N0} ms; zstd {5:N0} bytes (Content-Encoding: {6}) in {7:N0} ms; zstd/gzip size {8:P1}",
                what,
                recordCount,
                gzip.WireBytes,
                gzip.ContentEncoding ?? "none",
                gzipTime.ElapsedMilliseconds,
                zstd.WireBytes,
                zstd.ContentEncoding ?? "none",
                zstdTime.ElapsedMilliseconds,
                (double)zstd.WireBytes / gzip.WireBytes);
        }

        /// <summary>
        /// Sends like the client's own transport, asking for gzip, but counts the response's bytes as they arrive, before the gzip is decoded, which the transport then does itself.
        /// </summary>
        private sealed class WireCountingTransport : IHttpTransport
        {
            private readonly HttpClient http;

            private CountingStream countingStream;

            public WireCountingTransport(string apiKey, string accept)
            {
                DatabentoHistoricalOptions defaults = new DatabentoHistoricalOptions();
                this.http = new HttpClient(new HttpClientHandler { AutomaticDecompression = DecompressionMethods.None }, disposeHandler: true)
                {
                    BaseAddress = defaults.BaseUri,
                    Timeout = defaults.Timeout,
                };
                this.http.DefaultRequestHeaders.UserAgent.ParseAdd(defaults.UserAgent);
                this.http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue(accept));
                this.http.DefaultRequestHeaders.AcceptEncoding.Add(new StringWithQualityHeaderValue("gzip"));
                this.http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.ASCII.GetBytes(apiKey + ":")));
            }

            public long WireBytes => this.countingStream?.Count ?? 0;

            public string ContentEncoding { get; private set; }

            public async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                HttpResponseMessage response = await this.http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
                if(!response.IsSuccessStatusCode)
                {
                    return response;
                }

                this.ContentEncoding = response.Content.Headers.ContentEncoding.FirstOrDefault();
                this.countingStream = new CountingStream(await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false));
                Stream bodyStream = this.ContentEncoding == "gzip" ? new GZipStream(this.countingStream, CompressionMode.Decompress) : this.countingStream;
                HttpResponseMessage decoded = new HttpResponseMessage(response.StatusCode)
                {
                    Content = new StreamContent(bodyStream),
                    RequestMessage = response.RequestMessage,
                };
                decoded.Content.Headers.ContentType = response.Content.Headers.ContentType;
                return decoded;
            }

            public void Dispose()
            {
                this.http.Dispose();
            }
        }

        private sealed class CountingStream : Stream
        {
            private readonly Stream wireStream;

            public CountingStream(Stream wireStream)
            {
                this.wireStream = wireStream;
            }

            public long Count { get; private set; }

            public override bool CanRead => true;

            public override bool CanSeek => false;

            public override bool CanWrite => false;

            public override long Length => throw new NotSupportedException();

            public override long Position
            {
                get => throw new NotSupportedException();
                set => throw new NotSupportedException();
            }

            public override int Read(byte[] buffer, int offset, int count)
            {
                int bytesRead = this.wireStream.Read(buffer, offset, count);
                this.Count += bytesRead;
                return bytesRead;
            }

            public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            {
                int bytesRead = await this.wireStream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
                this.Count += bytesRead;
                return bytesRead;
            }

            public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            {
                return this.ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
            }

            public override void Flush()
            {
            }

            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

            public override void SetLength(long value) => throw new NotSupportedException();

            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

            protected override void Dispose(bool disposing)
            {
                if(disposing)
                {
                    this.wireStream.Dispose();
                }

                base.Dispose(disposing);
            }
        }
    }
}
