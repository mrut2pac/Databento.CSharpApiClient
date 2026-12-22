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
        private readonly byte[] prefix;
        private readonly Stream connection;
        private int prefixPosition;

        /// <summary>Initializes a stream that reads <paramref name="prefix"/>, then <paramref name="connection"/>.</summary>
        /// <param name="prefix">The bytes already read from the connection after the handshake's last line</param>
        /// <param name="connection">The connection, positioned after them</param>
        public LiveConnectionReadStream(byte[] prefix, Stream connection)
        {
            this.prefix = prefix;
            this.connection = connection;
        }

        /// <summary>Gets whether a read of the connection has returned its end.</summary>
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
            int fromPrefix = this.ReadPrefix(buffer);
            return fromPrefix > 0 ? fromPrefix : this.Track(this.connection.Read(buffer), buffer.Length);
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            return this.ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            int fromPrefix = this.ReadPrefix(buffer.Span);
            if(fromPrefix > 0)
            {
                return fromPrefix;
            }

            return this.Track(await this.connection.ReadAsync(buffer, cancellationToken).ConfigureAwait(false), buffer.Length);
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        private int ReadPrefix(Span<byte> buffer)
        {
            int count = Math.Min(buffer.Length, this.prefix.Length - this.prefixPosition);
            this.prefix.AsSpan(this.prefixPosition, count).CopyTo(buffer);
            this.prefixPosition += count;
            return count;
        }

        private int Track(int read, int asked)
        {
            if(read == 0 && asked > 0)
            {
                this.Ended = true;
            }

            return read;
        }
    }
}
