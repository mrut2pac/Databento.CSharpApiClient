using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using Databento.CSharpApiClient.DataModel;
using Databento.CSharpApiClient.DataModel.Dbn;

namespace Databento.CSharpApiClient.UnitTests
{
    /// <summary>
    /// Records for the quote tests, at seconds after the session's start. Every price, size and ID is invented, and so are the texts, on which nothing must depend.
    /// </summary>
    internal static class QuoteRecords
    {
        internal const uint Esh7 = 11;
        internal const uint Nqh7 = 12;

        // 08:30 in Chicago on a Monday
        internal static readonly DateTimeOffset T0 = LiveStreamBuilder.SessionStart;
        internal static readonly DateTimeOffset LastReset = new DateTimeOffset(2026, 3, 1, 23, 0, 0, TimeSpan.Zero);

        internal static byte[] Bbo(uint instrumentId, double seconds, double bid, uint bidSize, double ask, uint askSize, double last, uint lastSize)
        {
            byte[] recordBytes = TopOfBook(instrumentId, seconds, '\0', last, lastSize, bid, bidSize, ask, askSize);
            recordBytes[1] = (byte)RType.Bbo1S;
            return recordBytes;
        }

        internal static byte[] TopOfBook(uint instrumentId, double seconds, char action, double price, uint size, double bid, uint bidSize, double ask, uint askSize)
        {
            Mbp1RecordDbn record = new Mbp1RecordDbn
            {
                RecordType = RType.Mbp1,
                PublisherId = 1,
                InstrumentId = instrumentId,
                TsEventUtc = T0.AddSeconds(seconds).UtcDateTime,
                TsReceivedUtc = T0.AddSeconds(seconds).UtcDateTime,
                Price = price,
                Size = size,
                Action = (OrderBookAction)action,
                Side = TradeAggressor.None,
                BidPrice = bid,
                BidSize = bidSize,
                AskPrice = ask,
                AskSize = askSize,
            };
            return Write(record.WriteToBytes);
        }

        internal static byte[] Bar(uint instrumentId, double seconds, double open, double high, double low, ulong volume)
        {
            OhlcvRecordDbn record = new OhlcvRecordDbn
            {
                RecordType = RType.Ohlcv1S,
                PublisherId = 1,
                InstrumentId = instrumentId,
                TsEventUtc = T0.AddSeconds(seconds).UtcDateTime,
                Open = open,
                High = high,
                Low = low,
                Close = open,
                Volume = volume,
            };
            return Write(record.WriteToBytes);
        }

        internal static byte[] EndOfInterval(string schema, double seconds)
        {
            return System(LiveSystemCode.EndOfInterval, "interval over: " + schema, seconds);
        }

        internal static byte[] System(LiveSystemCode code, string message, double seconds)
        {
            SystemRecordDbn record = new SystemRecordDbn { RecordType = RType.System, TsEventUtc = T0.AddSeconds(seconds).UtcDateTime, Code = code, Message = message };
            return Write(writer => record.WriteToBytes(writer, 3));
        }

        internal static byte[] Write(Action<BinaryWriter> writeRecord)
        {
            using(MemoryStream recordStream = new MemoryStream())
            using(BinaryWriter writer = new BinaryWriter(recordStream))
            {
                writeRecord(writer);
                writer.Flush();
                return recordStream.ToArray();
            }
        }

        internal static void AssertTotals(Quote quote, double open, double high, double low, long volume)
        {
            Assert.AreEqual(QuoteTotalsStatus.Ready, quote.TotalsStatus);
            Assert.AreEqual(open, quote.Open);
            Assert.AreEqual(high, quote.High);
            Assert.AreEqual(low, quote.Low);
            Assert.AreEqual(volume, quote.Volume);
        }

