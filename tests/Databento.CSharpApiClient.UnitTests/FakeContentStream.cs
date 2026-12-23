using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Databento.CSharpApiClient.UnitTests
{
    /// <summary>
    /// A response body for streaming tests: it serves the given bytes, can fail with an <see cref="IOException"/> once a set number of bytes has been read (a connection dropping mid-body),
    /// and records whether it was disposed.
    /// </summary>
    internal sealed class FakeContentStream : MemoryStream
    {
        private readonly long failAfterBytes;

        public FakeContentStream(byte[] contentBytes, long failAfterBytes = long.MaxValue)
            : base(contentBytes, writable: false)
        {
            this.failAfterBytes = failAfterBytes;
        }

        public bool IsDisposed { get; private set; }

        public override int Read(byte[] buffer, int offset, int count)
        {
            if(this.Position >= this.failAfterBytes)
            {
                throw new IOException("The connection dropped.");
            }

            int allowed = (int)Math.Min(count, this.failAfterBytes - this.Position);
            return base.Read(buffer, offset, allowed);
        }

        public override int Read(Span<byte> buffer)
        {
            byte[] chunkBytes = new byte[buffer.Length];
            int bytesRead = this.Read(chunkBytes, 0, chunkBytes.Length);
            chunkBytes.AsSpan(0, bytesRead).CopyTo(buffer);
            return bytesRead;
        }

        public override int ReadByte()
        {
            byte[] singleByte = new byte[1];
            return this.Read(singleByte, 0, 1) == 0 ? -1 : singleByte[0];
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            return Task.FromResult(this.Read(buffer, offset, count));
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            return new ValueTask<int>(this.Read(buffer.Span));
        }

        protected override void Dispose(bool disposing)
        {
            this.IsDisposed = true;
            base.Dispose(disposing);
        }
    }
}
