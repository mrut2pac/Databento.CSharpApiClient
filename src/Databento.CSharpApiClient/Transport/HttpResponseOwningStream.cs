using System;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Databento.CSharpApiClient.Transport
{
    /// <summary>
    /// Wraps the content stream of an <see cref="HttpResponseMessage"/> and disposes the response (releasing the underlying connection) when the stream is disposed.
    /// This lets a streaming download be handed to a caller with a single <see cref="IDisposable"/> to manage, without buffering the (potentially multi-gigabyte) payload into memory.
    /// </summary>
    internal sealed class HttpResponseOwningStream : Stream
    {
        private readonly Stream contentStream;
        private readonly HttpResponseMessage response;

        public HttpResponseOwningStream(Stream contentStream, HttpResponseMessage response)
        {
            this.contentStream = contentStream ?? throw new ArgumentNullException(nameof(contentStream));
            this.response = response ?? throw new ArgumentNullException(nameof(response));
        }

        public override bool CanRead => this.contentStream.CanRead;

        public override bool CanSeek => this.contentStream.CanSeek;

        public override bool CanWrite => false;

        public override long Length => this.contentStream.Length;

        public override long Position
        {
            get => this.contentStream.Position;
            set => this.contentStream.Position = value;
        }

        public override void Flush() => this.contentStream.Flush();

        public override int Read(byte[] buffer, int offset, int count) => this.contentStream.Read(buffer, offset, count);

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            => this.contentStream.ReadAsync(buffer, offset, count, cancellationToken);

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            => this.contentStream.ReadAsync(buffer, cancellationToken);

        public override long Seek(long offset, SeekOrigin origin) => this.contentStream.Seek(offset, origin);

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if(disposing)
            {
                this.contentStream.Dispose();
                this.response.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