        internal static void AssertBook(Quote quote, double? bid, long? bidSize, double? ask, long? askSize, double? last, long? lastSize)
        {
            Assert.AreEqual(bid, quote.Bid);
            Assert.AreEqual(bidSize, quote.BidSize);
            Assert.AreEqual(ask, quote.Ask);
            Assert.AreEqual(askSize, quote.AskSize);
            Assert.AreEqual(last, quote.Last);
            Assert.AreEqual(lastSize, quote.LastSize);
        }
    }

    /// <summary>
    /// A gateway that answers as the live one: a subscription, once the session has started, with an acknowledgment and its symbol's mapping, or an error before the acknowledgment.
    /// </summary>
    internal sealed class QuoteGateway
    {
        private const string Accepted = "success=1|session_id=1772461800|cram=x";

        private readonly object sendLock = new object();
        private readonly List<byte[]> heldAnswers = new List<byte[]>();
        private readonly List<byte[]> heldRecords = new List<byte[]>();
        private bool isStarted;
        private bool isEnding;

        public QuoteGateway()
        {
            this.Stream = new FakeGatewayStream { OnLine = this.Answer };
            this.Stream.Handshake("test-challenge-000", Accepted);
        }

        public FakeGatewayStream Stream { get; }

        /// <summary>
        /// Gets or sets whether the answers to subscriptions wait for <see cref="SendHeldAnswers"/>.
        /// </summary>
        public bool HoldsAnswers { get; set; }

        /// <summary>
        /// Gets the symbols, or instrument IDs, the gateway answers with an error.
        /// </summary>
        public HashSet<string> UnknownSymbols { get; } = new HashSet<string> { "ZZZZ9" };

        /// <summary>
        /// Gets or sets when the gateway maps its symbols, in seconds after <see cref="QuoteRecords.T0"/>.
        /// </summary>
        public double MappedAtSeconds { get; set; } = 0.4;

        /// <summary>
        /// Gets or sets a schema whose subscriptions are not answered at all.
        /// </summary>
        public string UnansweredSchema { get; set; }

        /// <summary>
        /// Gets or sets whether writing to the gateway fails once the session has started.
        /// </summary>
        public bool BreaksOnStart { get; set; }

        /// <summary>
        /// Gets or sets whether writing to the gateway fails after its first subscription request.
        /// </summary>
        public bool BreaksAfterARequest { get; set; }

        public List<string> Unsubscriptions => this.Stream.Lines.Where(line => line.StartsWith("unsubscribe|", StringComparison.Ordinal)).ToList();

        public List<string> SubscriptionsTo(string schema)
        {
            return this.Stream.Lines.Where(line => line.StartsWith("schema=" + schema + "|", StringComparison.Ordinal)).ToList();
        }

        /// <summary>
        /// Sends records in one piece, after the metadata and the acknowledgments if the session has not started yet.
        /// </summary>
        public void Send(params byte[][] records)
        {
            lock(this.sendLock)
            {
                if(this.isStarted)
                {
                    this.Stream.Send(LiveStreamBuilder.Concat(records));
                }
                else
                {
                    this.heldRecords.Add(LiveStreamBuilder.Concat(records));
                }
            }
        }

        /// <summary>
        /// Drops the connection once what was sent has been read, at the earliest when the session starts.
        /// </summary>
        public void End()
        {
            lock(this.sendLock)
            {
                this.isEnding = true;
                if(this.isStarted)
                {
                    this.Stream.End();
                }
            }
        }

        public void SendHeldAnswers()
        {
            lock(this.sendLock)
            {
                this.HoldsAnswers = false;
                this.SendHeld(this.heldAnswers);
            }
        }

