using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using Databento.CSharpApiClient.DataModel;

using static Databento.CSharpApiClient.UnitTests.QuoteRecords;

namespace Databento.CSharpApiClient.UnitTests
{
    /// <summary>
    /// What the quote feed adds to the loop that <see cref="DatabentoLiveQuoteStreamTests"/> cover: the latest quote, whether or not anyone asks for it.
    /// </summary>
    [TestClass]
    public class DatabentoLiveQuoteFeedTests
    {
        [TestMethod]
        public async Task GetQuote_IsThereOnceSubscribed_AndStaysTheLatest()
        {
            await using QuoteHarness<DatabentoLiveQuoteFeed> harness = CreateHarness(new QuoteOptions());
            QuoteGateway main = harness.AddGateway();
            QuoteGateway replay = harness.AddGateway();
            await harness.StartAsync("ES.v.0");
            Quote first = harness.Source.GetQuote("ES.v.0");
            Assert.AreEqual("ESH7", first.Symbol);
            Assert.IsFalse(first.HasQuote);
            Assert.AreEqual(QuoteTotalsStatus.Pending, first.TotalsStatus);
            Assert.AreSame(first, harness.Source.GetQuote("ES.V.0"));

            replay.Send(Bar(Esh7, -60, 100, 105, 95, 500), EndOfInterval("ohlcv-1s", 2));
            main.Send(Bbo(Esh7, 3, 101, 3, 101.25, 4, 101.25, 2));
            await harness.UntilAsync(() => harness.Source.GetQuote("ES.v.0") is { HasQuote: true, TotalsStatus: QuoteTotalsStatus.Ready });
            AssertBook(harness.Source.GetQuote("ES.v.0"), 101, 3, 101.25, 4, 101.25, 2);
            AssertTotals(harness.Source.GetQuote("ES.v.0"), 100, 105, 95, 500);

            // a bar changes the totals at once, and nothing else
            main.Send(Bar(Esh7, 3, 101, 106, 101, 20));
            await harness.UntilAsync(() => harness.Source.GetQuote("ES.v.0").Volume == 520);
            Quote refreshed = harness.Source.GetQuote("ES.v.0");
            Assert.AreEqual(106, refreshed.High);
            Assert.AreEqual(101, refreshed.Bid);
            Assert.AreEqual(T0.AddSeconds(3), refreshed.Time);
        }

        [TestMethod]
        public async Task GetQuote_NotSubscribed_Throws()
        {
            await using QuoteHarness<DatabentoLiveQuoteFeed> harness = CreateHarness(new QuoteOptions { IncludeTotals = false });
            harness.AddGateway();
            Assert.ThrowsException<InvalidOperationException>(() => harness.Source.GetQuote("ESH7"));
            await harness.StartAsync("ESH7");
            Assert.IsNotNull(harness.Source.GetQuote("ESH7"));
            Assert.ThrowsException<InvalidOperationException>(() => harness.Source.GetQuote("ES.v.0"));
            Assert.ThrowsException<ArgumentException>(() => harness.Source.GetQuote("ES.FUT"));
            Assert.ThrowsException<ArgumentNullException>(() => harness.Source.GetQuote(null));

            await harness.Source.UnsubscribeQuotesAsync("ESH7");
            Assert.ThrowsException<InvalidOperationException>(() => harness.Source.GetQuote("ESH7"));
            harness.Source.Dispose();
            Assert.ThrowsException<ObjectDisposedException>(() => harness.Source.GetQuote("ESH7"));
        }

        [TestMethod]
        public async Task Outage_IsNoticedWithoutAReader_AndTheLastQuoteStays()
        {
            await using QuoteHarness<DatabentoLiveQuoteFeed> harness = CreateHarness(new QuoteOptions { IncludeTotals = false });
            QuoteGateway first = harness.AddGateway();
            await harness.StartAsync("ESH7");
            first.Send(Bbo(Esh7, 3, 101, 3, 102, 4, 101, 2));
            first.End();
            await harness.UntilAsync(() => harness.StatusChanges.Count == 2);
            Assert.AreEqual(LiveConnectionStatus.Disconnected, harness.Source.ConnectionStatus);
            Assert.IsFalse(harness.StatusChanges.Last().IsReconnecting);
            Assert.AreEqual(101, harness.Source.GetQuote("ESH7").Bid);

            QuoteGateway second = harness.AddGateway();
            await harness.Source.ReconnectAsync();
            await harness.UntilAsync(() => !harness.Source.GetQuote("ESH7").HasQuote);
            second.Send(Bbo(Esh7, 5, 103, 3, 104, 4, 103, 2));
            await harness.UntilAsync(() => harness.Source.GetQuote("ESH7").Bid == 103);
            await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => harness.Source.ReconnectAsync());
        }

