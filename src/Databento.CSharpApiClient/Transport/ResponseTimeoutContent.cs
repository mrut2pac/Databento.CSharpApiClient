using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Databento.CSharpApiClient.Transport
{
    /// <summary>
    /// A response's content whose body is read through a <see cref="ResponseTimeoutStream"/>, whether as a stream or as a whole. It has the headers of the content it wraps, and disposes it.
    /// </summary>
    internal sealed class ResponseTimeoutContent : HttpContent
    {
        private readonly HttpContent responseContent;
        private readonly TimeSpan readTimeout;
        private readonly TimeProvider timeProvider;

        /// <summary>
        /// Initializes the content that reads <paramref name="responseContent"/> with a timeout.
        /// </summary>
        /// <param name="responseContent">The response's own content</param>
        /// <param name="readTimeout">The longest one read of the body may wait</param>
        /// <param name="timeProvider">The clock the wait is measured on</param>
        public ResponseTimeoutContent(HttpContent responseContent, TimeSpan readTimeout, TimeProvider timeProvider)
        {
            this.responseContent = responseContent;
            this.readTimeout = readTimeout;
            this.timeProvider = timeProvider;

            foreach(KeyValuePair<string, IEnumerable<string>> header in responseContent.Headers)
            {
                this.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }
        }

        protected override async Task<Stream> CreateContentReadStreamAsync()
        {
            return this.WithTimeout(await this.responseContent.ReadAsStreamAsync().ConfigureAwait(false));
        }

        protected override Stream CreateContentReadStream(CancellationToken cancellationToken)
        {
            return this.WithTimeout(this.responseContent.ReadAsStream(cancellationToken));
        }

        protected override Task SerializeToStreamAsync(Stream stream, TransportContext context)
        {
            return this.SerializeToStreamAsync(stream, context, CancellationToken.None);
        }

        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext context, CancellationToken cancellationToken)
        {
            using(Stream bodyStream = this.WithTimeout(await this.responseContent.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false)))
            {
                await bodyStream.CopyToAsync(stream, cancellationToken).ConfigureAwait(false);
            }
        }

        protected override void SerializeToStream(Stream stream, TransportContext context, CancellationToken cancellationToken)
        {
            using(Stream bodyStream = this.WithTimeout(this.responseContent.ReadAsStream(cancellationToken)))
            {
                bodyStream.CopyTo(stream);
            }
        }

        protected override bool TryComputeLength(out long length)
        {
            // the Content-Length header, when the response has one, was copied with the others
            length = 0;
            return false;
        }

        protected override void Dispose(bool disposing)
        {
            if(disposing)
            {
                this.responseContent.Dispose();
            }

            base.Dispose(disposing);
        }

        private ResponseTimeoutStream WithTimeout(Stream bodyStream)
        {
            return new ResponseTimeoutStream(bodyStream, this.readTimeout, this.timeProvider);
        }
    }
}
