using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using Databento.CSharpApiClient.Live;

namespace Databento.CSharpApiClient.UnitTests
{
    /// <summary>
    /// The live session's silence watchdog, on a clock the test moves and with checks the test runs, so the moments around the timeout are exact: a read that waits longer than the timeout ends
    /// with <see cref="TimeoutException"/>, and one whose bytes come in as the check fires is not failed for it.
    /// </summary>
    [TestClass]
    public class SilenceWatchdogStreamTests
    {
        private const long TimeoutMs = 10_000;

        private long now = 1_000_000;

        [TestMethod]
        public async Task Read_WaitingLongerThanTheTimeout_ThrowsTimeout()
        {
            using(FakeGatewayStream inner = new FakeGatewayStream())
            using(SilenceWatchdogStream watchdog = this.Watchdog(inner))
            {
                Task<int> read = watchdog.ReadAsync(new byte[16]).AsTask();
                this.now += TimeoutMs + 1;

                watchdog.CheckSilence();

                await Assert.ThrowsExceptionAsync<TimeoutException>(() => read);
            }
        }

        [TestMethod]
        public async Task Read_WaitingExactlyTheTimeout_IsNotFailed()
        {
            using(FakeGatewayStream inner = new FakeGatewayStream())
            using(SilenceWatchdogStream watchdog = this.Watchdog(inner))
            {
                Task<int> read = watchdog.ReadAsync(new byte[16]).AsTask();
                this.now += TimeoutMs;

                watchdog.CheckSilence();
                inner.Send(new byte[] { 1, 2, 3 });

                Assert.AreEqual(3, await read);
            }
        }

        [TestMethod]
        public async Task Read_TimeBetweenReads_DoesNotCount()
        {
            using(FakeGatewayStream inner = new FakeGatewayStream())
            using(SilenceWatchdogStream watchdog = this.Watchdog(inner))
            {
                inner.Send(new byte[] { 1 });
                Assert.AreEqual(1, await watchdog.ReadAsync(new byte[16]));

                // the reader was busy with its records for longer than the timeout, then reads again: only the new read's own wait counts
                this.now += 5 * TimeoutMs;
                Task<int> read = watchdog.ReadAsync(new byte[16]).AsTask();
                watchdog.CheckSilence();
                inner.Send(new byte[] { 2 });

                Assert.AreEqual(1, await read);
            }
        }

        [TestMethod]
        public async Task Check_BeforeTheFirstRead_DoesNotCancelIt()
        {
            using(FakeGatewayStream inner = new FakeGatewayStream())
            using(SilenceWatchdogStream watchdog = this.Watchdog(inner))
            {
                // the session subscribes for longer than the timeout after the stream is made, while the timer checks
                this.now += 5 * TimeoutMs;
                watchdog.CheckSilence();
                Task<int> read = watchdog.ReadAsync(new byte[16]).AsTask();
                watchdog.CheckSilence();
                inner.Send(new byte[] { 1 });

                Assert.AreEqual(1, await read);
            }
        }

        [TestMethod]
        public async Task Check_BetweenReads_DoesNotCancelTheNextRead()
        {
            using(FakeGatewayStream inner = new FakeGatewayStream())
            using(SilenceWatchdogStream watchdog = this.Watchdog(inner))
            {
                inner.Send(new byte[] { 1 });
                Assert.AreEqual(1, await watchdog.ReadAsync(new byte[16]));

                // the timer checks while the reader is busy with its records, long after the last read started
                this.now += 5 * TimeoutMs;
                watchdog.CheckSilence();
                inner.Send(new byte[] { 2 });

                Assert.AreEqual(1, await watchdog.ReadAsync(new byte[16]));
            }
        }

        [TestMethod]
        public async Task Read_CallerCancelsAsTheCheckFires_StaysACancellation()
        {
            using(IgnoresCancellationStream inner = new IgnoresCancellationStream())
            using(SilenceWatchdogStream watchdog = this.Watchdog(inner))
            using(CancellationTokenSource cancel = new CancellationTokenSource())
            {
                Task<int> read = watchdog.ReadAsync(new byte[16], cancel.Token).AsTask();
                this.now += TimeoutMs + 1;

                watchdog.CheckSilence();
                cancel.Cancel();
                inner.Cancel();

                Exception ex = await Assert.ThrowsExceptionAsync<OperationCanceledException>(() => read);
                Assert.IsNotInstanceOfType(ex, typeof(TimeoutException));
            }
        }