        private void Answer(string line)
        {
            lock(this.sendLock)
            {
                if(line.StartsWith("start_session", StringComparison.Ordinal))
                {
                    this.isStarted = true;
                    this.Stream.FailWrites = this.BreaksOnStart;
                    this.Stream.Send(LiveStreamBuilder.Build(3));
                    if(!this.HoldsAnswers)
                    {
                        this.SendHeld(this.heldAnswers);
                    }

                    this.SendHeld(this.heldRecords);
                    if(this.isEnding)
                    {
                        this.Stream.End();
                    }
                }
                else if(line.StartsWith("schema=", StringComparison.Ordinal) && !line.StartsWith("schema=" + this.UnansweredSchema + "|", StringComparison.Ordinal))
                {
                    this.Stream.FailWrites = this.BreaksAfterARequest;
                    if(this.isStarted && !this.HoldsAnswers)
                    {
                        this.Stream.Send(this.AnswerTo(line));
                    }
                    else
                    {
                        this.heldAnswers.Add(this.AnswerTo(line));
                    }
                }
            }
        }

        private void SendHeld(List<byte[]> heldBytes)
        {
            foreach(byte[] sentBytes in heldBytes)
            {
                this.Stream.Send(sentBytes);
            }

            heldBytes.Clear();
        }

        private byte[] AnswerTo(string line)
        {
            Dictionary<string, string> fields = line.Split('|').Select(pair => pair.Split('=', 2)).ToDictionary(pair => pair[0], pair => pair[1]);
            List<byte[]> errors = new List<byte[]>();
            List<byte[]> mappings = new List<byte[]>();
            foreach(string symbol in fields["symbols"].Split(','))
            {
                if(this.UnknownSymbols.Contains(symbol))
                {
                    errors.Add(LiveStreamBuilder.Error(3, "unknown: " + symbol, LiveErrorCode.SymbolResolutionFailed));
                    continue;
                }

                bool isNq = symbol.StartsWith("NQ", StringComparison.Ordinal) || symbol == "12";
                DbnSType stypeIn = fields["stype_in"] == "continuous" ? DbnSType.Continuous : fields["stype_in"] == "instrument_id" ? DbnSType.InstrumentId : DbnSType.RawSymbol;
                mappings.Add(LiveStreamBuilder.Mapping(3, isNq ? QuoteRecords.Nqh7 : QuoteRecords.Esh7, stypeIn, symbol, isNq ? "NQH7" : "ESH7", this.MappedAtSeconds));
            }

            byte[] acknowledgment = QuoteRecords.System(LiveSystemCode.SubscriptionAck, "accepted", this.MappedAtSeconds);
            return LiveStreamBuilder.Concat(errors.Append(acknowledgment).Concat(mappings).ToArray());
        }
    }

