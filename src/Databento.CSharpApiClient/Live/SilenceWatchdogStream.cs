using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Databento.CSharpApiClient.Live
{
    /// <summary>
    /// Reads a live session's stream and ends a read that has waited longer than the silence timeout with <see cref="TimeoutException"/>, which the client reports as a heartbeat timeout. Each
    /// read notes when it started, and one timer per session checks, every second or a quarter of the timeout if that is shorter, whether the read pending has waited too long. Only the time a
    /// read waits counts, not the time between reads, while the reader is busy with its records.
    /// </summary>
    /// <remarks>
    /// A read whose bytes come as the check cancels it returns them, and the canceled wait is replaced, so data that came in time never fails the session. The decision is the timestamp's,
    /// not the timer's: a read is canceled only once it has waited longer than the timeout. The stream owns the one it reads, the session's decompressor in a zstd session, and disposes it once
    /// no read is in progress, since a decompressor cannot be disposed under one: disposing this stream cancels a pending read, which disposes the stream under it as it ends.
    /// </remarks>
    internal sealed class SilenceWatchdogStream : Stream
    {
        private static readonly TimeSpan LongestCheckInterval = TimeSpan.FromSeconds(1);

        private readonly Stream inner;
        private readonly Func<TimeSpan> timeout;
        private readonly Func<long> nowMilliseconds;
        private readonly TimeSpan? checkInterval;
        private readonly Timer timer;
        private readonly object gate = new object();
        private CancellationTokenSource wait = new CancellationTokenSource();
        private long readStartedMs;
        private bool reading;
        private bool disposed;

        /// <summary>Initializes a stream that reads <paramref name="inner"/> under the watchdog, on the system's clock.</summary>
        /// <param name="inner">The session's stream, which this one disposes</param>
        /// <param name="timeout">The longest a read may wait, read at each check</param>
        public SilenceWatchdogStream(Stream inner, Func<TimeSpan> timeout)
            : this(inner, timeout, () => Environment.TickCount64, null)
        {
        }

        /// <summary>Initializes a stream on the given clock, checking at the given interval; the tests use a clock they move and an interval long enough to check themselves.</summary>
        /// <param name="inner">The session's stream, which this one disposes</param>
        /// <param name="timeout">The longest a read may wait, read at each check</param>
        /// <param name="nowMilliseconds">The clock, in milliseconds</param>
        /// <param name="checkInterval">How often the timer checks; <see langword="null"/> for a second, or a quarter of the timeout if that is shorter</param>
        internal SilenceWatchdogStream(Stream inner, Func<TimeSpan> timeout, Func<long> nowMilliseconds, TimeSpan? checkInterval)
        {
            this.inner = inner;
            this.timeout = timeout;
            this.nowMilliseconds = nowMilliseconds;
            this.checkInterval = checkInterval;
            this.timer = new Timer(_ => this.OnTimer());
            this.timer.Change(this.NextCheck(), Timeout.InfiniteTimeSpan);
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
            CancellationTokenSource readWait;
            lock(this.gate)
            {
                ObjectDisposedException.ThrowIf(this.disposed, this);
                readWait = this.wait;
                this.readStartedMs = this.nowMilliseconds();
                this.reading = true;
            }

            try
            {
                using(CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, readWait.Token))
                {
                    return await this.inner.ReadAsync(buffer, linked.Token).ConfigureAwait(false);
                }
            }
            catch(OperationCanceledException ex) when(readWait.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
            {
                if(this.disposed)
                {
                    throw new ObjectDisposedException("The live session's stream was disposed while a read waited on it.", ex);
                }

                throw new TimeoutException("The live gateway sent nothing for longer than " + this.timeout() + ".", ex);
            }
            finally
            {
                bool disposeNow;
                CancellationTokenSource spent = null;
                lock(this.gate)
                {
                    this.reading = false;
                    disposeNow = this.disposed;

                    // a wait canceled as its bytes came is spent; the next read waits on a new one
                    if(readWait.IsCancellationRequested && !this.disposed)
                    {
                        spent = readWait;
                        this.wait = new CancellationTokenSource();
                    }
                }

                spent?.Dispose();
                if(disposeNow)
                {
                    this.inner.Dispose();
                    readWait.Dispose();
                }
            }
        }

        /// <summary>Cancels the pending read if it has waited longer than the timeout; the timer calls it, and the tests call it on their clock.</summary>
        internal void CheckSilence()
        {
            lock(this.gate)
            {
                // under the lock, so the wait canceled is the pending read's and not the next one's
                if(this.reading && !this.disposed && this.nowMilliseconds() - this.readStartedMs > (long)this.timeout().TotalMilliseconds)
                {
                    this.wait.Cancel();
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
                    bool cancelRead = !this.disposed && this.reading;
                    disposeNow = !this.disposed && !this.reading;
                    this.disposed = true;

                    // a pending read ends here, whether or not the connection under it was closed first, and disposes the stream under it as it ends
                    if(cancelRead)
                    {
                        this.wait.Cancel();
                    }
                }

                this.timer.Dispose();
                if(disposeNow)
                {
                    this.inner.Dispose();
                    this.wait.Dispose();
                }
            }

            base.Dispose(disposing);
        }

        private void OnTimer()
        {
            this.CheckSilence();
            lock(this.gate)
            {
                if(!this.disposed)
                {
                    this.timer.Change(this.NextCheck(), Timeout.InfiniteTimeSpan);
                }
            }
        }

        private TimeSpan NextCheck()
        {
            if(this.checkInterval.HasValue)
            {
                return this.checkInterval.Value;
            }

            TimeSpan quarter = this.timeout() / 4;
            return quarter < LongestCheckInterval ? (quarter > TimeSpan.FromMilliseconds(1) ? quarter : TimeSpan.FromMilliseconds(1)) : LongestCheckInterval;
        }
    }
}
