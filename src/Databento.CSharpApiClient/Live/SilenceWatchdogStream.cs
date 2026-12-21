using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Databento.CSharpApiClient.Live
{
    /// <summary>
    /// Reads a live session's stream with a watchdog on every read from it: the <c>silence</c> source is cancelled when one waits longer than the timeout, so a read whose token is linked to it
    /// ends. Records already read and buffered by the decoder are not waited for, so a busy session sets no timer per record.
    /// </summary>
    /// <remarks>
    /// It owns the stream it reads, the session's decompressor in a zstd session, and disposes it with itself. Disposing during a read is safe: the stream is disposed once the read returns,
    /// since a decompressor cannot be disposed under a read in progress; the client closes the connection first, which ends the read.
    /// </remarks>
    internal sealed class SilenceWatchdogStream : Stream
    {
        private readonly Stream inner;
        private readonly CancellationTokenSource silence;
        private readonly Func<TimeSpan> timeout;
        private readonly object gate = new object();
        private bool reading;
        private bool disposed;

        /// <summary>Initialises a stream that reads <paramref name="inner"/> under the watchdog.</summary>
        /// <param name="inner">The session's stream, which this one disposes</param>
        /// <param name="silence">Cancelled when a read waits longer than the timeout; the reader links its token to it</param>
        /// <param name="timeout">The longest a read may wait, read at each read</param>
        public SilenceWatchdogStream(Stream inner, CancellationTokenSource silence, Func<TimeSpan> timeout)
        {
            this.inner = inner;
            this.silence = silence;
            this.timeout = timeout;
        }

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
            return this.ReadAsync(buffer.AsMemory(offset, count), CancellationToken.None).AsTask().GetAwaiter().GetResult();
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            return this.ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            lock(this.gate)
            {
                ObjectDisposedException.ThrowIf(this.disposed, this);
                this.reading = true;
            }

            try
            {
                this.silence.CancelAfter(this.timeout());
                return await this.inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                try
                {
                    this.silence.CancelAfter(Timeout.InfiniteTimeSpan);
                }
                catch(ObjectDisposedException)
                {
                    // the session was closed during the read, whose own outcome is the one to report
                }

                bool disposeNow;
                lock(this.gate)
                {
                    this.reading = false;
                    disposeNow = this.disposed;
                }

                if(disposeNow)
                {
                    this.inner.Dispose();
                }
            }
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
                bool disposeNow;
                lock(this.gate)
                {
                    disposeNow = !this.disposed && !this.reading;
                    this.disposed = true;
                }

                if(disposeNow)
                {
                    this.inner.Dispose();
                }
            }

            base.Dispose(disposing);
        }
    }
}
