using System;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Databento.CSharpApiClient.Transport
{
    /// <summary>
    /// Reads a response's body and ends a read that waits longer than the timeout with <see cref="TimeoutException"/>. Each read has the whole timeout, so a body that keeps coming is never cut off,
    /// however long it takes, and the time between reads, while the caller is busy with the data, does not count.
    /// </summary>
    internal sealed class ResponseTimeoutStream : Stream
    {
        private readonly Stream bodyStream;
        private readonly TimeSpan readTimeout;
        private readonly TimeProvider timeProvider;

        /// <summary>
        /// Initializes a stream that reads <paramref name="bodyStream"/>, and disposes it when it is disposed.
        /// </summary>
        /// <param name="bodyStream">The response's body</param>
        /// <param name="readTimeout">The longest one read may wait</param>
        /// <param name="timeProvider">The clock the wait is measured on</param>
        public ResponseTimeoutStream(Stream bodyStream, TimeSpan readTimeout, TimeProvider timeProvider)
        {
            this.bodyStream = bodyStream;
            this.readTimeout = readTimeout;
            this.timeProvider = timeProvider;
        }

        public override bool CanRead => this.bodyStream.CanRead;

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
            // the body's own synchronous read cannot be canceled, so it could not time out
            return this.ReadAsync(buffer.AsMemory(offset, count), CancellationToken.None).AsTask().GetAwaiter().GetResult();
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            return this.ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            using(CancellationTokenSource timeoutCancellation = new CancellationTokenSource(this.readTimeout, this.timeProvider))
            using(CancellationTokenSource linkedCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutCancellation.Token))
            {
                try
                {
                    return await this.bodyStream.ReadAsync(buffer, linkedCancellation.Token).ConfigureAwait(false);
                }
                catch(OperationCanceledException ex) when(timeoutCancellation.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
                {
                    throw new TimeoutException(
                        string.Format(CultureInfo.InvariantCulture, "The server sent nothing more of the response's body for {0}, the client's timeout.", this.readTimeout),
                        ex);
                }
                catch(OperationCanceledException ex) when(cancellationToken.IsCancellationRequested)
                {
                    // thrown with the caller's token, which it may compare, rather than the linked one's
                    throw new TaskCanceledException(ex.Message, ex, cancellationToken);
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
                this.bodyStream.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
