using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Databento.CSharpApiClient.Transport
{
    /// <summary>
    /// Default <see cref="IHttpTransport"/> implementation backed by a real <see cref="HttpClient"/>. Uses <see cref="HttpCompletionOption.ResponseHeadersRead"/> so large response bodies can be
    /// streamed without buffering the entire payload in memory. The client's <see cref="HttpClient.Timeout"/> then ends only the wait for the headers, so the transport applies it to the body too:
    /// a read of the body that receives nothing for that long throws <see cref="TimeoutException"/>.
    /// </summary>
    public sealed class DefaultHttpTransport : IHttpTransport
    {
        private readonly HttpClient httpClient;
        private readonly TimeProvider timeProvider;

        /// <summary>
        /// Initializes a new instance wrapping the supplied <paramref name="httpClient"/>. The transport takes ownership of the client and disposes it on <see cref="Dispose"/>.
        /// </summary>
        /// <param name="httpClient">Configured <see cref="HttpClient"/> with base address and auth headers set.</param>
        public DefaultHttpTransport(HttpClient httpClient)
            : this(httpClient, TimeProvider.System)
        {
        }

        /// <summary>
        /// Initializes a transport that times the reads of the body on the given clock; the tests use one they move.
        /// </summary>
        /// <param name="httpClient">Configured <see cref="HttpClient"/> with base address and auth headers set.</param>
        /// <param name="timeProvider">The clock</param>
        internal DefaultHttpTransport(HttpClient httpClient, TimeProvider timeProvider)
        {
            this.httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
            this.timeProvider = timeProvider;
        }

        /// <inheritdoc/>
        public async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            HttpResponseMessage response = await this.httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            if(this.httpClient.Timeout != Timeout.InfiniteTimeSpan)
            {
                response.Content = new ResponseTimeoutContent(response.Content, this.httpClient.Timeout, this.timeProvider);
            }

            return response;
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            this.httpClient.Dispose();
        }
    }
}
