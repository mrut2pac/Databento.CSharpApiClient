using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Databento.CSharpApiClient.Live
{
    /// <summary>
    /// The read side of a live session's connection after the handshake: the bytes the handshake read past its last line, then the connection. It tells whether the connection has ended, so
    /// data cut short by the end, a record or a zstd frame, can be reported as the connection closing. Disposing it leaves the connection open; the client closes that.
    /// </summary>
    internal sealed class LiveConnectionReadStream : Stream
    {
        private readonly byte[] prefixBytes;
        private readonly Stream connectionStream;
        private int prefixPosition;

        /// <summary>
        /// Initializes a stream that reads <paramref name="prefixBytes"/>, then <paramref name="connectionStream"/>.
        /// </summary>
        /// <param name="prefixBytes">The bytes already read from the connection after the handshake's last line</param>
        /// <param name="connectionStream">The connection, positioned after them</param>
        public LiveConnectionReadStream(byte[] prefixBytes, Stream connectionStream)
        {
            this.prefixBytes = prefixBytes;
            this.connectionStream = connectionStream;
        }

        /// <summary>
        /// Gets whether a read of the connection has returned its end.
        /// </summary>
        public bool Ended { get; private set; }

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
            return this.Read(buffer.AsSpan(offset, count));
        }

        public override int Read(Span<byte> buffer)
        {
            int prefixBytesRead = this.ReadPrefix(buffer);
            return prefixBytesRead > 0 ? prefixBytesRead : this.Track(this.connectionStream.Read(buffer), buffer.Length);
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            return this.ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            int prefixBytesRead = this.ReadPrefix(buffer.Span);
            if(prefixBytesRead > 0)
            {
                return prefixBytesRead;
            }

            return this.Track(await this.connectionStream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false), buffer.Length);
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        private int ReadPrefix(Span<byte> buffer)
        {
            int copiedByteCount = Math.Min(buffer.Length, this.prefixBytes.Length - this.prefixPosition);
            this.prefixBytes.AsSpan(this.prefixPosition, copiedByteCount).CopyTo(buffer);
            this.prefixPosition += copiedByteCount;
            return copiedByteCount;
        }

        private int Track(int bytesRead, int requestedCount)
        {
            if(bytesRead == 0 && requestedCount > 0)
            {
                this.Ended = true;
            }

            return bytesRead;
        }
    }
}
