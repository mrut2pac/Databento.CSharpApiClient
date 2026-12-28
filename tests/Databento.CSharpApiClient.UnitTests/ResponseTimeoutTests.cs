using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using Databento.CSharpApiClient.DataModel.Dbn;
using Databento.CSharpApiClient.Exceptions;
using Databento.CSharpApiClient.Transport;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Databento.CSharpApiClient.UnitTests
{
    /// <summary>
    /// The Historical clients' timeout covers a response's body, not only its headers: a read that receives nothing for the timeout throws, while a body that keeps coming, or a caller that pauses
    /// between reads, is never cut off. The responses are invented, and the timeouts run on a clock the test moves, so nothing here waits.
    /// </summary>
    [TestClass]
    public class ResponseTimeoutTests
    {
        // a stalled read that no longer times out would wait forever; this fails its test instead
        private const int HangLimitMilliseconds = 30_000;

        private const string AnyUrl = "https://hist.databento.com/v0/batch/download/job/file";

        private static readonly TimeSpan ClientTimeout = TimeSpan.FromMinutes(5);
        private static readonly TimeSpan AlmostTimeout = ClientTimeout - TimeSpan.FromSeconds(1);
        private static readonly DateTimeOffset Start = new DateTimeOffset(2023, 11, 8, 14, 30, 0, TimeSpan.Zero);

        private readonly ManualClock clock = new ManualClock();

        [TestMethod]
        [Timeout(HangLimitMilliseconds)]
        public async Task DbnTimeseries_BodyStalls_ThrowsTimeout()
        {
            using DatabentoHistoricalClient client = new DatabentoHistoricalClient(Options(), this.Transport(this.StallingBody(TradesDbn().AsSpan(0, 100).ToArray())));

            await Assert.ThrowsExceptionAsync<TimeoutException>(() => client.GetTradesAsync("XNAS.ITCH", "SPY", Start, Start.AddHours(1)));
        }

        [TestMethod]
        [Timeout(HangLimitMilliseconds)]
        public async Task JsonTimeseries_BodyStalls_ThrowsTimeout()
        {
            using DatabentoHistoricalJsonClient client = this.JsonClient(this.StallingBody(Encoding.UTF8.GetBytes("{\"hd\":")));

            await Assert.ThrowsExceptionAsync<TimeoutException>(() => client.GetTradesAsync("XNAS.ITCH", "SPY", Start, Start.AddHours(1)));
        }

        [TestMethod]
        [Timeout(HangLimitMilliseconds)]
        public async Task JsonCall_BodyStalls_ThrowsTimeout()
        {
            using DatabentoHistoricalJsonClient client = this.JsonClient(this.StallingBody(Encoding.UTF8.GetBytes("[")));

            await Assert.ThrowsExceptionAsync<TimeoutException>(() => client.ListBatchJobsAsync());
        }

        [TestMethod]
        [Timeout(HangLimitMilliseconds)]
        public async Task BatchDownload_BodyStalls_ThrowsTimeoutAfterTheBytesThatCame()
        {
            using DatabentoHistoricalJsonClient client = this.JsonClient(this.StallingBody(new byte[] { 1, 2, 3, 4 }));
            using Stream fileStream = await client.DownloadBatchFileAsync(AnyUrl);
            byte[] readBuffer = new byte[16];

            Assert.AreEqual(4, await fileStream.ReadAsync(readBuffer));
            await Assert.ThrowsExceptionAsync<TimeoutException>(() => fileStream.ReadAsync(readBuffer).AsTask());
        }

        [TestMethod]
        [Timeout(HangLimitMilliseconds)]
        public void BatchDownload_SyncReadStalls_ThrowsTimeout()
        {
            using DatabentoHistoricalJsonClient client = this.JsonClient(this.StallingBody(new byte[] { 1, 2, 3, 4 }));
            using Stream fileStream = client.DownloadBatchFile(AnyUrl);
            byte[] readBuffer = new byte[16];

            Assert.AreEqual(4, fileStream.Read(readBuffer, 0, readBuffer.Length));
            Assert.ThrowsException<TimeoutException>(() => fileStream.Read(readBuffer, 0, readBuffer.Length));
        }

        [TestMethod]
        public async Task DbnTimeseries_SlowSteadyBody_CompletesPastTheTimeout()
        {
            byte[] dbnBytes = TradesDbn();
            using DatabentoHistoricalClient client = new DatabentoHistoricalClient(Options(), this.Transport(new ScriptedBody(this.clock, dbnBytes, 50, AlmostTimeout, stallsAtEnd: false)));

            TradeRecordDbn[] records = await client.GetTradesAsync("XNAS.ITCH", "SPY", Start, Start.AddHours(1));

            Assert.AreEqual(3, records.Length);
            Assert.IsTrue(this.clock.Elapsed > ClientTimeout * 2, "the whole body took longer than the timeout");
        }

        [TestMethod]
        public async Task JsonCall_SlowSteadyBody_CompletesPastTheTimeout()
        {
            using DatabentoHistoricalJsonClient client = this.JsonClient(new ScriptedBody(this.clock, Encoding.UTF8.GetBytes("[     ]"), 1, AlmostTimeout, stallsAtEnd: false));

            Assert.AreEqual(0, (await client.ListBatchJobsAsync()).Length);
            Assert.IsTrue(this.clock.Elapsed > ClientTimeout * 2, "the whole body took longer than the timeout");
        }

        [TestMethod]
        public async Task BatchDownload_CallerPausesBetweenReads_DoesNotTimeOut()
        {
            using DatabentoHistoricalJsonClient client = this.JsonClient(new ScriptedBody(this.clock, new byte[] { 1, 2, 3 }, 1, TimeSpan.Zero, stallsAtEnd: false));
            using Stream fileStream = await client.DownloadBatchFileAsync(AnyUrl);
            byte[] readBuffer = new byte[16];

            int bytesRead = 0;
            for(int read = 0; read < 3; ++read)
            {
                bytesRead += await fileStream.ReadAsync(readBuffer);
                this.clock.Advance(ClientTimeout * 2);
            }

            Assert.AreEqual(3, bytesRead);
            Assert.AreEqual(0, await fileStream.ReadAsync(readBuffer));
        }

        [TestMethod]
        [Timeout(HangLimitMilliseconds)]
        public async Task BatchDownload_CallerCancelsAStalledRead_ThrowsCanceled()
        {
            using CancellationTokenSource callerCancellation = new CancellationTokenSource();
            using DatabentoHistoricalJsonClient client = this.JsonClient(new ScriptedBody(this.clock, Array.Empty<byte>(), 1, TimeSpan.Zero, stallsAtEnd: true, callerCancellation.Cancel));
            using Stream fileStream = await client.DownloadBatchFileAsync(AnyUrl);

            TaskCanceledException exception = await Assert.ThrowsExceptionAsync<TaskCanceledException>(() => fileStream.ReadAsync(new byte[16], callerCancellation.Token).AsTask());

            Assert.AreEqual(callerCancellation.Token, exception.CancellationToken);
        }

        [TestMethod]
        public async Task BatchDownload_InfiniteTimeout_NeverTimesOut()
        {
            using HttpClient httpClient = new HttpClient(new SingleResponseHandler(HttpStatusCode.OK, new ScriptedBody(this.clock, new byte[] { 1, 2 }, 1, ClientTimeout * 100, stallsAtEnd: false)))
            {
                Timeout = Timeout.InfiniteTimeSpan,
            };
            using DatabentoHistoricalJsonClient client = new DatabentoHistoricalJsonClient(Options(), new DefaultHttpTransport(httpClient, this.clock));
            using Stream fileStream = await client.DownloadBatchFileAsync(AnyUrl);
            using MemoryStream copiedStream = new MemoryStream();

            await fileStream.CopyToAsync(copiedStream);

            CollectionAssert.AreEqual(new byte[] { 1, 2 }, copiedStream.ToArray());
        }

        [TestMethod]
        [Timeout(HangLimitMilliseconds)]
        public async Task JsonCall_ErrorResponsesBodyStalls_ThrowsItsStatus()
        {
            using DatabentoHistoricalJsonClient client = new DatabentoHistoricalJsonClient(Options(), this.Transport(this.StallingBody(Encoding.UTF8.GetBytes("{")), HttpStatusCode.Forbidden));

            DatabentoHttpException exception = await Assert.ThrowsExceptionAsync<DatabentoHttpException>(() => client.ListBatchJobsAsync());

            Assert.AreEqual(403, exception.StatusCode);
        }

        [TestMethod]
        public async Task JsonCall_ConnectionDropsInTheBody_ThrowsTheReadsFailure()
        {
            using DatabentoHistoricalJsonClient client = this.JsonClient(new FakeContentStream(Encoding.UTF8.GetBytes("[     ]"), 3));

            await Assert.ThrowsExceptionAsync<HttpRequestException>(() => client.ListBatchJobsAsync());
        }

        [TestMethod]
        public async Task SendAsync_ResponseHeaders_AreKept()
        {
            using IHttpTransport transport = this.Transport(new MemoryStream(new byte[] { 1, 2, 3 }));
            using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, AnyUrl);

            using HttpResponseMessage response = await transport.SendAsync(request, CancellationToken.None);

            Assert.AreEqual(3, response.Content.Headers.ContentLength);
            Assert.AreEqual("application/json", response.Content.Headers.ContentType.MediaType);
        }

        [TestMethod]
        public async Task SendAsync_ResponseDisposedUnread_DisposesItsBody()
        {
            FakeContentStream bodyStream = new FakeContentStream(new byte[] { 1 });
            using IHttpTransport transport = this.Transport(bodyStream);
            using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, AnyUrl);

            (await transport.SendAsync(request, CancellationToken.None)).Dispose();

            Assert.IsTrue(bodyStream.IsDisposed, "an unread response, such as one retried, gives its connection back");
        }

        private static DatabentoHistoricalOptions Options()
        {
            return new DatabentoHistoricalOptions
            {
                ApiKey = "db-test",
                MaxRetries = 0,
            };
        }

        private static byte[] TradesDbn()
        {
            return DbnBinaryBuilder.BuildTradesStream(Enumerable.Range(1, 3).Select(sequence => new TradesSeed
            {
                PublisherId = 2,
                InstrumentId = 15144,
                TsEvent = Start.AddSeconds(sequence),
                TsReceived = Start.AddSeconds(sequence),
                Price = 410.25,
                Size = 100,
                Sequence = (uint)sequence,
            }).ToArray());
        }

        private DatabentoHistoricalJsonClient JsonClient(Stream bodyStream)
        {
            return new DatabentoHistoricalJsonClient(Options(), this.Transport(bodyStream));
        }

        private DefaultHttpTransport Transport(Stream bodyStream, HttpStatusCode statusCode = HttpStatusCode.OK)
        {
            HttpClient httpClient = new HttpClient(new SingleResponseHandler(statusCode, bodyStream))
            {
                BaseAddress = new Uri("https://hist.databento.com/v0/"),
                Timeout = ClientTimeout,
            };
            return new DefaultHttpTransport(httpClient, this.clock);
        }

        private ScriptedBody StallingBody(byte[] bodyBytes)
        {
            return new ScriptedBody(this.clock, bodyBytes, bodyBytes.Length, TimeSpan.Zero, stallsAtEnd: true);
        }

        /// <summary>
        /// Answers every request with one response.
        /// </summary>
        private sealed class SingleResponseHandler : HttpMessageHandler
        {
            private readonly HttpStatusCode statusCode;
            private readonly Stream bodyStream;

            public SingleResponseHandler(HttpStatusCode statusCode, Stream bodyStream)
            {
                this.statusCode = statusCode;
                this.bodyStream = bodyStream;
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                HttpResponseMessage response = new HttpResponseMessage(this.statusCode) { Content = new StreamContent(this.bodyStream) };
                response.Content.Headers.TryAddWithoutValidation("Content-Type", "application/json; charset=utf-8");
                if(this.bodyStream.CanSeek)
                {
                    response.Content.Headers.ContentLength = this.bodyStream.Length;
                }

                return Task.FromResult(response);
            }
        }

        /// <summary>
        /// A body that takes the given time over each piece, on the test's clock, and at its end either ends or sends nothing more.
        /// </summary>
        private sealed class ScriptedBody : Stream
        {
            private readonly ManualClock clock;
            private readonly MemoryStream bodyStream;
            private readonly int bytesPerRead;
            private readonly TimeSpan timePerRead;
            private readonly bool stallsAtEnd;
            private readonly Action onStall;

            public ScriptedBody(ManualClock clock, byte[] bodyBytes, int bytesPerRead, TimeSpan timePerRead, bool stallsAtEnd, Action onStall = null)
            {
                this.clock = clock;
                this.bodyStream = new MemoryStream(bodyBytes);
                this.bytesPerRead = bytesPerRead;
                this.timePerRead = timePerRead;
                this.stallsAtEnd = stallsAtEnd;
                this.onStall = onStall ?? new Action(() => clock.Advance(ClientTimeout));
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

            public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException("a synchronous read cannot be timed out");

            public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            {
                if(this.stallsAtEnd && this.bodyStream.Position == this.bodyStream.Length)
                {
                    Task stalledWait = Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                    this.onStall();
                    await stalledWait;
                }

                this.clock.Advance(this.timePerRead);
                cancellationToken.ThrowIfCancellationRequested();
                return this.bodyStream.Read(buffer.Span.Slice(0, Math.Min(buffer.Length, Math.Max(1, this.bytesPerRead))));
            }

            public override void Flush()
            {
            }

            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

            public override void SetLength(long value) => throw new NotSupportedException();

            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        }

        /// <summary>
        /// A clock that moves only when told to, firing the timers that come due.
        /// </summary>
        private sealed class ManualClock : TimeProvider
        {
            private readonly List<ManualTimer> timers = new List<ManualTimer>();

            public TimeSpan Elapsed { get; private set; }

            public override ITimer CreateTimer(TimerCallback callback, object state, TimeSpan dueTime, TimeSpan period)
            {
                ManualTimer timer = new ManualTimer(this, () => callback(state));
                timer.Change(dueTime, period);
                this.timers.Add(timer);
                return timer;
            }

            public void Advance(TimeSpan duration)
            {
                this.Elapsed += duration;
                foreach(ManualTimer timer in this.timers.ToArray())
                {
                    timer.FireIfDue();
                }
            }

            private sealed class ManualTimer : ITimer
            {
                private readonly ManualClock clock;
                private readonly Action fire;
                private TimeSpan? dueAt;

                public ManualTimer(ManualClock clock, Action fire)
                {
                    this.clock = clock;
                    this.fire = fire;
                }

                public bool Change(TimeSpan dueTime, TimeSpan period)
                {
                    this.dueAt = dueTime == Timeout.InfiniteTimeSpan ? null : this.clock.Elapsed + dueTime;
                    return true;
                }

                public void FireIfDue()
                {
                    if(this.dueAt <= this.clock.Elapsed)
                    {
                        this.dueAt = null;
                        this.fire();
                    }
                }

                public void Dispose()
                {
                    this.dueAt = null;
                    this.clock.timers.Remove(this);
                }

                public ValueTask DisposeAsync()
                {
                    this.Dispose();
                    return ValueTask.CompletedTask;
                }
            }
        }
    }
}
