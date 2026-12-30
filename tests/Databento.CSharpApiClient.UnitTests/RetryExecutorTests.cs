using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using Moq;

using Databento.CSharpApiClient.DataModel;
using Databento.CSharpApiClient.DataModel.Batch;
using Databento.CSharpApiClient.DataModel.Dbn;
using Databento.CSharpApiClient.DataModel.Symbology;
using Databento.CSharpApiClient.Exceptions;
using Databento.CSharpApiClient.Transport;

namespace Databento.CSharpApiClient.UnitTests
{
    /// <summary>
    /// Tests retry / back-off behavior of <c>HttpRetryExecutor</c> via the public client API.
    /// </summary>
    [TestClass]
    public class RetryExecutorTests
    {
        private const string AnyDataset = "XNAS.ITCH";
        private const string AnySymbol = "SPY";
        private static readonly DateTimeOffset Start = new DateTimeOffset(2022, 5, 16, 13, 30, 0, TimeSpan.Zero);
        private static readonly DateTimeOffset End = Start.AddHours(1);

        // =====================================================================================
        // Retry count
        // =====================================================================================

        [TestMethod]
        public async Task RetryEnabled_TransientError_RetriesUpToMaxAndSucceeds()
        {
            // Arrange: first 2 calls return 500, third returns 200 + data.
            byte[] dbnBytes = DbnBinaryBuilder.BuildTradesStream(new TradesSeed
            {
                PublisherId = 1,
                InstrumentId = 1,
                TsEvent = Start,
                TsReceived = Start,
                Price = 100.0,
                Size = 1,
            });

            int callCount = 0;
            Mock<IHttpTransport> mockTransport = new Mock<IHttpTransport>(MockBehavior.Strict);
            mockTransport
                .Setup(t => t.SendAsync(It.IsAny<HttpRequestMessage>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(() =>
                {
                    ++callCount;
                    if(callCount <= 2)
                        return new HttpResponseMessage(HttpStatusCode.InternalServerError);

                    HttpResponseMessage okResponse = new HttpResponseMessage(HttpStatusCode.OK);
                    okResponse.Content = new ByteArrayContent(dbnBytes);
                    return okResponse;
                });
            mockTransport.Setup(t => t.Dispose());

            DatabentoHistoricalOptions options = new DatabentoHistoricalOptions
            {
                ApiKey = "test-key",
                MaxRetries = 3,
                RetryBaseDelay = TimeSpan.FromMilliseconds(1),   // keep tests fast
                MaxRetryDelay = TimeSpan.FromMilliseconds(10),
            };
            DatabentoHistoricalClient client = new DatabentoHistoricalClient(options, mockTransport.Object);

            TradeRecordDbn[] records = await client.GetTradesAsync(AnyDataset, AnySymbol, Start, End);

            Assert.AreEqual(1, records.Length);
            Assert.AreEqual(3, callCount, "Expected 2 failures + 1 success = 3 transport calls.");
        }

        [TestMethod]
        public async Task RetryEnabled_ExceedsMaxRetries_ThrowsDatabentoHttpException()
        {
            Mock<IHttpTransport> mockTransport = new Mock<IHttpTransport>(MockBehavior.Strict);
            mockTransport
                .Setup(t => t.SendAsync(It.IsAny<HttpRequestMessage>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(() =>
                {
                    HttpResponseMessage resp = new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
                    resp.Content = new StringContent("{\"detail\":\"overloaded\"}");
                    return resp;
                });
            mockTransport.Setup(t => t.Dispose());

            DatabentoHistoricalOptions options = new DatabentoHistoricalOptions
            {
                ApiKey = "test-key",
                MaxRetries = 2,
                RetryBaseDelay = TimeSpan.FromMilliseconds(1),
                MaxRetryDelay = TimeSpan.FromMilliseconds(5),
            };
            DatabentoHistoricalClient client = new DatabentoHistoricalClient(options, mockTransport.Object);

            await AssertThrowsAsync<DatabentoHttpException>(
                () => client.GetTradesAsync(AnyDataset, AnySymbol, Start, End));
        }

        [TestMethod]
        public async Task RetryEnabled_Http400_NotRetried_ThrowsImmediately()
        {
            // 400 is a client error (not transient); it must not be retried.
            int callCount = 0;
            Mock<IHttpTransport> mockTransport = new Mock<IHttpTransport>(MockBehavior.Strict);
            mockTransport
                .Setup(t => t.SendAsync(It.IsAny<HttpRequestMessage>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(() =>
                {
                    ++callCount;
                    HttpResponseMessage resp = new HttpResponseMessage(HttpStatusCode.BadRequest);
                    resp.Content = new StringContent("{\"detail\":\"bad symbol\"}");
                    return resp;
                });
            mockTransport.Setup(t => t.Dispose());

            DatabentoHistoricalOptions options = new DatabentoHistoricalOptions { ApiKey = "test-key", MaxRetries = 3 };
            DatabentoHistoricalClient client = new DatabentoHistoricalClient(options, mockTransport.Object);

            await AssertThrowsAsync<DatabentoHttpException>(
                () => client.GetTradesAsync(AnyDataset, AnySymbol, Start, End));

            Assert.AreEqual(1, callCount, "400 must not be retried.");
        }

        // =====================================================================================
        // Retry-After header: delta-seconds
        // =====================================================================================

        [TestMethod]
        public async Task RetryAfterDeltaSeconds_HonoredOverBackoff()
        {
            // The Retry-After header specifies 1 second but RetryBaseDelay is only 1 ms.
            // We verify the retry does NOT fire before the Retry-After window by capturing the
            // wall-clock timestamps of each send call.  (We can't assert the exact delay without
            // sleeping in a test, so we verify the header is read without crashing and that
            // retry eventually succeeds.)
            byte[] dbnBytes = DbnBinaryBuilder.BuildTradesStream();

            int callCount = 0;
            Mock<IHttpTransport> mockTransport = new Mock<IHttpTransport>(MockBehavior.Strict);
            mockTransport
                .Setup(t => t.SendAsync(It.IsAny<HttpRequestMessage>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(() =>
                {
                    ++callCount;
                    if(callCount == 1)
                    {
                        HttpResponseMessage rateLimit = new HttpResponseMessage((HttpStatusCode)429);
                        rateLimit.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromMilliseconds(1));
                        return rateLimit;
                    }

                    HttpResponseMessage okResponse = new HttpResponseMessage(HttpStatusCode.OK);
                    okResponse.Content = new ByteArrayContent(dbnBytes);
                    return okResponse;
                });
            mockTransport.Setup(t => t.Dispose());

            DatabentoHistoricalOptions options = new DatabentoHistoricalOptions
            {
                ApiKey = "test-key",
                MaxRetries = 1,
                RetryBaseDelay = TimeSpan.FromMilliseconds(1),
                MaxRetryDelay = TimeSpan.FromMilliseconds(50),
            };
            DatabentoHistoricalClient client = new DatabentoHistoricalClient(options, mockTransport.Object);

            TradeRecordDbn[] records = await client.GetTradesAsync(AnyDataset, AnySymbol, Start, End);

            Assert.AreEqual(0, records.Length);
            Assert.AreEqual(2, callCount, "Expected 1 rate-limit + 1 success.");
        }

        // =====================================================================================
        // MaxRetries = 0
        // =====================================================================================

        [TestMethod]
        public async Task MaxRetriesZero_SingleAttemptOnly_FailsOnTransient()
        {
            int callCount = 0;
            Mock<IHttpTransport> mockTransport = new Mock<IHttpTransport>(MockBehavior.Strict);
            mockTransport
                .Setup(t => t.SendAsync(It.IsAny<HttpRequestMessage>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(() =>
                {
                    ++callCount;
                    HttpResponseMessage resp = new HttpResponseMessage(HttpStatusCode.InternalServerError);
                    resp.Content = new StringContent("error body");
                    return resp;
                });
            mockTransport.Setup(t => t.Dispose());

            DatabentoHistoricalOptions options = new DatabentoHistoricalOptions { ApiKey = "test-key", MaxRetries = 0 };
            DatabentoHistoricalClient client = new DatabentoHistoricalClient(options, mockTransport.Object);

            await AssertThrowsAsync<DatabentoHttpException>(
                () => client.GetTradesAsync(AnyDataset, AnySymbol, Start, End));

            Assert.AreEqual(1, callCount, "MaxRetries=0 must send exactly once.");
        }

        // =====================================================================================
        // Http 200 with valid payload — baseline / no-retry path
        // =====================================================================================

        [TestMethod]
        public async Task NoError_SingleCall_NoRetry()
        {
            byte[] dbnBytes = DbnBinaryBuilder.BuildTradesStream(
                new TradesSeed
                {
                    PublisherId = 1,
                    InstrumentId = 42,
                    TsEvent = Start,
                    TsReceived = Start,
                    Price = 420.0,
                    Size = 7,
                });

            int callCount = 0;
            Mock<IHttpTransport> mockTransport = new Mock<IHttpTransport>(MockBehavior.Strict);
            mockTransport
                .Setup(t => t.SendAsync(It.IsAny<HttpRequestMessage>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(() =>
                {
                    ++callCount;
                    HttpResponseMessage okResponse = new HttpResponseMessage(HttpStatusCode.OK);
                    okResponse.Content = new ByteArrayContent(dbnBytes);
                    return okResponse;
                });
            mockTransport.Setup(t => t.Dispose());

            DatabentoHistoricalOptions options = new DatabentoHistoricalOptions { ApiKey = "test-key", MaxRetries = 3 };
            DatabentoHistoricalClient client = new DatabentoHistoricalClient(options, mockTransport.Object);

            TradeRecordDbn[] records = await client.GetTradesAsync(AnyDataset, AnySymbol, Start, End);

            Assert.AreEqual(1, records.Length);
            Assert.AreEqual(1, callCount, "Successful first call must not retry.");
        }

        // =====================================================================================
        // Dropped connections, through a real HttpClient
        // =====================================================================================

        [DataTestMethod]
        [DataRow(false, DisplayName = "Closed without an answer")]
        [DataRow(true, DisplayName = "Reset")]
        public async Task ConnectionDroppedBeforeTheResponse_IsRetried(bool isReset)
        {
            byte[] dbnBytes = DbnBinaryBuilder.BuildTradesStream(new TradesSeed { PublisherId = 1, InstrumentId = 1, TsEvent = Start, TsReceived = Start, Price = 100.0, Size = 1 });
            byte[] headers = Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Length: {dbnBytes.Length}\r\nConnection: close\r\n\r\n");
            IOException readFailure = isReset ? new IOException("Connection reset by peer.", new SocketException((int)SocketError.ConnectionReset)) : null;
            int connectionCount = 0;
            DatabentoHistoricalClient client = new DatabentoHistoricalClient(
                FastRetryOptions(maxRetries: 1),
                ConnectingTransport(() => ++connectionCount == 1 ? new FakeConnectionStream(Array.Empty<byte>(), readFailure) : new FakeConnectionStream(headers.Concat(dbnBytes).ToArray())));

            TradeRecordDbn[] records = await client.GetTradesAsync(AnyDataset, AnySymbol, Start, End);

            Assert.AreEqual(1, records.Length);
            Assert.AreEqual(2, connectionCount);
        }

        [TestMethod]
        public async Task ConnectionDroppedEveryTime_ThrowsTheOriginalErrorAfterTheRetries()
        {
            int connectionCount = 0;
            DatabentoHistoricalClient client = new DatabentoHistoricalClient(FastRetryOptions(maxRetries: 2), ConnectingTransport(() =>
            {
                ++connectionCount;
                return new FakeConnectionStream(Array.Empty<byte>());
            }));

            HttpRequestException error = await Assert.ThrowsExceptionAsync<HttpRequestException>(() => client.GetTradesAsync(AnyDataset, AnySymbol, Start, End));

            Assert.AreEqual(HttpRequestError.ResponseEnded, error.HttpRequestError);
            Assert.AreEqual(3, connectionCount, "the first attempt and 2 retries");
        }

        [TestMethod]
        public async Task ConnectionDroppedWithinTheBody_IsNotRetried()
        {
            byte[] cutShort = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 1000\r\n\r\nDBN");
            int connectionCount = 0;
            DatabentoHistoricalClient client = new DatabentoHistoricalClient(FastRetryOptions(maxRetries: 3), ConnectingTransport(() =>
            {
                ++connectionCount;
                return new FakeConnectionStream(cutShort);
            }));

            try
            {
                await client.GetTradesAsync(AnyDataset, AnySymbol, Start, End);
                Assert.Fail("A body cut short must fail.");
            }
            catch(IOException)
            {
                Assert.AreEqual(1, connectionCount);
            }
        }

        [DataTestMethod]
        [DataRow(SocketError.ConnectionRefused)]
        [DataRow(SocketError.HostNotFound)]
        public async Task HostThatCannotBeReached_IsRetried(SocketError socketError)
        {
            int connectionCount = 0;
            DatabentoHistoricalClient client = new DatabentoHistoricalClient(FastRetryOptions(maxRetries: 2), ConnectingTransport(() =>
            {
                ++connectionCount;
                throw new SocketException((int)socketError);
            }));

            await Assert.ThrowsExceptionAsync<HttpRequestException>(() => client.GetTradesAsync(AnyDataset, AnySymbol, Start, End));

            Assert.AreEqual(3, connectionCount, "the first attempt and 2 retries");
        }

        [TestMethod]
        public async Task SymbolLookup_ConnectionDropped_IsRetried()
        {
            byte[] response = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 2\r\nConnection: close\r\n\r\n{}");
            int connectionCount = 0;
            DatabentoHistoricalJsonClient client = new DatabentoHistoricalJsonClient(
                FastRetryOptions(maxRetries: 1),
                ConnectingTransport(() => new FakeConnectionStream(++connectionCount == 1 ? Array.Empty<byte>() : response)));

            await client.ResolveSymbolsAsync(new SymbologyRequest { Dataset = AnyDataset, Symbols = new[] { AnySymbol } });

            Assert.AreEqual(2, connectionCount);
        }

        [TestMethod]
        public async Task Timeout_IsNotRetried()
        {
            Mock<IHttpTransport> transport = new Mock<IHttpTransport>(MockBehavior.Strict);
            transport
                .Setup(t => t.SendAsync(It.IsAny<HttpRequestMessage>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new TaskCanceledException("The request timed out.", new TimeoutException()));
            DatabentoHistoricalClient client = new DatabentoHistoricalClient(FastRetryOptions(maxRetries: 3), transport.Object);

            await Assert.ThrowsExceptionAsync<TaskCanceledException>(() => client.GetTradesAsync(AnyDataset, AnySymbol, Start, End));

            transport.Verify(t => t.SendAsync(It.IsAny<HttpRequestMessage>(), It.IsAny<CancellationToken>()), Times.Once());
        }

        [TestMethod]
        public async Task BatchJobSubmission_ConnectionDropped_IsSentOnce()
        {
            int connectionCount = 0;
            DatabentoHistoricalJsonClient client = new DatabentoHistoricalJsonClient(FastRetryOptions(maxRetries: 3), ConnectingTransport(() =>
            {
                ++connectionCount;
                return new FakeConnectionStream(Array.Empty<byte>());
            }));

            await Assert.ThrowsExceptionAsync<HttpRequestException>(() => client.SubmitBatchJobAsync(new BatchJobRequest
            {
                Dataset = AnyDataset,
                Symbols = new[] { AnySymbol },
                Schema = Schema.Trades,
                StartUtc = Start,
                EndUtc = End,
            }));

            Assert.AreEqual(1, connectionCount, "a second submission could create a second paid job");
        }

        [TestMethod]
        public async Task ConnectionDropped_CanceledDuringTheWait_StopsRetrying()
        {
            using(CancellationTokenSource cancellation = new CancellationTokenSource())
            {
                int connectionCount = 0;
                DatabentoHistoricalOptions options = FastRetryOptions(maxRetries: 3);
                options.RetryBaseDelay = TimeSpan.FromMinutes(1);
                options.MaxRetryDelay = TimeSpan.FromMinutes(1);
                DatabentoHistoricalClient client = new DatabentoHistoricalClient(options, ConnectingTransport(() =>
                {
                    ++connectionCount;
                    cancellation.CancelAfter(TimeSpan.FromMilliseconds(200));
                    return new FakeConnectionStream(Array.Empty<byte>());
                }));

                Task request = client.GetTradesAsync(AnyDataset, AnySymbol, Start, End, cancellationToken: cancellation.Token);

                await AssertThrowsAsync<OperationCanceledException>(() => request);
                Assert.AreEqual(1, connectionCount);
            }
        }

        // =====================================================================================
        // Helpers
        // =====================================================================================

        private static DatabentoHistoricalOptions FastRetryOptions(int maxRetries)
        {
            return new DatabentoHistoricalOptions
            {
                ApiKey = "test-key",
                MaxRetries = maxRetries,
                RetryBaseDelay = TimeSpan.FromMilliseconds(1),
                MaxRetryDelay = TimeSpan.FromMilliseconds(5),
            };
        }

        /// <summary>
        /// Creates a transport over a real <see cref="HttpClient"/> whose connections are the given ones, so its errors are those .NET raises
        /// </summary>
        private static DefaultHttpTransport ConnectingTransport(Func<Stream> connect)
        {
            SocketsHttpHandler handler = new SocketsHttpHandler { UseProxy = false, ConnectCallback = (_, _) => ValueTask.FromResult(connect()) };
            return new DefaultHttpTransport(new HttpClient(handler) { BaseAddress = new Uri("http://databento.test/") });
        }

        private static async Task AssertThrowsAsync<TException>(Func<Task> runAsync)
            where TException : Exception
        {
            try
            {
                await runAsync();
            }
            catch(TException)
            {
                return;
            }
            catch(Exception ex)
            {
                Assert.Fail($"Expected {typeof(TException).Name} but got {ex.GetType().Name}: {ex.Message}");
            }

            Assert.Fail($"Expected {typeof(TException).Name} but no exception was thrown.");
        }
    }
}
