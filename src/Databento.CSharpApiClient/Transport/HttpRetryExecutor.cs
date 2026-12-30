using System;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;

namespace Databento.CSharpApiClient.Transport
{
    /// <summary>
    /// Single source of truth for transient-error retry behavior shared by both clients: exponential backoff with equal jitter, an honored <c>Retry-After</c> header, and a delay cap.
    /// Retries only idempotent requests — callers performing non-idempotent writes (e.g. batch.submit_job) must pass <paramref name="retryEnabled"/> = false.
    /// </summary>
    internal static class HttpRetryExecutor
    {
        /// <summary>
        /// Sends a request (rebuilt per attempt via <paramref name="createRequest"/>, since an <see cref="HttpRequestMessage"/> and its content cannot be reused) and retries transient failures
        /// (HTTP 429 and 5xx, and a connection that drops before any response). Returns the first non-transient or final response, undisposed — the caller owns disposal.
        /// A connection still dropping on the last attempt throws its own <see cref="HttpRequestException"/>.
        /// </summary>
        public static async Task<HttpResponseMessage> SendWithRetryAsync(
            IHttpTransport transport,
            Func<HttpRequestMessage> createRequest,
            DatabentoHistoricalOptions options,
            bool retryEnabled,
            CancellationToken cancellationToken)
        {
            int maxRetries = retryEnabled ? Math.Max(0, options.MaxRetries) : 0;

            for(int attempt = 0; ; ++attempt)
            {
                HttpResponseMessage response = null;
                try
                {
                    using(HttpRequestMessage request = createRequest())
                    {
                        response = await transport.SendAsync(request, cancellationToken).ConfigureAwait(false);
                    }
                }
                catch(HttpRequestException ex) when(attempt < maxRetries && IsDroppedConnection(ex))
                {
                }

                bool isTransient = response == null || (int)response.StatusCode == 429 || (int)response.StatusCode >= 500;
                if(!isTransient || attempt >= maxRetries)
                {
                    return response;
                }

                TimeSpan delay = ComputeDelay(attempt, options, response);
                response?.Dispose();
                await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
            }
        }

        /// <summary>
        /// Tells whether an open connection was closed or reset before the response's headers came, such as an idle one the server had just closed.
        /// A host that cannot be reached is not: its error is of the connecting, name lookup or TLS step.
        /// </summary>
        private static bool IsDroppedConnection(HttpRequestException exception)
        {
            // .NET names a connection closed without an answer ResponseEnded, and gives a reset one no more than the IOException inside
            return exception.HttpRequestError == HttpRequestError.ResponseEnded
                || (exception.HttpRequestError == HttpRequestError.Unknown && exception.StatusCode == null && exception.InnerException is IOException);
        }

        private static TimeSpan ComputeDelay(int attempt, DatabentoHistoricalOptions options, HttpResponseMessage response)
        {
            TimeSpan maxDelay = options.MaxRetryDelay > TimeSpan.Zero ? options.MaxRetryDelay : TimeSpan.FromSeconds(30);

            // A server-provided Retry-After (delta-seconds or HTTP-date) wins over computed backoff.
            RetryConditionHeaderValue retryAfter = response?.Headers.RetryAfter;
            if(retryAfter != null)
            {
                if(retryAfter.Delta.HasValue && retryAfter.Delta.Value > TimeSpan.Zero)
                {
                    return Min(retryAfter.Delta.Value, maxDelay);
                }

                if(retryAfter.Date.HasValue)
                {
                    TimeSpan untilRetryDate = retryAfter.Date.Value - DateTimeOffset.UtcNow;
                    if(untilRetryDate > TimeSpan.Zero)
                    {
                        return Min(untilRetryDate, maxDelay);
                    }
                }
            }

            // Exponential backoff with "equal jitter": half fixed + half random, decorrelating concurrent
            // clients so they do not retry in lockstep (thundering herd) while still backing off.
            double baseMilliseconds = options.RetryBaseDelay.TotalMilliseconds * Math.Pow(2, attempt);
            double cappedMilliseconds = Math.Min(baseMilliseconds, maxDelay.TotalMilliseconds);
            double halfMilliseconds = cappedMilliseconds / 2.0;
            double jitteredMilliseconds = halfMilliseconds + (Random.Shared.NextDouble() * halfMilliseconds);
            return TimeSpan.FromMilliseconds(jitteredMilliseconds);
        }

        private static TimeSpan Min(TimeSpan first, TimeSpan second) => first < second ? first : second;
    }
}