        [TestMethod]
        public async Task Read_BytesComeAsTheCheckCancels_ReturnsThemAndTheNextReadIsUnaffected()
        {
            using(IgnoresCancellationStream inner = new IgnoresCancellationStream())
            using(SilenceWatchdogStream watchdog = this.Watchdog(inner))
            {
                Task<int> read = watchdog.ReadAsync(new byte[16]).AsTask();
                this.now += TimeoutMs + 1;

                // the check cancels the wait, but the bytes are already on their way and the read returns them
                watchdog.CheckSilence();
                inner.Complete(4);

                Assert.AreEqual(4, await read);
                Task<int> next = watchdog.ReadAsync(new byte[16]).AsTask();
                inner.Complete(2);
                Assert.AreEqual(2, await next);
            }
        }

        [TestMethod]
        public async Task Read_CallersCancellation_StaysOne()
        {
            using(FakeGatewayStream inner = new FakeGatewayStream())
            using(SilenceWatchdogStream watchdog = this.Watchdog(inner))
            using(CancellationTokenSource cancel = new CancellationTokenSource())
            {
                Task<int> read = watchdog.ReadAsync(new byte[16], cancel.Token).AsTask();

                cancel.Cancel();

                await Assert.ThrowsExceptionAsync<OperationCanceledException>(() => read);
            }
        }

        [TestMethod]
        public async Task Dispose_WhileReading_EndsTheReadAndThenDisposesTheStreamUnderIt()
        {
            using(FakeGatewayStream inner = new FakeGatewayStream())
            {
                SilenceWatchdogStream watchdog = this.Watchdog(inner);
                Task<int> read = watchdog.ReadAsync(new byte[16]).AsTask();

                // the connection under it stays open, so only the watchdog itself can end the read
                watchdog.Dispose();

                Task finished = await Task.WhenAny(read, Task.Delay(TimeSpan.FromSeconds(5)));
                Assert.AreSame(read, finished, "Disposing the watchdog did not end the read waiting on it.");
                await Assert.ThrowsExceptionAsync<ObjectDisposedException>(() => read);
                Assert.IsTrue(inner.IsDisposed, "The stream under the watchdog was not disposed once the read ended.");
            }
        }

        [TestMethod]
        public async Task Read_TheTimerChecksOnItsOwn()
        {
            using(FakeGatewayStream inner = new FakeGatewayStream())
            using(SilenceWatchdogStream watchdog = new SilenceWatchdogStream(inner, () => TimeSpan.FromMilliseconds(100)))
            {
                Task<int> read = watchdog.ReadAsync(new byte[16]).AsTask();

                Task finished = await Task.WhenAny(read, Task.Delay(TimeSpan.FromSeconds(5)));

                Assert.AreSame(read, finished, "The timer did not end a read that waited 50 times its timeout.");
                await Assert.ThrowsExceptionAsync<TimeoutException>(() => read);
            }
        }

        private SilenceWatchdogStream Watchdog(Stream inner)
        {
            // a timeout far beyond the test's run, so only the test's own checks, on its own clock, decide
            return new SilenceWatchdogStream(inner, () => TimeSpan.FromMilliseconds(TimeoutMs), () => this.now, TimeSpan.FromHours(1));
        }

        /// <summary>A connection whose read returns when the test says, canceled or not, as a socket's may when its bytes and the cancellation cross.</summary>
        private sealed class IgnoresCancellationStream : Stream
        {
            private TaskCompletionSource<int> pending;

            public override bool CanRead => true;

            public override bool CanSeek => false;

            public override bool CanWrite => false;

            public override long Length => throw new NotSupportedException();

            public override long Position
            {
                get => throw new NotSupportedException();
                set => throw new NotSupportedException();
            }

            public void Complete(int bytes)
            {
                this.pending.SetResult(bytes);
            }

            public void Cancel()
            {
                this.pending.SetException(new OperationCanceledException());
            }

            public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            {
                this.pending = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
                return new ValueTask<int>(this.pending.Task);
            }

            public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

            public override void Flush()
            {
            }

            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

            public override void SetLength(long value) => throw new NotSupportedException();

            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        }
    }
}