    /// <summary>
    /// A feed or a stream whose connections are the test's gateways, one for each main session and each replay, in the order they were added, on the test's clock. The waits before attempts are kept and
    /// not waited out, and a replay starts at once.
    /// </summary>
    internal class QuoteHarness<TSource> : IAsyncDisposable
        where TSource : DatabentoLiveQuoteSource
    {
        private readonly Queue<Func<Stream>> connections = new Queue<Func<Stream>>();
        private readonly List<TimeSpan> delays = new List<TimeSpan>();
        private readonly List<LiveConnectionStatusChangedEventArgs> statusChanges = new List<LiveConnectionStatusChangedEventArgs>();
        private readonly List<QuoteSubscriptionFaultedEventArgs> faults = new List<QuoteSubscriptionFaultedEventArgs>();
        private int connectionCount;

        public QuoteHarness(Func<DatabentoLiveOptions, Func<string, int, CancellationToken, Task<Stream>>, TSource> createSource, bool autoReconnect = false, int maxReconnectAttempts = 10)
        {
            DatabentoLiveOptions options = new DatabentoLiveOptions { ApiKey = "databento-fake-key", AutoReconnect = autoReconnect, MaxReconnectAttempts = maxReconnectAttempts };
            this.Source = createSource(options, (host, port, cancellationToken) =>
            {
                Interlocked.Increment(ref this.connectionCount);
                lock(this.connections)
                {
                    return Task.FromResult(this.connections.Dequeue()());
                }
            });
            this.Source.Loop.GetUtcNow = () => QuoteRecords.T0;
            this.Source.Loop.ReplayWait = TimeSpan.Zero;
            this.Source.Loop.DelayAsync = (delay, cancellationToken) =>
            {
                lock(this.delays)
                {
                    this.delays.Add(delay);
                }

                return Task.CompletedTask;
            };
            this.Source.ConnectionStatusChanged += (sender, eventArgs) =>
            {
                lock(this.statusChanges)
                {
                    this.statusChanges.Add(eventArgs);
                }
            };
            this.Source.SubscriptionFaulted += (sender, eventArgs) =>
            {
                lock(this.faults)
                {
                    this.faults.Add(eventArgs);
                }
            };
        }

        public TSource Source { get; }

        public IReadOnlyList<TimeSpan> Delays => CopyOf(this.delays);

        public IReadOnlyList<LiveConnectionStatusChangedEventArgs> StatusChanges => CopyOf(this.statusChanges);

        public IReadOnlyList<QuoteSubscriptionFaultedEventArgs> Faults => CopyOf(this.faults);

        public int Connections => Volatile.Read(ref this.connectionCount);

        public QuoteGateway AddGateway()
        {
            QuoteGateway gateway = new QuoteGateway();
            lock(this.connections)
            {
                this.connections.Enqueue(() => gateway.Stream);
            }

            return gateway;
        }

        public void AddUnreachable()
        {
            lock(this.connections)
            {
                this.connections.Enqueue(() => throw new IOException("refused"));
            }
        }

        public async Task StartAsync(string symbol)
        {
            await this.Source.ConnectAsync(Datasets.GlbxMdp3);
            await this.Source.SubscribeQuotesAsync(symbol);
        }

        public async Task UntilAsync(Func<bool> isMet)
        {
            for(int i = 0; i < 500 && !isMet(); ++i)
            {
                await Task.Delay(10);
            }

            Assert.IsTrue(isMet());
        }

        public ValueTask DisposeAsync()
        {
            return this.Source.DisposeAsync();
        }

        private static IReadOnlyList<TItem> CopyOf<TItem>(List<TItem> items)
        {
            lock(items)
            {
                return items.ToArray();
            }
        }
    }

    /// <summary>
    /// A stream on fake gateways, and its one reader.
    /// </summary>
    internal sealed class StreamHarness : QuoteHarness<DatabentoLiveQuoteStream>
    {
        private IAsyncEnumerator<Quote> enumerator;
        private Task<bool> waitingMove;

        public StreamHarness(QuoteStreamOptions quoteOptions, bool autoReconnect = false, int maxReconnectAttempts = 10)
            : base((options, openConnection) => new DatabentoLiveQuoteStream(options, quoteOptions, openConnection), autoReconnect, maxReconnectAttempts)
        {
        }

        /// <summary>
        /// Gives the next quote, or fails after 5 seconds without one.
        /// </summary>
        public async Task<Quote> NextAsync()
        {
            Assert.IsTrue(await this.Move().WaitAsync(TimeSpan.FromSeconds(5)));
            this.waitingMove = null;
            return this.enumerator.Current;
        }

        /// <summary>
        /// Checks that what was sent gives no quote; the read goes on with the next one.
        /// </summary>
        public async Task AssertNoQuoteAsync()
        {
            Task<bool> move = this.Move();
            Assert.AreNotSame(move, await Task.WhenAny(move, Task.Delay(100)), "a quote");
        }

        public async Task StopReadingAsync()
        {
            await this.enumerator.DisposeAsync();
            this.enumerator = null;
            this.waitingMove = null;
        }

        private Task<bool> Move()
        {
            this.enumerator ??= this.Source.ReadQuotesAsync().GetAsyncEnumerator();
            return this.waitingMove ??= this.enumerator.MoveNextAsync().AsTask();
        }
    }
}
