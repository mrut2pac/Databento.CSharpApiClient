using System;

namespace Databento.CSharpApiClient
{
    /// <summary>
    /// Configuration options of the Historical API clients, <see cref="DatabentoHistoricalClient"/> and <see cref="DatabentoHistoricalJsonClient"/>, passed at construction time.
    /// Named <c>DatabentoOptions</c> before 4.0.
    /// </summary>
    public sealed class DatabentoHistoricalOptions
    {
        /// <summary>
        /// Historical API base URL. Defaults to <c>https://hist.databento.com/v0/</c>.
        /// </summary>
        public Uri BaseUri { get; set; } = new Uri("https://hist.databento.com/v0/");

        /// <summary>
        /// Databento API key used for HTTP Basic authentication. Required.
        /// </summary>
        public string ApiKey { get; set; }

        /// <summary>
        /// Value sent in the <c>User-Agent</c> header. Defaults to <c>DatabentoClient/1.0</c>.
        /// </summary>
        public string UserAgent { get; set; } = DatabentoConstants.DefaultHistoricalUserAgent;

        /// <summary>
        /// The longest a request waits for the server: for the response's headers, and then for each next piece of its body. Default: 5 minutes. It does not limit the whole download, so a large one
        /// that keeps coming is never cut off, and the time the caller spends between reads does not count. A successful response whose body stalls throws <see cref="TimeoutException"/>; headers
        /// that do not come throw <see cref="System.Threading.Tasks.TaskCanceledException"/>, as <see cref="System.Net.Http.HttpClient"/> does.
        /// A client given its own transport leaves the timeout to it.
        /// </summary>
        public TimeSpan Timeout { get; set; } = TimeSpan.FromMinutes(5);

        /// <summary>
        /// Maximum number of automatic retries on transient HTTP errors (429, 5xx) and when no response arrives, because the host cannot be reached or the connection drops.
        /// Default: 3. Values below 0 are treated as 0. A timeout is not retried, and submitting a batch job never is.
        /// </summary>
        public int MaxRetries { get; set; } = 3;

        /// <summary>
        /// Base delay for exponential backoff between retries. Default: 1 second.
        /// </summary>
        public TimeSpan RetryBaseDelay { get; set; } = TimeSpan.FromSeconds(1);

        /// <summary>
        /// Upper bound for a single backoff delay (also caps a server-provided Retry-After). Default: 30 seconds.
        /// </summary>
        public TimeSpan MaxRetryDelay { get; set; } = TimeSpan.FromSeconds(30);

        /// <summary>
        /// Whether responses are requested compressed (gzip), which the runtime then decodes transparently. Default: <c>true</c>, and worth roughly an order of magnitude on a JSON timeseries
        /// response; the API sends DBN uncompressed whatever is asked, which <see cref="Compression"/> covers instead. Set it to <c>false</c> only to work around an intermediary that
        /// mishandles a content encoding. Batch artifact downloads never negotiate compression, and this does not affect them.
        /// </summary>
        public bool RequestCompressedResponses { get; set; } = true;

        /// <summary>
        /// The compression timeseries responses are asked for in, as the API's <c>compression</c> parameter; the client decompresses them as it reads. Other requests and batch downloads
        /// are not affected. Default: <see langword="null"/>, each client's own: <see cref="DataCompression.Zstd"/> for <see cref="DatabentoHistoricalClient"/>, since the API sends DBN
        /// uncompressed otherwise (a third of the bytes, measured on an hour of trades), and <see cref="DataCompression.None"/> for <see cref="DatabentoHistoricalJsonClient"/>, whose
        /// responses <see cref="RequestCompressedResponses"/> already gzips about as small.
        /// </summary>
        public DataCompression? Compression { get; set; }

        /// <summary>
        /// A copy of these options, which a client keeps, so changes made to these after the client was built do not reach it. Every property is copied, those added later too; a shallow copy is
        /// a whole one while every property is immutable, which a mutable one added later would need a deep copy for.
        /// </summary>
        internal DatabentoHistoricalOptions Clone()
        {
            return (DatabentoHistoricalOptions)this.MemberwiseClone();
        }
    }
}