        [TestMethod]
        public async Task Disconnected_UnsubscribingWorks_AndTheRestIsSubscribedAgain()
        {
            await using QuoteHarness<DatabentoLiveQuoteFeed> harness = CreateHarness(new QuoteOptions { IncludeTotals = false });
            QuoteGateway first = harness.AddGateway();
            await harness.StartAsync("ESH7");
            await harness.Source.SubscribeQuotesAsync("NQH7");
            first.End();
            await harness.UntilAsync(() => harness.StatusChanges.Count == 2);
            await harness.Source.UnsubscribeQuotesAsync("ESH7");

            QuoteGateway second = harness.AddGateway();
            await harness.Source.ReconnectAsync();
            StringAssert.Contains(second.SubscriptionsTo("bbo-1s").Single(), "symbols=12|");
        }

        [TestMethod]
        public async Task GetQuote_FromSeveralThreads_IsAlwaysWhole()
        {
            const int TradeCount = 20000;
            await using QuoteHarness<DatabentoLiveQuoteFeed> harness = CreateHarness(new QuoteOptions { Granularity = QuoteGranularity.EveryTrade });
            QuoteGateway main = harness.AddGateway();
            harness.AddGateway().Send(EndOfInterval("ohlcv-1s", 2));
            await harness.StartAsync("ESH7");
            await harness.UntilAsync(() => harness.Source.GetQuote("ESH7").TotalsStatus == QuoteTotalsStatus.Ready);
            Task[] readers = Enumerable.Range(0, 4).Select(readerIndex => Task.Run(() =>
            {
                long lastVolume = 0;
                while(lastVolume < TradeCount)
                {
                    // each trade has size 1 and a price that is its number, so every field of a whole quote says the same
                    Quote quote = harness.Source.GetQuote("ESH7");
                    Assert.IsTrue(quote.Volume >= lastVolume);
                    lastVolume = quote.Volume.Value;
                    if(lastVolume > 0)
                    {
                        Assert.AreEqual(lastVolume, quote.Last);
                        Assert.AreEqual(lastVolume, quote.High);
                        Assert.AreEqual(lastVolume, quote.Ask);
                    }
                }
            })).ToArray();
            main.Send(Enumerable.Range(1, TradeCount).Select(i => TopOfBook(Esh7, 3, 'T', i, 1, 0.5, 5, i, 6)).ToArray());
            await Task.WhenAll(readers).WaitAsync(TimeSpan.FromSeconds(20));
        }

        [TestMethod]
        public void Synchronous_CallsDoTheSame()
        {
            using QuoteHarnessScope scope = new QuoteHarnessScope(CreateHarness(new QuoteOptions { IncludeTotals = false }));
            QuoteGateway first = scope.Harness.AddGateway();
            scope.Harness.Source.Connect(Datasets.GlbxMdp3);
            Assert.AreEqual(Datasets.GlbxMdp3, scope.Harness.Source.Dataset);
            scope.Harness.Source.SubscribeQuotes("ESH7");
            Assert.IsNotNull(scope.Harness.Source.GetQuote("ESH7"));
            scope.Harness.Source.UnsubscribeQuotes("ESH7");
            Assert.AreEqual(1, first.Unsubscriptions.Count);
            first.End();
            Assert.IsTrue(SpinWait.SpinUntil(() => scope.Harness.StatusChanges.Count == 2, TimeSpan.FromSeconds(5)));
            scope.Harness.AddGateway();
            scope.Harness.Source.Reconnect();
            Assert.AreEqual(LiveConnectionStatus.Connected, scope.Harness.Source.ConnectionStatus);
        }

        [TestMethod]
        public void Constructor_RefusesOptionsThatCannotBe()
        {
            DatabentoLiveOptions options = new DatabentoLiveOptions { ApiKey = "databento-fake-key" };
            Assert.ThrowsException<ArgumentNullException>(() => new DatabentoLiveQuoteFeed(null, new QuoteOptions()));
            Assert.ThrowsException<ArgumentNullException>(() => new DatabentoLiveQuoteFeed(options, null));
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => new DatabentoLiveQuoteFeed(options, new QuoteOptions { Granularity = (QuoteGranularity)3 }));
        }

        private static QuoteHarness<DatabentoLiveQuoteFeed> CreateHarness(QuoteOptions quoteOptions)
        {
            return new QuoteHarness<DatabentoLiveQuoteFeed>((options, openConnection) => new DatabentoLiveQuoteFeed(options, quoteOptions, openConnection));
        }

        /// <summary>
        /// Disposes a harness from a test that is not asynchronous.
        /// </summary>
        private sealed class QuoteHarnessScope : IDisposable
        {
            public QuoteHarnessScope(QuoteHarness<DatabentoLiveQuoteFeed> harness)
            {
                this.Harness = harness;
            }

            public QuoteHarness<DatabentoLiveQuoteFeed> Harness { get; }

            public void Dispose()
            {
                this.Harness.Source.Dispose();
            }
        }
    }
}
