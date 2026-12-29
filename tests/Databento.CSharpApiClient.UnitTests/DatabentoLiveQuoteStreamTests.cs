using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using Databento.CSharpApiClient.DataModel;
using Databento.CSharpApiClient.DataModel.Dbn;
using Databento.CSharpApiClient.Exceptions;

using static Databento.CSharpApiClient.UnitTests.QuoteRecords;

namespace Databento.CSharpApiClient.UnitTests
{
    /// <summary>
    /// The quote stream, and the loop it shares with the feed, on fake gateways that acknowledge and map as the live one does.
    /// </summary>
    [TestClass]
    public class DatabentoLiveQuoteStreamTests
    {
        private static readonly TimeSpan OneSecond = TimeSpan.FromSeconds(1);

        // the week after T0: 17:00 in Chicago on Thursday, 16:00 on Friday and 17:00 on Sunday, by when the clocks have gone forward
        private static readonly DateTimeOffset ThursdayOpen = new DateTimeOffset(2026, 3, 5, 23, 0, 0, TimeSpan.Zero);
        private static readonly DateTimeOffset FridayClose = new DateTimeOffset(2026, 3, 6, 22, 0, 0, TimeSpan.Zero);
        private static readonly DateTimeOffset SundayOpen = new DateTimeOffset(2026, 3, 8, 22, 0, 0, TimeSpan.Zero);

        // =====================================================================
        // Quotes and totals
        // =====================================================================

        [TestMethod]
        public async Task OneSecond_FirstQuoteAtOnce_ThenTheTotals_ThenOneASecond()
        {
            await using StreamHarness harness = new StreamHarness(new QuoteStreamOptions());
            QuoteGateway main = harness.AddGateway();
            QuoteGateway replay = harness.AddGateway();
            await harness.Source.ConnectAsync(Datasets.GlbxMdp3);
            await harness.Source.SubscribeQuotesAsync("ES.v.0");

            Quote first = await harness.NextAsync();
            Assert.AreEqual("ES.v.0", first.RequestedSymbol);
            Assert.AreEqual("ESH7", first.Symbol);
            Assert.AreEqual(Esh7, first.InstrumentId);
            Assert.AreEqual(T0.AddSeconds(0.4), first.Time);
            Assert.IsFalse(first.HasQuote);
            Assert.IsNull(first.Bid);
            Assert.IsNull(first.Volume);
            Assert.AreEqual(QuoteTotalsStatus.Pending, first.TotalsStatus);

            // the replayed bars from the cut on are the live ones, and count once
            replay.Send(Bar(Esh7, -60, 100, 105, 95, 500), Bar(Esh7, 1, 101, 102, 100, 10), Bar(Esh7, 2, 200, 200, 200, 7), EndOfInterval("ohlcv-1s", 3));
            Quote ready = await harness.NextAsync();
            AssertTotals(ready, 100, 105, 95, 510);
            Assert.AreEqual(LastReset, ready.PriceTotalsSince);
            Assert.AreEqual(LastReset, ready.VolumeSince);
            Assert.IsFalse(ready.HasQuote);

            // and the live ones from before the cut are the replayed ones, however late they are read
            main.Send(Bar(Esh7, 1, 101, 102, 100, 10), Bar(Esh7, 2, 101, 106, 101, 20), Bbo(Esh7, 3, 101, 3, 101.25, 4, 101.25, 2), EndOfInterval("ohlcv-1s", 3));
            Quote third = await harness.NextAsync();
            AssertTotals(third, 100, 106, 95, 530);
            AssertBook(third, 101, 3, 101.25, 4, 101.25, 2);
            Assert.AreEqual(T0.AddSeconds(3), third.Time);
            Assert.IsTrue(third.HasQuote);

            Assert.AreEqual(1, main.SubscriptionsTo("bbo-1s").Count);
            Assert.AreEqual(1, main.SubscriptionsTo("ohlcv-1s").Count);
            StringAssert.Contains(main.SubscriptionsTo("bbo-1s")[0], "stype_in=continuous");
            Assert.IsFalse(main.SubscriptionsTo("bbo-1s")[0].Contains("start=", StringComparison.Ordinal));
            string replayLine = replay.SubscriptionsTo("ohlcv-1s").Single();
            StringAssert.Contains(replayLine, "stype_in=instrument_id|start=" + LiveStreamBuilder.Nanoseconds(LastReset).ToString(CultureInfo.InvariantCulture) + "|");
            StringAssert.Contains(replayLine, "symbols=11|");
            await harness.UntilAsync(() => replay.Stream.IsDisposed);
        }

        [TestMethod]
        public async Task OneSecond_NothingChanged_NoQuote_AndTheMarketClosedStillEndsTheReplay()
        {
            await using StreamHarness harness = new StreamHarness(new QuoteStreamOptions());
            QuoteGateway main = harness.AddGateway();
            QuoteGateway replay = harness.AddGateway();
            await harness.StartAsync("ESH7");
            await harness.NextAsync();

            replay.Send(EndOfInterval("ohlcv-1s", 1), EndOfInterval("ohlcv-1s", 2));
            Quote ready = await harness.NextAsync();
            Assert.AreEqual(QuoteTotalsStatus.Ready, ready.TotalsStatus);
            Assert.AreEqual(0, ready.Volume);
            Assert.IsNull(ready.Open);

            main.Send(EndOfInterval("bbo-1s", 4), EndOfInterval("bbo-1s", 5));
            await harness.AssertNoQuoteAsync();
        }

        [TestMethod]
        public async Task OneSided_AndNoTradeYet_AreNull()
        {
            await using StreamHarness harness = new StreamHarness(new QuoteStreamOptions { IncludeTotals = false });
            QuoteGateway main = harness.AddGateway();
            await harness.StartAsync("ESH7");
            Assert.AreEqual(QuoteTotalsStatus.NotRequested, (await harness.NextAsync()).TotalsStatus);

            main.Send(Bbo(Esh7, 3, 101, 3, double.NaN, 0, double.NaN, 0));
            Quote quote = await harness.NextAsync();
            AssertBook(quote, 101, 3, null, null, null, null);
            Assert.IsTrue(quote.HasQuote);
            Assert.IsNull(quote.Volume);
            Assert.AreEqual(0, main.SubscriptionsTo("ohlcv-1s").Count);

            // the book is empty again, and there was no trade
            main.Send(Bbo(Esh7, 4, double.NaN, 0, double.NaN, 0, double.NaN, 0));
            Quote empty = await harness.NextAsync();
            AssertBook(empty, null, null, null, null, null, null);
            Assert.IsFalse(empty.HasQuote);
            Assert.AreEqual(T0.AddSeconds(4), empty.Time);
        }

        [DataTestMethod]
        [DataRow(null, null, null, false)]
        [DataRow(101.0, null, null, true)]
        [DataRow(null, 101.0, null, true)]
        [DataRow(null, null, 101.0, true)]
        [DataRow(0.0, null, null, true)]
        [DataRow(100.0, 101.0, 100.5, true)]
        public void HasQuote_AnyOfBidAskAndLast(double? bid, double? ask, double? last, bool hasQuote)
        {
            Assert.AreEqual(hasQuote, new Quote { Bid = bid, Ask = ask, Last = last }.HasQuote);
        }

        [TestMethod]
        public async Task Reset_StartsTheTotalsAnew()
        {
            await using StreamHarness harness = new StreamHarness(new QuoteStreamOptions());
            QuoteGateway main = harness.AddGateway();
            QuoteGateway replay = harness.AddGateway();
            await harness.StartAsync("ESH7");
            await harness.NextAsync();
            replay.Send(Bar(Esh7, -60, 100, 105, 95, 500), EndOfInterval("ohlcv-1s", 2));
            await harness.NextAsync();

            // 17:00 in Chicago is 8.5 hours on
            double reset = 8.5 * 3600;
            main.Send(Bbo(Esh7, reset, 101, 3, 102, 4, 101, 2), EndOfInterval("bbo-1s", reset));
            Quote atReset = await harness.NextAsync();
            Assert.AreEqual(0, atReset.Volume);
            Assert.IsNull(atReset.High);
            Assert.AreEqual(101, atReset.Last);
            Assert.AreEqual(T0.AddSeconds(reset), atReset.VolumeSince);

            main.Send(Bar(Esh7, reset, 103, 104, 103, 5), Bbo(Esh7, reset + 1, 101, 3, 102, 4, 103, 5));
            AssertTotals(await harness.NextAsync(), 103, 104, 103, 5);
        }

        [TestMethod]
        public async Task ConnectedOverAWeekend_FridaysTotalsStay_UntilTheSundayReset()
        {
            await using StreamHarness harness = new StreamHarness(new QuoteStreamOptions());
            QuoteGateway main = harness.AddGateway();
            QuoteGateway replay = harness.AddGateway();
            await harness.StartAsync("ESH7");
            await harness.NextAsync();
            replay.Send(Bar(Esh7, -60, 100, 105, 95, 500), EndOfInterval("ohlcv-1s", 2));
            await harness.NextAsync();

            // the last second before the close, at 16:00 in Chicago on Friday, in the session that began on Thursday
            double close = SecondsTo(FridayClose);
            main.Send(Bar(Esh7, close - 1, 110, 112, 109, 40), Bbo(Esh7, close, 110, 3, 111, 4, 110, 2));
            AssertTotals(await harness.NextAsync(), 110, 112, 109, 40);

            // only the intervals' ends come while the market is closed, over 17:00 on Friday, which is no reset
            main.Send(EndOfInterval("ohlcv-1s", close + 3600), EndOfInterval("bbo-1s", close + 3600), EndOfInterval("ohlcv-1s", close + 86400), EndOfInterval("bbo-1s", close + 86400));
            await harness.AssertNoQuoteAsync();

            // the book moves before the open, while Friday's totals stand
            double open = SecondsTo(SundayOpen);
            main.Send(Bbo(Esh7, open - 1, 113, 3, 114, 4, 110, 2));
            Quote beforeOpen = await harness.NextAsync();
            AssertTotals(beforeOpen, 110, 112, 109, 40);
            Assert.AreEqual(ThursdayOpen, beforeOpen.VolumeSince);

            main.Send(Bar(Esh7, open, 114, 115, 113, 6), Bbo(Esh7, open + 1, 114, 3, 115, 4, 115, 2));
            Quote afterOpen = await harness.NextAsync();
            AssertTotals(afterOpen, 114, 115, 113, 6);
            Assert.AreEqual(SundayOpen, afterOpen.PriceTotalsSince);
            Assert.AreEqual(SundayOpen, afterOpen.VolumeSince);
            Assert.AreEqual(2, harness.Connections);
        }

        [TestMethod]
        public async Task ReconnectedAfterFridaysClose_ReplaysFromThursday_AndTheSundayResetStillComes()
        {
            await using StreamHarness harness = new StreamHarness(new QuoteStreamOptions(), autoReconnect: true);
            QuoteGateway first = harness.AddGateway();
            QuoteGateway firstReplay = harness.AddGateway();
            QuoteGateway second = harness.AddGateway();
            QuoteGateway secondReplay = harness.AddGateway();

            // on Friday evening: from Saturday's restart on, the live gateway refuses the bars of the session before
            double fridayEvening = SecondsTo(FridayClose) + 7200;
            second.MappedAtSeconds = fridayEvening;
            secondReplay.MappedAtSeconds = fridayEvening;
            await harness.StartAsync("ES.v.0");
            await harness.NextAsync();
            firstReplay.Send(Bar(Esh7, -60, 100, 105, 95, 500), EndOfInterval("ohlcv-1s", 2));
            await harness.NextAsync();
            first.End();

            Assert.AreEqual(QuoteTotalsStatus.Pending, (await harness.NextAsync()).TotalsStatus);
            double close = SecondsTo(FridayClose);
            secondReplay.Send(Bar(Esh7, close - 7200, 108, 111, 107, 60), Bar(Esh7, close - 1, 110, 112, 109, 40), EndOfInterval("ohlcv-1s", fridayEvening + 3));
            Quote ready = await harness.NextAsync();
            AssertTotals(ready, 108, 112, 107, 100);
            Assert.AreEqual(ThursdayOpen, ready.VolumeSince);
            StringAssert.Contains(secondReplay.SubscriptionsTo("ohlcv-1s").Single(), "|start=" + LiveStreamBuilder.Nanoseconds(ThursdayOpen).ToString(CultureInfo.InvariantCulture) + "|");

            double open = SecondsTo(SundayOpen);
            second.Send(Bar(Esh7, open, 114, 115, 113, 6), Bbo(Esh7, open + 1, 114, 3, 115, 4, 115, 2));
            Quote afterOpen = await harness.NextAsync();
            AssertTotals(afterOpen, 114, 115, 113, 6);
            Assert.AreEqual(SundayOpen, afterOpen.VolumeSince);
        }

        [TestMethod]
        public async Task ResetMissedWhileDisconnected_ReplaysFromIt()
        {
            await using StreamHarness harness = new StreamHarness(new QuoteStreamOptions(), autoReconnect: true);
            QuoteGateway first = harness.AddGateway();
            QuoteGateway firstReplay = harness.AddGateway();
            QuoteGateway second = harness.AddGateway();
            QuoteGateway secondReplay = harness.AddGateway();
            double open = SecondsTo(SundayOpen);
            second.MappedAtSeconds = open + 300;
            secondReplay.MappedAtSeconds = open + 300;
            await harness.StartAsync("ES.v.0");
            await harness.NextAsync();
            firstReplay.Send(Bar(Esh7, -60, 100, 105, 95, 500), EndOfInterval("ohlcv-1s", 2));
            await harness.NextAsync();
            first.End();

            Assert.AreEqual(QuoteTotalsStatus.Pending, (await harness.NextAsync()).TotalsStatus);
            secondReplay.Send(Bar(Esh7, open, 114, 115, 113, 6), Bar(Esh7, open + 299, 116, 117, 116, 9), EndOfInterval("ohlcv-1s", open + 303));
            Quote ready = await harness.NextAsync();
            AssertTotals(ready, 114, 117, 113, 15);
            Assert.AreEqual(SundayOpen, ready.VolumeSince);
            StringAssert.Contains(secondReplay.SubscriptionsTo("ohlcv-1s").Single(), "|start=" + LiveStreamBuilder.Nanoseconds(SundayOpen).ToString(CultureInfo.InvariantCulture) + "|");
        }

        [TestMethod]
        public async Task SubscribedLateInTheDay_ABarForEverySecondSinceTheReset_QuotesGoOnMeanwhile_AndNoneIsMissed()
        {
            await using StreamHarness harness = new StreamHarness(new QuoteStreamOptions());
            QuoteGateway main = harness.AddGateway();
            QuoteGateway replay = harness.AddGateway();
            await harness.StartAsync("ESH7");
            await harness.NextAsync();

            // the replay stops halfway, so that the live bars from the cut on come while it runs
            int secondsSinceReset = (int)(T0 - LastReset).TotalSeconds;
            List<byte[]> bars = new List<byte[]>();
            long volume = 0;
            for(int second = -secondsSinceReset; second < 2; ++second)
            {
                uint size = (uint)((second + secondsSinceReset) % 7 + 1);
                volume += size;
                bars.Add(Bar(Esh7, second, 100, 101, 99, size));
            }

            replay.Send(bars.Take(bars.Count / 2).ToArray());
            for(int second = 2; second < 12; ++second)
            {
                main.Send(Bar(Esh7, second, 100, 100 + second, 99, 10), Bbo(Esh7, second + 1, 100, 3, 101, 4, 100, 2));
                Quote pending = await harness.NextAsync();
                Assert.AreEqual(QuoteTotalsStatus.Pending, pending.TotalsStatus);
                Assert.AreEqual(T0.AddSeconds(second + 1), pending.Time);
            }

            // the gateway replays the live seconds too, which count once
            replay.Send(bars.Skip(bars.Count / 2).ToArray());
            replay.Send(Bar(Esh7, 2, 100, 102, 99, 10), Bar(Esh7, 3, 100, 103, 99, 10), EndOfInterval("ohlcv-1s", 4));
            AssertTotals(await harness.NextAsync(), 100, 111, 99, volume + 100);
        }

        [TestMethod]
        public async Task EveryTrade_AQuoteForEachTrade_WhichMakeTheTotals()
        {
            await using StreamHarness harness = new StreamHarness(new QuoteStreamOptions { Granularity = QuoteGranularity.EveryTrade });
            QuoteGateway main = harness.AddGateway();
            QuoteGateway replay = harness.AddGateway();
            await harness.StartAsync("ESH7");
            await harness.NextAsync();

            main.Send(TopOfBook(Esh7, 1.5, 'T', 101, 1, 100.75, 5, 101, 6), TopOfBook(Esh7, 2, 'T', 107, 2, 100.75, 5, 107, 6));
            Assert.AreEqual(101, (await harness.NextAsync()).Last);
            Quote second = await harness.NextAsync();
            AssertBook(second, 100.75, 5, 107, 6, 107, 2);
            Assert.AreEqual(QuoteTotalsStatus.Pending, second.TotalsStatus);

            // the first trade is in the replay's bars, the second is not
            replay.Send(Bar(Esh7, 1, 100, 101, 99, 50), EndOfInterval("ohlcv-1s", 2));
            AssertTotals(await harness.NextAsync(), 100, 107, 99, 52);
            Assert.AreEqual(0, main.SubscriptionsTo("ohlcv-1s").Count);
            Assert.AreEqual(1, main.SubscriptionsTo("tbbo").Count);
        }

        [TestMethod]
        public async Task EveryChange_AQuoteForEachChange_AndEveryTradeCounts()
        {
            await using StreamHarness harness = new StreamHarness(new QuoteStreamOptions { Granularity = QuoteGranularity.EveryChange });
            QuoteGateway main = harness.AddGateway();
            QuoteGateway replay = harness.AddGateway();
            await harness.StartAsync("ESH7");
            await harness.NextAsync();
            replay.Send(EndOfInterval("ohlcv-1s", 2));
            await harness.NextAsync();

            main.Send(
                TopOfBook(Esh7, 3, 'T', 101, 1, 100.75, 5, 101, 6),
                TopOfBook(Esh7, 3.1, 'T', 102, 2, 100.75, 5, 102, 6),
                TopOfBook(Esh7, 3.2, 'A', 90, 9, 101.75, 7, 102, 8));
            AssertTotals(await harness.NextAsync(), 101, 101, 101, 1);
            AssertTotals(await harness.NextAsync(), 101, 102, 101, 3);
            Quote third = await harness.NextAsync();
            AssertBook(third, 101.75, 7, 102, 8, 102, 2);
            AssertTotals(third, 101, 102, 101, 3);
            await harness.AssertNoQuoteAsync();
            StringAssert.Contains(main.Stream.Lines.Single(line => line.StartsWith("auth=", StringComparison.Ordinal)), "slow_reader_behavior=warn");
        }

        [TestMethod]
        public async Task SlowReader_GetsTheLatestQuotes_AndTheTotalsCountEveryTrade()
        {
            await using StreamHarness harness = new StreamHarness(new QuoteStreamOptions { Granularity = QuoteGranularity.EveryTrade, MaxQueuedQuotesPerSymbol = 2 });
            QuoteGateway main = harness.AddGateway();
            QuoteGateway replay = harness.AddGateway();
            await harness.StartAsync("NQH7");
            await harness.NextAsync();
            replay.Send(EndOfInterval("ohlcv-1s", 2));
            await harness.NextAsync();
            harness.AddGateway().Send(EndOfInterval("ohlcv-1s", 2));
            await harness.Source.SubscribeQuotesAsync("ESH7");
            await harness.NextAsync();
            await harness.NextAsync();

            // the quiet symbol's one quote stays, however many the busy one has
            main.Send(TopOfBook(Nqh7, 3, 'T', 200, 1, 199, 5, 200, 6));
            main.Send(Enumerable.Range(1, 50).Select(i => TopOfBook(Esh7, 3 + (i / 100.0), 'T', 100 + i, 2, 100, 5, 9999, 6)).ToArray());
            await harness.UntilAsync(() => harness.Source.DroppedQuoteCount == 48);
            Assert.AreEqual("NQH7", (await harness.NextAsync()).Symbol);
            Assert.AreEqual(149, (await harness.NextAsync()).Last);
            Quote latest = await harness.NextAsync();
            AssertTotals(latest, 101, 150, 101, 100);
            await harness.AssertNoQuoteAsync();
        }

        [TestMethod]
        public async Task WaitForTotals_HoldsTheQuotesBack()
        {
            await using StreamHarness harness = new StreamHarness(new QuoteStreamOptions { WaitForTotals = true });
            QuoteGateway main = harness.AddGateway();
            QuoteGateway replay = harness.AddGateway();
            await harness.StartAsync("ESH7");
            main.Send(Bbo(Esh7, 1, 101, 3, 102, 4, 101, 2), Bbo(Esh7, 2, 101.5, 3, 102, 4, 101, 2));
            await harness.AssertNoQuoteAsync();

            replay.Send(Bar(Esh7, -60, 100, 105, 95, 500), EndOfInterval("ohlcv-1s", 2));
            Quote quote = await harness.NextAsync();
            Assert.AreEqual(101.5, quote.Bid);
            AssertTotals(quote, 100, 105, 95, 500);
        }

        [TestMethod]
        public async Task WaitForTotals_AfterAReconnect_HoldsTheQuotesBackAgain()
        {
            await using StreamHarness harness = new StreamHarness(new QuoteStreamOptions { WaitForTotals = true }, autoReconnect: true);
            QuoteGateway first = harness.AddGateway();
            QuoteGateway firstReplay = harness.AddGateway();
            QuoteGateway second = harness.AddGateway();
            QuoteGateway secondReplay = harness.AddGateway();
            await harness.StartAsync("ESH7");
            firstReplay.Send(Bar(Esh7, -60, 100, 105, 95, 500), EndOfInterval("ohlcv-1s", 2));
            await harness.NextAsync();
            first.End();

            second.Send(Bbo(Esh7, 1, 101, 3, 102, 4, 101, 2));
            await harness.AssertNoQuoteAsync();
            secondReplay.Send(Bar(Esh7, -60, 100, 105, 95, 650), EndOfInterval("ohlcv-1s", 2));
            Quote quote = await harness.NextAsync();
            Assert.AreEqual(650, quote.Volume);
            Assert.AreEqual(101, quote.Bid);
        }

        [TestMethod]
        public async Task ResetDuringAReplay_CountsFromIt()
        {
            await using StreamHarness harness = new StreamHarness(new QuoteStreamOptions
            {
                TotalsResets = new TotalsResets("UTC", new[] { new DailyReset(new TimeOnly(14, 30, 3)) }, new[] { new DailyReset(TimeOnly.MinValue) }),
            });
            QuoteGateway main = harness.AddGateway();
            QuoteGateway replay = harness.AddGateway();
            await harness.StartAsync("ESH7");
            await harness.NextAsync();

            // the prices are reset 3 seconds in, while the replay is still at the bars before the cut
            main.Send(Bar(Esh7, 2, 90, 90, 90, 20), Bar(Esh7, 3, 101, 102, 101, 30), EndOfInterval("bbo-1s", 4));
            await harness.AssertNoQuoteAsync();
            replay.Send(Bar(Esh7, -60, 100, 105, 95, 500), EndOfInterval("ohlcv-1s", 2));
            Quote quote = await harness.NextAsync();
            AssertTotals(quote, 101, 102, 101, 550);
            Assert.AreEqual(T0.AddSeconds(3), quote.PriceTotalsSince);
            StringAssert.Contains(
                replay.SubscriptionsTo("ohlcv-1s").Single(),
                "start=" + LiveStreamBuilder.Nanoseconds(new DateTimeOffset(2026, 3, 1, 14, 30, 3, TimeSpan.Zero)).ToString(CultureInfo.InvariantCulture) + "|");
        }

        [DataTestMethod]
        [DataRow(false, 30)]
        [DataRow(true, 42)]
        public async Task ResetBetweenTheMappingAndTheCut_CountsFromIt(bool hasBarSinceTheReset, int volume)
        {
            // the reset is 1 second in and the cut 2, so the bars of the second between them are the replay's
            DailyReset[] resets = { new DailyReset(new TimeOnly(14, 30, 1)) };
            await using StreamHarness harness = new StreamHarness(new QuoteStreamOptions { TotalsResets = new TotalsResets("UTC", resets, resets) });
            QuoteGateway main = harness.AddGateway();
            QuoteGateway replay = harness.AddGateway();
            await harness.StartAsync("ESH7");
            await harness.NextAsync();
            replay.Send(Bar(Esh7, -60, 100, 105, 95, 500));
            if(hasBarSinceTheReset)
            {
                replay.Send(Bar(Esh7, 1, 101, 102, 101, 12));
            }

            replay.Send(EndOfInterval("ohlcv-1s", 2));
            Quote ready = await harness.NextAsync();
            Assert.AreEqual(QuoteTotalsStatus.Ready, ready.TotalsStatus);
            Assert.AreEqual(T0.AddSeconds(1), ready.VolumeSince);

            main.Send(Bar(Esh7, 2, 101, 102, 101, 30), Bbo(Esh7, 3, 101, 3, 102, 4, 101, 2));
            AssertTotals(await harness.NextAsync(), 101, 102, 101, volume);
        }

        // =====================================================================
        // Symbols
        // =====================================================================

        [TestMethod]
        public async Task TwoNamesOfAContract_AQuoteForEach_AndOneReplay()
        {
            await using StreamHarness harness = new StreamHarness(new QuoteStreamOptions());
            QuoteGateway main = harness.AddGateway();
            QuoteGateway replay = harness.AddGateway();
            await harness.StartAsync("ESH7");
            await harness.NextAsync();
            replay.Send(Bar(Esh7, -60, 100, 105, 95, 500), EndOfInterval("ohlcv-1s", 2));
            await harness.NextAsync();

            await harness.Source.SubscribeQuotesAsync("ES.v.0");
            Quote joined = await harness.NextAsync();
            Assert.AreEqual("ES.v.0", joined.RequestedSymbol);
            AssertTotals(joined, 100, 105, 95, 500);

            main.Send(Bbo(Esh7, 3, 101, 3, 102, 4, 101, 2));
            CollectionAssert.AreEqual(new[] { "ESH7", "ES.v.0" }, new[] { (await harness.NextAsync()).RequestedSymbol, (await harness.NextAsync()).RequestedSymbol });

            // one of them goes, and the gateway is told only once the other goes too
            await harness.Source.UnsubscribeQuotesAsync("ESH7");
            main.Send(Bbo(Esh7, 4, 101, 3, 102, 4, 101, 2));
            Assert.AreEqual("ES.v.0", (await harness.NextAsync()).RequestedSymbol);
            Assert.AreEqual(0, main.Unsubscriptions.Count);

            await harness.Source.UnsubscribeQuotesAsync("ES.v.0");
            CollectionAssert.AreEqual(
                new[] { "unsubscribe|schema=ohlcv-1s|stype_in=instrument_id|symbols=11|is_last=1", "unsubscribe|schema=bbo-1s|stype_in=instrument_id|symbols=11|is_last=1" },
                main.Unsubscriptions.ToArray());
            main.Send(Bbo(Esh7, 5, 101, 3, 102, 4, 101, 2));
            await harness.AssertNoQuoteAsync();
            Assert.AreEqual(2, harness.Connections);
        }

        [TestMethod]
        public async Task SubscribedAgain_StartsAnew()
        {
            await using StreamHarness harness = new StreamHarness(new QuoteStreamOptions());
            QuoteGateway main = harness.AddGateway();
            QuoteGateway firstReplay = harness.AddGateway();
            QuoteGateway secondReplay = harness.AddGateway();
            await harness.StartAsync("ESH7");
            await harness.NextAsync();
            firstReplay.Send(Bar(Esh7, -60, 100, 105, 95, 500), EndOfInterval("ohlcv-1s", 2));
            await harness.NextAsync();
            await harness.Source.UnsubscribeQuotesAsync("ESH7");

            await harness.Source.SubscribeQuotesAsync("ESH7");
            Assert.AreEqual(QuoteTotalsStatus.Pending, (await harness.NextAsync()).TotalsStatus);
            secondReplay.Send(Bar(Esh7, -60, 100, 105, 95, 600), EndOfInterval("ohlcv-1s", 2));
            Assert.AreEqual(600, (await harness.NextAsync()).Volume);
            Assert.AreEqual(2, main.SubscriptionsTo("bbo-1s").Count);
        }

        [TestMethod]
        public async Task SubscribedDuringAReplay_FollowsWithItsOwn()
        {
            await using StreamHarness harness = new StreamHarness(new QuoteStreamOptions());
            harness.AddGateway();
            QuoteGateway firstReplay = harness.AddGateway();
            QuoteGateway secondReplay = harness.AddGateway();
            await harness.StartAsync("ESH7");
            await harness.NextAsync();
            Task<Quote> next = harness.NextAsync();
            await harness.UntilAsync(() => harness.Connections == 2);
            await harness.Source.SubscribeQuotesAsync("NQH7");
            Assert.AreEqual("NQH7", (await next).RequestedSymbol);

            firstReplay.Send(Bar(Esh7, -60, 100, 105, 95, 500), EndOfInterval("ohlcv-1s", 2));
            Assert.AreEqual(500, (await harness.NextAsync()).Volume);
            secondReplay.Send(Bar(Nqh7, -60, 200, 205, 195, 70), EndOfInterval("ohlcv-1s", 2));
            Quote second = await harness.NextAsync();
            Assert.AreEqual("NQH7", second.Symbol);
            AssertTotals(second, 200, 205, 195, 70);
            StringAssert.Contains(secondReplay.SubscriptionsTo("ohlcv-1s").Single(), "symbols=12|");
        }

        [TestMethod]
        public async Task SubscribedOneAfterAnother_ShareAReplay()
        {
            await using StreamHarness harness = new StreamHarness(new QuoteStreamOptions());
            harness.Source.Loop.ReplayWait = TimeSpan.FromMilliseconds(300);
            harness.AddGateway();
            QuoteGateway replay = harness.AddGateway();
            await harness.StartAsync("ESH7");
            await harness.Source.SubscribeQuotesAsync("NQH7");
            Assert.AreEqual(1, harness.Connections);
            Assert.AreEqual("ESH7", (await harness.NextAsync()).RequestedSymbol);
            Assert.AreEqual("NQH7", (await harness.NextAsync()).RequestedSymbol);
            replay.Send(Bar(Esh7, -60, 100, 105, 95, 500), Bar(Nqh7, -60, 200, 205, 195, 70), EndOfInterval("ohlcv-1s", 2));
            CollectionAssert.AreEquivalent(new long?[] { 500, 70 }, new[] { (await harness.NextAsync()).Volume, (await harness.NextAsync()).Volume });
            StringAssert.Contains(replay.SubscriptionsTo("ohlcv-1s").Single(), "symbols=11,12|");
        }

        [TestMethod]
        public async Task SubscribingCanceled_IsTakenOffOnceItsContractIsKnown()
        {
            await using StreamHarness harness = new StreamHarness(new QuoteStreamOptions { IncludeTotals = false });
            QuoteGateway main = harness.AddGateway();
            main.HoldsAnswers = true;
            await harness.Source.ConnectAsync(Datasets.GlbxMdp3);
            using CancellationTokenSource cancellation = new CancellationTokenSource();
            Task subscribing = harness.Source.SubscribeQuotesAsync("ES.v.0", cancellation.Token);
            await harness.UntilAsync(() => main.SubscriptionsTo("bbo-1s").Count == 1);
            cancellation.Cancel();
            await Assert.ThrowsExceptionAsync<TaskCanceledException>(() => subscribing);
            Assert.AreEqual(0, main.Unsubscriptions.Count);

            main.SendHeldAnswers();
            await harness.UntilAsync(() => main.Unsubscriptions.Count == 1);
            await harness.AssertNoQuoteAsync();
            await harness.Source.SubscribeQuotesAsync("ES.v.0");
            Assert.AreEqual("ES.v.0", (await harness.NextAsync()).RequestedSymbol);
        }

        [TestMethod]
        public async Task UnsubscribeWhileAnotherIsUnresolved_WaitsForIt()
        {
            await using StreamHarness harness = new StreamHarness(new QuoteStreamOptions { IncludeTotals = false });
            QuoteGateway main = harness.AddGateway();
            await harness.StartAsync("ESH7");
            await harness.NextAsync();
            main.HoldsAnswers = true;
            Task subscribing = harness.Source.SubscribeQuotesAsync("ES.v.0");

            // it may be the same contract, whose records would end
            Task unsubscribing = harness.Source.UnsubscribeQuotesAsync("ESH7");
            await harness.AssertNoQuoteAsync();
            Assert.IsFalse(unsubscribing.IsCompleted);
            main.SendHeldAnswers();
            await subscribing;
            await unsubscribing;
            Assert.AreEqual("ES.v.0", (await harness.NextAsync()).RequestedSymbol);
            Assert.AreEqual(0, main.Unsubscriptions.Count);
        }

        [TestMethod]
        public async Task UnknownSymbol_ThrowsAtOnce_AndTheOthersGoOn()
        {
            await using StreamHarness harness = new StreamHarness(new QuoteStreamOptions { MaxQueuedQuotesPerSymbol = null });
            harness.AddGateway();
            QuoteGateway replay = harness.AddGateway();
            await harness.Source.ConnectAsync(Datasets.GlbxMdp3);

            // both are on their way, and the errors, one for each schema, are not taken for the other's
            Task unknown = harness.Source.SubscribeQuotesAsync("ZZZZ9");
            Task known = harness.Source.SubscribeQuotesAsync("ESH7");
            DatabentoLiveException thrown = await Assert.ThrowsExceptionAsync<DatabentoLiveException>(() => unknown);
            await known;
            Assert.AreEqual(LiveFailureReason.SymbolNotResolved, thrown.Reason);
            Assert.AreEqual("The gateway did not say which contract ZZZZ9 is. Its errors over symbols meanwhile: unknown: ZZZZ9", thrown.Message);
            Assert.AreEqual("ESH7", (await harness.NextAsync()).RequestedSymbol);
            replay.Send(Bar(Esh7, -60, 100, 105, 95, 500), EndOfInterval("ohlcv-1s", 2));
            Assert.AreEqual(500, (await harness.NextAsync()).Volume);
            Assert.AreEqual(LiveConnectionStatus.Connected, harness.Source.ConnectionStatus);
            Assert.AreEqual(0, harness.Faults.Count);

            // it can be tried again, and is not subscribed
            await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => harness.Source.UnsubscribeQuotesAsync("ZZZZ9"));
            await Assert.ThrowsExceptionAsync<DatabentoLiveException>(() => harness.Source.SubscribeQuotesAsync("ZZZZ9"));
        }

        [TestMethod]
        public async Task ARequestWithoutAnAnswer_IsGivenUp_AndTheNextOneTaken()
        {
            await using StreamHarness harness = new StreamHarness(new QuoteStreamOptions());
            harness.Source.Loop.AnswerTimeout = TimeSpan.FromMilliseconds(200);
            QuoteGateway main = harness.AddGateway();
            harness.AddGateway();
            main.UnansweredSchema = "bbo-1s";
            await harness.Source.ConnectAsync(Datasets.GlbxMdp3);
            DatabentoLiveException thrown = await Assert.ThrowsExceptionAsync<DatabentoLiveException>(() => harness.Source.SubscribeQuotesAsync("ESH7"));
            Assert.AreEqual("The gateway did not say which contract ESH7 is.", thrown.Message);

            main.UnansweredSchema = null;
            await harness.Source.SubscribeQuotesAsync("ESH7");
            Assert.AreEqual("ESH7", (await harness.NextAsync()).RequestedSymbol);
        }

        [TestMethod]
        public async Task ConnectionBreaksBetweenTheRequests_SubscribingAgainSaysSo()
        {
            await using StreamHarness harness = new StreamHarness(new QuoteStreamOptions());
            QuoteGateway main = harness.AddGateway();
            main.BreaksAfterARequest = true;
            await harness.Source.ConnectAsync(Datasets.GlbxMdp3);
            await Assert.ThrowsExceptionAsync<DatabentoLiveException>(() => harness.Source.SubscribeQuotesAsync("ESH7"));
            Assert.AreEqual(1, main.SubscriptionsTo("ohlcv-1s").Count);
            await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => harness.Source.SubscribeQuotesAsync("ESH7"));
        }

        [TestMethod]
        public async Task ContractGoneAfterAReconnect_Raises_AndTheOthersGoOn()
        {
            await using StreamHarness harness = new StreamHarness(new QuoteStreamOptions { IncludeTotals = false }, autoReconnect: true);
            QuoteGateway first = harness.AddGateway();
            QuoteGateway second = harness.AddGateway();
            second.UnknownSymbols.Add("11");
            await harness.StartAsync("ES.v.0");
            await harness.Source.SubscribeQuotesAsync("NQH7");
            await harness.NextAsync();
            await harness.NextAsync();
            first.End();

            Assert.AreEqual("NQH7", (await harness.NextAsync()).RequestedSymbol);
            await harness.UntilAsync(() => harness.Faults.Count > 0);
            QuoteSubscriptionFaultedEventArgs fault = harness.Faults.Single();
            Assert.AreEqual("ES.v.0", fault.RequestedSymbol);
            Assert.AreEqual(QuoteSubscriptionFault.SymbolNotResolved, fault.Fault);

            // it can be subscribed again, to the contract it is now
            second.UnknownSymbols.Clear();
            await harness.Source.SubscribeQuotesAsync("ES.v.0");
            Assert.AreEqual("ES.v.0", (await harness.NextAsync()).RequestedSymbol);
        }

        [TestMethod]
        public async Task ContractUnknownToTheReplay_HasNoTotals_AndTheOthersDo()
        {
            await using StreamHarness harness = new StreamHarness(new QuoteStreamOptions());
            harness.Source.Loop.ReplayWait = TimeSpan.FromMilliseconds(300);
            harness.AddGateway();
            QuoteGateway replay = harness.AddGateway();
            replay.UnknownSymbols.Add("11");
            await harness.StartAsync("ESH7");
            await harness.Source.SubscribeQuotesAsync("NQH7");
            await harness.NextAsync();
            await harness.NextAsync();
            replay.Send(Bar(Nqh7, -60, 200, 205, 195, 70), EndOfInterval("ohlcv-1s", 2));

            Quote[] quotes = { await harness.NextAsync(), await harness.NextAsync() };
            Assert.AreEqual(QuoteTotalsStatus.Unavailable, quotes.Single(quote => quote.Symbol == "ESH7").TotalsStatus);
            Assert.AreEqual(70, quotes.Single(quote => quote.Symbol == "NQH7").Volume);
            QuoteSubscriptionFaultedEventArgs fault = harness.Faults.Single();
            Assert.AreEqual("ESH7", fault.RequestedSymbol);
            Assert.AreEqual(QuoteSubscriptionFault.TotalsUnavailable, fault.Fault);
            Assert.AreEqual("The gateway did not say which contract 11 is. Its errors over symbols meanwhile: unknown: 11", fault.Message);
        }

        [DataTestMethod]
        [DataRow("ES.FUT")]
        [DataRow("ES.OPT")]
        [DataRow("ALL_SYMBOLS")]
        [DataRow("ESH7,NQH7")]
        [DataRow("ES|x=1")]
        public async Task Subscribe_NotOneContract_Throws(string symbol)
        {
            await using StreamHarness harness = new StreamHarness(new QuoteStreamOptions());
            harness.AddGateway();
            await harness.Source.ConnectAsync(Datasets.GlbxMdp3);
            await Assert.ThrowsExceptionAsync<ArgumentException>(() => harness.Source.SubscribeQuotesAsync(symbol));
        }

        [TestMethod]
        public async Task Subscribe_TwiceInAnyCase_Throws()
        {
            await using StreamHarness harness = new StreamHarness(new QuoteStreamOptions());
            QuoteGateway main = harness.AddGateway();
            await harness.StartAsync("ES.V.0");
            await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => harness.Source.SubscribeQuotesAsync("ES.v.0"));
            StringAssert.Contains(main.SubscriptionsTo("bbo-1s").Single(), "symbols=ES.v.0|");
        }

        // =====================================================================
        // Replays that fail
        // =====================================================================

        [TestMethod]
        public async Task ReplayDrops_IsTriedAgainFromTheStart()
        {
            await using StreamHarness harness = new StreamHarness(new QuoteStreamOptions());
            harness.AddGateway();
            QuoteGateway droppedReplay = harness.AddGateway();
            QuoteGateway secondReplay = harness.AddGateway();
            await harness.StartAsync("ESH7");
            await harness.NextAsync();
            droppedReplay.Send(Bar(Esh7, -60, 100, 105, 95, 500));
            droppedReplay.End();

            secondReplay.Send(Bar(Esh7, -60, 100, 105, 95, 500), EndOfInterval("ohlcv-1s", 2));
            Assert.AreEqual(500, (await harness.NextAsync()).Volume);
            Assert.AreEqual(1, harness.Delays.Count);
            Assert.AreEqual(0, harness.Faults.Count);
        }

        [TestMethod]
        public async Task ReplayRefused_NoTotalsUntilTheNextReset()
        {
            await using StreamHarness harness = new StreamHarness(new QuoteStreamOptions { WaitForTotals = true });
            QuoteGateway main = harness.AddGateway();
            QuoteGateway replay = harness.AddGateway();
            await harness.StartAsync("ESH7");
            replay.Send(LiveStreamBuilder.Error(3, "Invalid start time.", LiveErrorCode.InvalidSubscription, isLast: true));
            replay.End();

            Quote quote = await harness.NextAsync();
            Assert.AreEqual(QuoteTotalsStatus.Unavailable, quote.TotalsStatus);
            Assert.IsNull(quote.Volume);
            Assert.IsNull(quote.VolumeSince);
            QuoteSubscriptionFaultedEventArgs fault = harness.Faults.Single();
            Assert.AreEqual(QuoteSubscriptionFault.TotalsUnavailable, fault.Fault);
            Assert.IsNotNull(fault.Failure);
            Assert.AreEqual(0, harness.Delays.Count);

            double reset = 8.5 * 3600;
            main.Send(Bar(Esh7, reset, 103, 104, 103, 5), Bbo(Esh7, reset + 1, 101, 3, 102, 4, 103, 5));
            AssertTotals(await harness.NextAsync(), 103, 104, 103, 5);
        }

        [TestMethod]
        public async Task ReplayAttemptsRunOut_ToldOnce()
        {
            await using StreamHarness harness = new StreamHarness(new QuoteStreamOptions(), maxReconnectAttempts: 1);
            harness.AddGateway();
            harness.AddUnreachable();
            harness.AddUnreachable();
            await harness.StartAsync("ESH7");
            await harness.NextAsync();

            Assert.AreEqual(QuoteTotalsStatus.Unavailable, (await harness.NextAsync()).TotalsStatus);
            Assert.AreEqual(QuoteSubscriptionFault.TotalsUnavailable, harness.Faults.Single().Fault);
            Assert.AreEqual(1, harness.Delays.Count);
        }

        [TestMethod]
        public async Task ReplayRefused_AResetBeforeTheCut_DoesNotCompleteTheTotals()
        {
            // the reset is 1 second in and the cut 2, so the live updates of the second between them were left to the replay
            DailyReset[] resets = { new DailyReset(new TimeOnly(14, 30, 1)) };
            await using StreamHarness harness = new StreamHarness(new QuoteStreamOptions { TotalsResets = new TotalsResets("UTC", resets, resets) });
            QuoteGateway main = harness.AddGateway();
            QuoteGateway replay = harness.AddGateway();
            await harness.StartAsync("ESH7");
            await harness.NextAsync();
            main.Send(Bar(Esh7, 1, 90, 90, 90, 20));
            replay.Send(LiveStreamBuilder.Error(3, "Invalid start time.", LiveErrorCode.InvalidSubscription, isLast: true));
            replay.End();
            await harness.NextAsync();

            main.Send(Bar(Esh7, 2, 101, 102, 101, 30), Bbo(Esh7, 3, 101, 3, 102, 4, 101, 2));
            Quote quote = await harness.NextAsync();
            Assert.AreEqual(QuoteTotalsStatus.Unavailable, quote.TotalsStatus);
            Assert.IsNull(quote.Volume);
        }

        [TestMethod]
        public async Task ReplayRefused_TheTotalsAreCompleteOnlyOnceBothKindsWereReset()
        {
            // the prices are reset 10 seconds in, and the volume 20
            TotalsResets resets = new TotalsResets("UTC", new[] { new DailyReset(new TimeOnly(14, 30, 10)) }, new[] { new DailyReset(new TimeOnly(14, 30, 20)) });
            await using StreamHarness harness = new StreamHarness(new QuoteStreamOptions { TotalsResets = resets });
            QuoteGateway main = harness.AddGateway();
            QuoteGateway replay = harness.AddGateway();
            await harness.StartAsync("ESH7");
            await harness.NextAsync();
            replay.Send(LiveStreamBuilder.Error(3, "Invalid start time.", LiveErrorCode.InvalidSubscription, isLast: true));
            replay.End();
            await harness.NextAsync();

            main.Send(Bar(Esh7, 10, 101, 102, 101, 30), Bbo(Esh7, 11, 101, 3, 102, 4, 101, 2), Bar(Esh7, 20, 101, 103, 101, 5), Bbo(Esh7, 21, 101, 3, 102, 4, 101, 2));
            Quote afterFirst = await harness.NextAsync();
            Assert.AreEqual(QuoteTotalsStatus.Unavailable, afterFirst.TotalsStatus);
            Assert.IsNull(afterFirst.High);
            AssertTotals(await harness.NextAsync(), 101, 103, 101, 5);
        }

        [TestMethod]
        public async Task SubscribedAgainDuringASharedReplay_DoesNotTakeItsTotals()
        {
            await using StreamHarness harness = new StreamHarness(new QuoteStreamOptions());
            harness.Source.Loop.ReplayWait = TimeSpan.FromMilliseconds(200);
            harness.AddGateway();
            QuoteGateway sharedReplay = harness.AddGateway();
            QuoteGateway secondReplay = harness.AddGateway();
            await harness.StartAsync("ESH7");
            await harness.Source.SubscribeQuotesAsync("NQH7");
            await harness.UntilAsync(() => sharedReplay.SubscriptionsTo("ohlcv-1s").Count == 1);
            await harness.Source.UnsubscribeQuotesAsync("ESH7");
            await harness.Source.SubscribeQuotesAsync("ESH7");
            await harness.NextAsync();
            await harness.NextAsync();

            sharedReplay.Send(Bar(Esh7, -60, 100, 105, 95, 500), Bar(Nqh7, -60, 200, 205, 195, 70), EndOfInterval("ohlcv-1s", 2));
            Quote first = await harness.NextAsync();
            Assert.AreEqual("NQH7", first.Symbol);
            Assert.AreEqual(70, first.Volume);
            secondReplay.Send(Bar(Esh7, -60, 100, 105, 95, 600), EndOfInterval("ohlcv-1s", 2));
            Quote second = await harness.NextAsync();
            Assert.AreEqual("ESH7", second.Symbol);
            Assert.AreEqual(600, second.Volume);
        }

        [TestMethod]
        public async Task ResetsRunOut_SubscribingAndTheReadThrow()
        {
            RunningOutResets resets = new RunningOutResets();
            await using StreamHarness harness = new StreamHarness(new QuoteStreamOptions { TotalsResets = resets }, autoReconnect: true);
            harness.AddGateway();
            await harness.Source.ConnectAsync(Datasets.GlbxMdp3);
            resets.HasRunOut = true;
            await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => harness.Source.SubscribeQuotesAsync("ESH7"));
            await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => harness.NextAsync());
            Assert.AreEqual(LiveConnectionStatus.Disconnected, harness.StatusChanges.Last().Status);
            Assert.AreEqual(2, harness.StatusChanges.Count);
        }

        [TestMethod]
        public async Task UnsubscribedDuringAReplay_ClosesIt()
        {
            await using StreamHarness harness = new StreamHarness(new QuoteStreamOptions());
            harness.AddGateway();
            QuoteGateway replay = harness.AddGateway();
            await harness.StartAsync("ESH7");
            await harness.NextAsync();
            await harness.AssertNoQuoteAsync();
            await harness.UntilAsync(() => replay.SubscriptionsTo("ohlcv-1s").Count == 1);

            await harness.Source.UnsubscribeQuotesAsync("ESH7");
            await harness.UntilAsync(() => replay.Stream.IsDisposed);
            await harness.AssertNoQuoteAsync();
            Assert.AreEqual(0, harness.Faults.Count);
        }

        // =====================================================================
        // Connection
        // =====================================================================

        [TestMethod]
        public async Task ConnectionLost_WithoutAutoReconnect_GivesWhatWasRead_ThenRaises_ThenThrows()
        {
            await using StreamHarness harness = new StreamHarness(new QuoteStreamOptions { Granularity = QuoteGranularity.EveryChange, IncludeTotals = false });
            QuoteGateway main = harness.AddGateway();
            await harness.StartAsync("ESH7");
            Assert.AreEqual(LiveConnectionStatus.Connected, harness.StatusChanges.Single().Status);
            await harness.NextAsync();
            main.Send(TopOfBook(Esh7, 3, 'A', 101, 1, 100, 5, 102, 6));
            main.Stream.End();

            Assert.AreEqual(100, (await harness.NextAsync()).Bid);
            DatabentoLiveException thrown = await Assert.ThrowsExceptionAsync<DatabentoLiveException>(() => harness.NextAsync());
            LiveConnectionStatusChangedEventArgs lost = harness.StatusChanges.Last();
            Assert.AreEqual(2, harness.StatusChanges.Count);
            Assert.AreEqual(LiveConnectionStatus.Disconnected, lost.Status);
            Assert.IsFalse(lost.IsReconnecting);
            Assert.AreSame(thrown, lost.Failure);
            Assert.AreEqual(T0, lost.LastHeardAt);
            Assert.AreEqual(LiveConnectionStatus.Disconnected, harness.Source.ConnectionStatus);
            await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => harness.Source.SubscribeQuotesAsync("NQH7"));

            // by hand, to the contract it was, once the gateway can be reached
            harness.AddUnreachable();
            await Assert.ThrowsExceptionAsync<DatabentoLiveException>(() => harness.Source.ReconnectAsync());
            QuoteGateway second = harness.AddGateway();
            await harness.StopReadingAsync();
            await harness.Source.ReconnectAsync();
            Assert.AreEqual(LiveConnectionStatus.Connected, harness.StatusChanges.Last().Status);
            Quote again = await harness.NextAsync();
            Assert.AreEqual("ESH7", again.RequestedSymbol);
            Assert.IsFalse(again.HasQuote);
            StringAssert.Contains(second.SubscriptionsTo("mbp-1").Single(), "stype_in=instrument_id|");
        }

        [TestMethod]
        public async Task AutoReconnect_KeepsTheContract_AndWorksTheTotalsOutAnew()
        {
            await using StreamHarness harness = new StreamHarness(new QuoteStreamOptions(), autoReconnect: true);
            QuoteGateway first = harness.AddGateway();
            QuoteGateway firstReplay = harness.AddGateway();
            harness.AddUnreachable();
            QuoteGateway second = harness.AddGateway();
            QuoteGateway secondReplay = harness.AddGateway();
            await harness.StartAsync("ES.v.0");
            await harness.NextAsync();
            firstReplay.Send(Bar(Esh7, -60, 100, 105, 95, 500), EndOfInterval("ohlcv-1s", 2));
            await harness.NextAsync();
            first.Stream.End();

            Quote afterReconnect = await harness.NextAsync();
            Assert.AreEqual("ES.v.0", afterReconnect.RequestedSymbol);
            Assert.AreEqual("ESH7", afterReconnect.Symbol);
            Assert.IsFalse(afterReconnect.HasQuote);
            Assert.AreEqual(QuoteTotalsStatus.Pending, afterReconnect.TotalsStatus);
            StringAssert.Contains(second.SubscriptionsTo("bbo-1s").Single(), "stype_in=instrument_id|");
            CollectionAssert.AreEqual(
                new[] { LiveConnectionStatus.Connected, LiveConnectionStatus.Disconnected, LiveConnectionStatus.Connected },
                harness.StatusChanges.Select(change => change.Status).ToArray());
            Assert.AreEqual(2, harness.Delays.Count);

            secondReplay.Send(Bar(Esh7, -60, 100, 105, 95, 650), EndOfInterval("ohlcv-1s", 2));
            Assert.AreEqual(650, (await harness.NextAsync()).Volume);

            // the new session's client knows the contract by its ID
            await harness.Source.UnsubscribeQuotesAsync("ES.v.0");
            Assert.AreEqual(2, second.Unsubscriptions.Count);
        }

        [TestMethod]
        public async Task AutoReconnect_DuringAReplay_StartsAnother()
        {
            await using StreamHarness harness = new StreamHarness(new QuoteStreamOptions(), autoReconnect: true);
            QuoteGateway first = harness.AddGateway();
            QuoteGateway abandonedReplay = harness.AddGateway();
            await harness.StartAsync("ESH7");
            await harness.NextAsync();
            Task<Quote> next = harness.NextAsync();
            await harness.UntilAsync(() => abandonedReplay.SubscriptionsTo("ohlcv-1s").Count == 1);
            harness.AddGateway();
            QuoteGateway secondReplay = harness.AddGateway();
            first.Stream.End();

            Assert.AreEqual(QuoteTotalsStatus.Pending, (await next).TotalsStatus);
            await harness.UntilAsync(() => abandonedReplay.Stream.IsDisposed);
            secondReplay.Send(Bar(Esh7, -60, 100, 105, 95, 650), EndOfInterval("ohlcv-1s", 2));
            Assert.AreEqual(650, (await harness.NextAsync()).Volume);
            Assert.AreEqual(0, harness.Faults.Count);
        }

        [TestMethod]
        public async Task AutoReconnect_AttemptsRunOut_ThrowsTheLastFailure()
        {
            await using StreamHarness harness = new StreamHarness(new QuoteStreamOptions { IncludeTotals = false }, autoReconnect: true, maxReconnectAttempts: 2);
            QuoteGateway main = harness.AddGateway();
            harness.AddUnreachable();
            harness.AddUnreachable();
            await harness.StartAsync("ESH7");
            await harness.NextAsync();
            main.Stream.End();

            await Assert.ThrowsExceptionAsync<DatabentoLiveException>(() => harness.NextAsync());
            Assert.AreEqual(2, harness.Delays.Count);

            // told of as lost, and again as given up
            CollectionAssert.AreEqual(new[] { false, true, false }, harness.StatusChanges.Select(change => change.IsReconnecting).ToArray());
            Assert.AreEqual(LiveConnectionStatus.Disconnected, harness.StatusChanges.Last().Status);
            await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => harness.Source.SubscribeQuotesAsync("NQH7"));
        }

        [TestMethod]
        public async Task SubscribedFromTheDisconnectedEvent_GoesToTheNewSession()
        {
            await using StreamHarness harness = new StreamHarness(new QuoteStreamOptions { IncludeTotals = false }, autoReconnect: true);
            QuoteGateway first = harness.AddGateway();
            QuoteGateway second = harness.AddGateway();
            await harness.StartAsync("ESH7");
            await harness.NextAsync();
            harness.Source.ConnectionStatusChanged += (sender, eventArgs) =>
            {
                if(eventArgs.Status == LiveConnectionStatus.Disconnected)
                {
                    _ = harness.Source.SubscribeQuotesAsync("NQH7");
                }
            };
            first.Stream.End();

            CollectionAssert.AreEquivalent(new[] { "ESH7", "NQH7" }, new[] { (await harness.NextAsync()).RequestedSymbol, (await harness.NextAsync()).RequestedSymbol });
            Assert.AreEqual(2, second.SubscriptionsTo("bbo-1s").Count);
        }

        [TestMethod]
        public async Task AHandlerThatThrows_EndsNothing_AndTheNextOneIsCalled()
        {
            await using StreamHarness harness = new StreamHarness(new QuoteStreamOptions { IncludeTotals = false }, autoReconnect: true);
            QuoteGateway first = harness.AddGateway();
            harness.AddGateway();
            int callCount = 0;
            harness.Source.ConnectionStatusChanged += (sender, eventArgs) => throw new NotSupportedException("handler");
            harness.Source.ConnectionStatusChanged += (sender, eventArgs) => Interlocked.Increment(ref callCount);
            await harness.StartAsync("ESH7");
            await harness.NextAsync();
            first.End();

            Assert.AreEqual("ESH7", (await harness.NextAsync()).RequestedSymbol);
            Assert.AreEqual(3, Volatile.Read(ref callCount));
        }

        [DataTestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public async Task ConnectionLost_BeforeASubscriptionIsAnswered(bool autoReconnect)
        {
            await using StreamHarness harness = new StreamHarness(new QuoteStreamOptions { IncludeTotals = false }, autoReconnect);
            QuoteGateway first = harness.AddGateway();
            QuoteGateway second = harness.AddGateway();
            await harness.StartAsync("ESH7");
            await harness.NextAsync();
            first.HoldsAnswers = true;
            Task subscribing = harness.Source.SubscribeQuotesAsync("ES.v.0");
            await harness.UntilAsync(() => first.SubscriptionsTo("bbo-1s").Count == 2);
            first.End();
            if(!autoReconnect)
            {
                await Assert.ThrowsExceptionAsync<DatabentoLiveException>(() => subscribing);
                return;
            }

            // it goes to the new session, after the contracts from before
            await subscribing;
            CollectionAssert.AreEqual(new[] { "ESH7", "ES.v.0" }, new[] { (await harness.NextAsync()).RequestedSymbol, (await harness.NextAsync()).RequestedSymbol });
            StringAssert.Contains(second.SubscriptionsTo("bbo-1s")[0], "stype_in=instrument_id|");
            StringAssert.Contains(second.SubscriptionsTo("bbo-1s")[1], "symbols=ES.v.0|");
        }

        [DataTestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public async Task ConnectionLostTwice_BeforeASubscriptionIsAnswered(bool hasThirdGateway)
        {
            await using StreamHarness harness = new StreamHarness(new QuoteStreamOptions { IncludeTotals = false }, autoReconnect: true, maxReconnectAttempts: 2);
            QuoteGateway first = harness.AddGateway();
            QuoteGateway second = harness.AddGateway();
            await harness.StartAsync("ESH7");
            first.HoldsAnswers = true;
            second.HoldsAnswers = true;
            Task subscribing = harness.Source.SubscribeQuotesAsync("NQH7");
            await harness.UntilAsync(() => first.SubscriptionsTo("bbo-1s").Count == 2);
            if(hasThirdGateway)
            {
                harness.AddGateway();
            }
            else
            {
                harness.AddUnreachable();
            }

            // the second session is lost before the contracts from before are answered, with the subscription still waiting for its turn
            second.End();
            first.End();
            if(hasThirdGateway)
            {
                await subscribing.WaitAsync(TimeSpan.FromSeconds(5));
            }
            else
            {
                await Assert.ThrowsExceptionAsync<DatabentoLiveException>(() => subscribing.WaitAsync(TimeSpan.FromSeconds(5)));
            }
        }

        [DataTestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public async Task FirstWriteOfASessionFails_IsALostConnection(bool autoReconnect)
        {
            await using StreamHarness harness = new StreamHarness(new QuoteStreamOptions { IncludeTotals = false }, autoReconnect);
            QuoteGateway first = harness.AddGateway();
            first.BreaksOnStart = true;
            harness.AddGateway();

            // both at once, so the symbol is sent before anything was read
            Task connecting = harness.Source.ConnectAsync(Datasets.GlbxMdp3);
            Task subscribing = harness.Source.SubscribeQuotesAsync("ESH7");
            await connecting;
            if(autoReconnect)
            {
                await subscribing;
                Assert.AreEqual("ESH7", (await harness.NextAsync()).RequestedSymbol);
            }
            else
            {
                await Assert.ThrowsExceptionAsync<DatabentoLiveException>(() => subscribing);
            }
        }

        [TestMethod]
        public async Task NoAnswersAfterAReconnect_KeepsTheSymbols_AndTriesAnotherSession()
        {
            await using StreamHarness harness = new StreamHarness(new QuoteStreamOptions { IncludeTotals = false }, autoReconnect: true);
            harness.Source.Loop.AnswerTimeout = TimeSpan.FromMilliseconds(200);
            QuoteGateway first = harness.AddGateway();
            harness.AddGateway().HoldsAnswers = true;
            harness.AddGateway();
            await harness.StartAsync("ESH7");
            await harness.NextAsync();
            first.End();

            Assert.AreEqual("ESH7", (await harness.NextAsync()).RequestedSymbol);
            Assert.AreEqual(3, harness.Connections);
            Assert.AreEqual(0, harness.Faults.Count);
        }

        [TestMethod]
        public async Task Disposed_WhileReconnecting_EndsTheSubscriptionThatWaits()
        {
            StreamHarness harness = new StreamHarness(new QuoteStreamOptions { IncludeTotals = false }, autoReconnect: true);
            QuoteGateway first = harness.AddGateway();
            await harness.StartAsync("ESH7");
            harness.Source.Loop.DelayAsync = (time, cancellationToken) => Task.Delay(Timeout.Infinite, cancellationToken);
            first.End();
            await harness.UntilAsync(() => harness.StatusChanges.Count == 2);
            Task subscribing = harness.Source.SubscribeQuotesAsync("NQH7");
            harness.Source.Dispose();
            await Assert.ThrowsExceptionAsync<ObjectDisposedException>(() => subscribing.WaitAsync(TimeSpan.FromSeconds(5)));
            Assert.AreEqual(2, harness.StatusChanges.Count);
        }

        [TestMethod]
        public async Task Reconnecting_CallsWait_AndReconnectingByHandIsRefused()
        {
            await using StreamHarness harness = new StreamHarness(new QuoteStreamOptions { IncludeTotals = false }, autoReconnect: true);
            QuoteGateway first = harness.AddGateway();
            harness.AddGateway();
            await harness.StartAsync("ESH7");
            await harness.NextAsync();
            TaskCompletionSource delay = new TaskCompletionSource();
            harness.Source.Loop.DelayAsync = (time, cancellationToken) => delay.Task;
            first.End();
            await harness.UntilAsync(() => harness.StatusChanges.Count == 2);

            Assert.IsTrue(harness.StatusChanges.Last().IsReconnecting);
            await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => harness.Source.ReconnectAsync());
            Task subscribing = harness.Source.SubscribeQuotesAsync("NQH7");
            using(CancellationTokenSource cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(50)))
            {
                await Assert.ThrowsExceptionAsync<TaskCanceledException>(() => harness.Source.SubscribeQuotesAsync("ES.v.0", cancellation.Token));
            }

            Assert.IsFalse(subscribing.IsCompleted);
            delay.SetResult();
            await subscribing;
            CollectionAssert.AreEqual(new[] { "ESH7", "NQH7" }, new[] { (await harness.NextAsync()).RequestedSymbol, (await harness.NextAsync()).RequestedSymbol });
            await harness.AssertNoQuoteAsync();
        }

        [TestMethod]
        public async Task SubscribedOnALostConnection_BeforeItIsNoticed_GoesToTheNewSession()
        {
            await using StreamHarness harness = new StreamHarness(new QuoteStreamOptions { IncludeTotals = false }, autoReconnect: true);
            QuoteGateway first = harness.AddGateway();
            harness.AddGateway();
            await harness.StartAsync("ESH7");
            await harness.NextAsync();
            first.Stream.FailWrites = true;

            await harness.Source.SubscribeQuotesAsync("NQH7");
            CollectionAssert.AreEquivalent(new[] { "ESH7", "NQH7" }, new[] { (await harness.NextAsync()).RequestedSymbol, (await harness.NextAsync()).RequestedSymbol });
            Assert.AreEqual(2, harness.Connections);
        }

        [TestMethod]
        public async Task ReadingCanceled_TheSessionGoesOn_AndTheQuotesWait()
        {
            await using StreamHarness harness = new StreamHarness(new QuoteStreamOptions { IncludeTotals = false });
            QuoteGateway main = harness.AddGateway();
            await harness.Source.ConnectAsync(Datasets.GlbxMdp3);
            using(CancellationTokenSource cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(50)))
            {
                await Assert.ThrowsExceptionAsync<TaskCanceledException>(async () =>
                {
                    await foreach(Quote quote in harness.Source.ReadQuotesAsync(cancellation.Token))
                    {
                        Assert.Fail("a quote");
                    }
                });
            }

            Assert.AreEqual(LiveConnectionStatus.Connected, harness.Source.ConnectionStatus);
            await harness.Source.SubscribeQuotesAsync("ESH7");
            main.Send(Bbo(Esh7, 3, 101, 3, 102, 4, 101, 2));
            Assert.IsFalse((await harness.NextAsync()).HasQuote);
            Assert.AreEqual(101, (await harness.NextAsync()).Bid);
        }

        [TestMethod]
        public async Task ReadingStopped_GoesOnWhereItWas()
        {
            await using StreamHarness harness = new StreamHarness(new QuoteStreamOptions { IncludeTotals = false });
            QuoteGateway main = harness.AddGateway();
            await harness.StartAsync("ESH7");
            await harness.NextAsync();
            Assert.ThrowsException<InvalidOperationException>(() => harness.Source.ReadQuotesAsync());
            await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => harness.Source.ReconnectAsync());

            await harness.StopReadingAsync();
            main.Send(Bbo(Esh7, 3, 101, 3, 102, 4, 101, 2));
            Assert.AreEqual(101, (await harness.NextAsync()).Bid);
            Assert.AreEqual(1, harness.StatusChanges.Count);
        }

        [TestMethod]
        public async Task Disposed_EndsTheReadAndTheReplay()
        {
            StreamHarness harness = new StreamHarness(new QuoteStreamOptions(), autoReconnect: true);
            QuoteGateway main = harness.AddGateway();
            QuoteGateway replay = harness.AddGateway();
            await harness.StartAsync("ESH7");
            await harness.NextAsync();
            Task<Quote> next = harness.NextAsync();
            await harness.UntilAsync(() => replay.SubscriptionsTo("ohlcv-1s").Count == 1);

            harness.Source.Dispose();
            await Assert.ThrowsExceptionAsync<ObjectDisposedException>(() => next);
            await harness.UntilAsync(() => main.Stream.IsDisposed && replay.Stream.IsDisposed);
            Assert.AreEqual(1, harness.StatusChanges.Count);
            await Assert.ThrowsExceptionAsync<ObjectDisposedException>(() => harness.Source.SubscribeQuotesAsync("NQH7"));
        }

        [TestMethod]
        public async Task Connect_RefusesWhatItCannotServe()
        {
            await using StreamHarness harness = new StreamHarness(new QuoteStreamOptions());
            await Assert.ThrowsExceptionAsync<ArgumentException>(() => harness.Source.ConnectAsync(Datasets.OpraPillar));
            await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => harness.Source.SubscribeQuotesAsync("ESH7"));
            await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => harness.Source.ReconnectAsync());

            // a failed connection can be tried again, a made one not
            harness.AddUnreachable();
            await Assert.ThrowsExceptionAsync<DatabentoLiveException>(() => harness.Source.ConnectAsync(Datasets.GlbxMdp3));
            harness.AddGateway();
            await harness.Source.ConnectAsync(Datasets.GlbxMdp3);
            await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => harness.Source.ConnectAsync(Datasets.GlbxMdp3));
        }

        [TestMethod]
        public async Task Connect_ResetsWithoutALastOne_Throws()
        {
            await using StreamHarness harness = new StreamHarness(new QuoteStreamOptions { TotalsResets = new NoResets() });
            await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => harness.Source.ConnectAsync(Datasets.GlbxMdp3));
            Assert.AreEqual(0, harness.Connections);
        }

        [TestMethod]
        public async Task Disposed_EndsTheCallsThatWait()
        {
            StreamHarness harness = new StreamHarness(new QuoteStreamOptions());
            QuoteGateway main = harness.AddGateway();
            main.HoldsAnswers = true;
            await harness.Source.ConnectAsync(Datasets.GlbxMdp3);
            Task sent = harness.Source.SubscribeQuotesAsync("ESH7");
            Task waiting = harness.Source.SubscribeQuotesAsync("NQH7");
            await harness.UntilAsync(() => main.SubscriptionsTo("bbo-1s").Count == 1);
            harness.Source.Dispose();
            await Assert.ThrowsExceptionAsync<ObjectDisposedException>(() => sent);
            await Assert.ThrowsExceptionAsync<ObjectDisposedException>(() => waiting);
        }

        // =====================================================================
        // Quote heartbeats
        // =====================================================================

        [TestMethod]
        public async Task QuoteHeartbeats_OfASecond_FillTheSecondsWithoutAQuote()
        {
            await using StreamHarness harness = new StreamHarness(new QuoteStreamOptions { IncludeTotals = false, QuoteHeartbeatInterval = OneSecond });
            QuoteGateway main = harness.AddGateway();
            await harness.StartAsync("ESH7");
            await harness.NextAsync();
            await harness.Source.SubscribeQuotesAsync("NQH7");
            await harness.NextAsync();

            // the end of second 5 is the first to say that ES had none in second 4, in which NQ had its first
            main.Send(Bbo(Esh7, 3, 101, 3, 102, 4, 101, 2), EndOfInterval("bbo-1s", 3), Bbo(Nqh7, 4, 201, 5, 202, 6, 201, 7), EndOfInterval("bbo-1s", 4));
            main.Send(EndOfInterval("bbo-1s", 5), EndOfInterval("bbo-1s", 6));
            await AssertNextAsync(harness, "ESH7", 3, 101);
            await AssertNextAsync(harness, "NQH7", 4, 201);
            Quote heartbeat = await AssertNextAsync(harness, "ESH7", 4, 101, isHeartbeat: true);
            AssertBook(heartbeat, 101, 3, 102, 4, 101, 2);
            Quote[] quietSecond = { await harness.NextAsync(), await harness.NextAsync() };
            CollectionAssert.AreEquivalent(new[] { "ESH7", "NQH7" }, quietSecond.Select(quote => quote.Symbol).ToArray());
            Assert.IsTrue(quietSecond.All(quote => quote.IsHeartbeat && quote.Time == T0.AddSeconds(5)));
            await harness.AssertNoQuoteAsync();
        }

        [TestMethod]
        public async Task QuoteHeartbeats_ComeOnceAnInterval_AfterTheLastQuoteOrHeartbeat()
        {
            await using StreamHarness harness = new StreamHarness(new QuoteStreamOptions { IncludeTotals = false, QuoteHeartbeatInterval = TimeSpan.FromSeconds(5) });
            QuoteGateway main = harness.AddGateway();
            await harness.StartAsync("ESH7");
            await harness.NextAsync();

            // the quote of second 12 comes before a heartbeat is due again, and puts it off
            main.Send(Bbo(Esh7, 3, 101, 3, 102, 4, 101, 2));
            for(int second = 3; second <= 11; ++second)
            {
                main.Send(EndOfInterval("bbo-1s", second));
            }

            main.Send(Bbo(Esh7, 12, 103, 3, 104, 4, 103, 2));
            for(int second = 12; second <= 23; ++second)
            {
                main.Send(EndOfInterval("bbo-1s", second));
            }

            await AssertNextAsync(harness, "ESH7", 3, 101);
            await AssertNextAsync(harness, "ESH7", 8, 101, isHeartbeat: true);
            await AssertNextAsync(harness, "ESH7", 12, 103);
            await AssertNextAsync(harness, "ESH7", 17, 103, isHeartbeat: true);
            await AssertNextAsync(harness, "ESH7", 22, 103, isHeartbeat: true);
            await harness.AssertNoQuoteAsync();
        }

        [TestMethod]
        public async Task QuoteHeartbeats_NewQuoteComesBeforeTheEndThatWouldGiveOne_GiveNone()
        {
            await using StreamHarness harness = new StreamHarness(new QuoteStreamOptions { IncludeTotals = false, QuoteHeartbeatInterval = OneSecond });
            QuoteGateway main = harness.AddGateway();
            await harness.StartAsync("ESH7");
            await harness.NextAsync();

            // second 4 has no quote, which only the end of second 5 tells, and the quote of second 5 is there first
            main.Send(Bbo(Esh7, 3, 101, 3, 102, 4, 101, 2), EndOfInterval("bbo-1s", 3), EndOfInterval("bbo-1s", 4));
            main.Send(Bbo(Esh7, 5, 103, 3, 104, 4, 103, 2), EndOfInterval("bbo-1s", 5));
            await AssertNextAsync(harness, "ESH7", 3, 101);
            await AssertNextAsync(harness, "ESH7", 5, 103);
            await harness.AssertNoQuoteAsync();
        }

        [TestMethod]
        public async Task QuoteHeartbeats_BarsEndBeforeTheQuote_AreOfTheSecondBefore_WithTheTotals()
        {
            await using StreamHarness harness = new StreamHarness(new QuoteStreamOptions { QuoteHeartbeatInterval = OneSecond });
            QuoteGateway main = harness.AddGateway();
            QuoteGateway replay = harness.AddGateway();
            await harness.StartAsync("ESH7");
            await harness.NextAsync();
            replay.Send(Bar(Esh7, -60, 100, 105, 95, 500), EndOfInterval("ohlcv-1s", 2));
            await harness.NextAsync();

            // the bars' end of second 4 comes before its quote, so the one of second 3 is no heartbeat for it
            main.Send(Bbo(Esh7, 3, 101, 3, 102, 4, 101, 2), EndOfInterval("bbo-1s", 3), EndOfInterval("ohlcv-1s", 3));
            main.Send(EndOfInterval("ohlcv-1s", 4), Bbo(Esh7, 4, 101.5, 3, 102, 4, 101, 2), Bar(Esh7, 3, 101, 106, 101, 20), EndOfInterval("bbo-1s", 4));
            await AssertNextAsync(harness, "ESH7", 3, 101);
            AssertTotals(await AssertNextAsync(harness, "ESH7", 4, 101.5), 100, 105, 95, 500);

            // nothing changes in second 5, and the quote of second 6 comes between its two ends
            main.Send(EndOfInterval("ohlcv-1s", 5), EndOfInterval("bbo-1s", 5), EndOfInterval("ohlcv-1s", 6), Bbo(Esh7, 6, 103, 3, 104, 4, 103, 2), EndOfInterval("bbo-1s", 6));
            AssertTotals(await AssertNextAsync(harness, "ESH7", 5, 101.5, isHeartbeat: true), 100, 106, 95, 520);
            await AssertNextAsync(harness, "ESH7", 6, 103);
            await harness.AssertNoQuoteAsync();
        }

        [TestMethod]
        public async Task QuoteHeartbeats_AfterAReconnect_GiveNoQuoteFromBefore()
        {
            await using StreamHarness harness = new StreamHarness(new QuoteStreamOptions { QuoteHeartbeatInterval = OneSecond }, autoReconnect: true);
            QuoteGateway first = harness.AddGateway();
            QuoteGateway abandonedReplay = harness.AddGateway();
            QuoteGateway second = harness.AddGateway();
            harness.AddGateway();
            await harness.StartAsync("ESH7");
            await harness.NextAsync();
            await harness.UntilAsync(() => abandonedReplay.SubscriptionsTo("ohlcv-1s").Count == 1);
            first.Send(Bbo(Esh7, 3, 101, 3, 102, 4, 101, 2));
            await AssertNextAsync(harness, "ESH7", 3, 101);
            first.End();
            Assert.IsFalse((await harness.NextAsync()).HasQuote);

            // the new session has no heartbeat until its first quote
            second.Send(EndOfInterval("ohlcv-1s", 5), EndOfInterval("bbo-1s", 5), EndOfInterval("ohlcv-1s", 6), Bbo(Esh7, 6, 103, 3, 104, 4, 103, 2), EndOfInterval("ohlcv-1s", 8));
            await AssertNextAsync(harness, "ESH7", 6, 103);
            await AssertNextAsync(harness, "ESH7", 7, 103, isHeartbeat: true);
        }

        [TestMethod]
        public async Task QuoteHeartbeats_AtAReset_HaveTheTotalsStartedAnew()
        {
            await using StreamHarness harness = new StreamHarness(new QuoteStreamOptions { QuoteHeartbeatInterval = OneSecond });
            QuoteGateway main = harness.AddGateway();
            QuoteGateway replay = harness.AddGateway();
            await harness.StartAsync("ESH7");
            await harness.NextAsync();
            replay.Send(Bar(Esh7, -60, 100, 105, 95, 500), EndOfInterval("ohlcv-1s", 2));
            await harness.NextAsync();

            // 17:00 in Chicago is 8.5 hours on
            double reset = 8.5 * 3600;
            main.Send(Bbo(Esh7, reset - 1, 101, 3, 102, 4, 101, 2), EndOfInterval("ohlcv-1s", reset), EndOfInterval("bbo-1s", reset), EndOfInterval("ohlcv-1s", reset + 1));
            AssertTotals(await AssertNextAsync(harness, "ESH7", reset - 1, 101), 100, 105, 95, 500);
            Quote atReset = await AssertNextAsync(harness, "ESH7", reset, 101, isHeartbeat: true);
            Assert.AreEqual(0, atReset.Volume);
            Assert.IsNull(atReset.High);
            Assert.AreEqual(T0.AddSeconds(reset), atReset.VolumeSince);
        }

        [TestMethod]
        public async Task QuoteHeartbeats_WithWaitForTotals_WaitForThemToo()
        {
            await using StreamHarness harness = new StreamHarness(new QuoteStreamOptions { QuoteHeartbeatInterval = OneSecond, WaitForTotals = true });
            QuoteGateway main = harness.AddGateway();
            QuoteGateway replay = harness.AddGateway();
            await harness.StartAsync("ESH7");
            main.Send(Bbo(Esh7, 1, 101, 3, 102, 4, 101, 2), EndOfInterval("ohlcv-1s", 3), EndOfInterval("bbo-1s", 3));
            await harness.AssertNoQuoteAsync();

            replay.Send(Bar(Esh7, -60, 100, 105, 95, 500), EndOfInterval("ohlcv-1s", 2));
            AssertTotals(await AssertNextAsync(harness, "ESH7", 2, 101), 100, 105, 95, 500);
        }

        [DataTestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public async Task QuoteHeartbeats_AskTheGatewayToSkipNoRecord(bool hasHeartbeats)
        {
            await using StreamHarness harness = new StreamHarness(new QuoteStreamOptions { IncludeTotals = false, QuoteHeartbeatInterval = hasHeartbeats ? OneSecond : null });
            QuoteGateway main = harness.AddGateway();
            await harness.StartAsync("ESH7");
            Assert.AreEqual(hasHeartbeats, main.Stream.Lines.Any(line => line.Contains("slow_reader_behavior=warn", StringComparison.Ordinal)));
        }

        [TestMethod]
        public async Task QuoteHeartbeats_TwoNamesOfOneContract_EachGetsItsOwn_UntilUnsubscribed()
        {
            await using StreamHarness harness = new StreamHarness(new QuoteStreamOptions { IncludeTotals = false, QuoteHeartbeatInterval = OneSecond });
            QuoteGateway main = harness.AddGateway();
            await harness.StartAsync("ESH7");
            await harness.NextAsync();
            await harness.Source.SubscribeQuotesAsync("ES.v.0");
            await harness.NextAsync();

            main.Send(Bbo(Esh7, 3, 101, 3, 102, 4, 101, 2), EndOfInterval("bbo-1s", 5));
            await harness.NextAsync();
            await harness.NextAsync();
            Quote[] heartbeats = { await harness.NextAsync(), await harness.NextAsync() };
            CollectionAssert.AreEquivalent(new[] { "ESH7", "ES.v.0" }, heartbeats.Select(quote => quote.RequestedSymbol).ToArray());
            Assert.IsTrue(heartbeats.All(quote => quote.IsHeartbeat && quote.Time == T0.AddSeconds(4)));

            await harness.Source.UnsubscribeQuotesAsync("ES.v.0");
            main.Send(EndOfInterval("bbo-1s", 6));
            Assert.AreEqual("ESH7", (await harness.NextAsync()).RequestedSymbol);
            await harness.Source.UnsubscribeQuotesAsync("ESH7");
            main.Send(EndOfInterval("bbo-1s", 7));
            await harness.AssertNoQuoteAsync();
        }

        [TestMethod]
        public void Constructor_RefusesOptionsThatCannotBe()
        {
            DatabentoLiveOptions options = new DatabentoLiveOptions { ApiKey = "databento-fake-key" };
            Assert.ThrowsException<ArgumentNullException>(() => new DatabentoLiveQuoteStream(null, new QuoteStreamOptions()));
            Assert.ThrowsException<ArgumentNullException>(() => new DatabentoLiveQuoteStream(options, null));
            Assert.ThrowsException<ArgumentException>(() => new DatabentoLiveQuoteStream(options, new QuoteStreamOptions { IncludeTotals = false, WaitForTotals = true }));
            foreach(QuoteGranularity granularity in new[] { QuoteGranularity.EveryTrade, QuoteGranularity.EveryChange })
            {
                QuoteStreamOptions quoteOptions = new QuoteStreamOptions { Granularity = granularity, QuoteHeartbeatInterval = OneSecond };
                Assert.ThrowsException<ArgumentException>(() => new DatabentoLiveQuoteStream(options, quoteOptions));
            }

            Assert.ThrowsException<ArgumentOutOfRangeException>(() => new DatabentoLiveQuoteStream(options, new QuoteStreamOptions { QuoteHeartbeatInterval = TimeSpan.FromSeconds(0.9) }));
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => new DatabentoLiveQuoteStream(options, new QuoteStreamOptions { MaxQueuedQuotesPerSymbol = 0 }));
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => new DatabentoLiveQuoteStream(options, new QuoteStreamOptions { Granularity = (QuoteGranularity)3 }));
            options.MaxReconnectAttempts = -1;
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => new DatabentoLiveQuoteStream(options, new QuoteStreamOptions()));
        }

        private static async Task<Quote> AssertNextAsync(StreamHarness harness, string symbol, double seconds, double bid, bool isHeartbeat = false)
        {
            Quote quote = await harness.NextAsync();
            Assert.AreEqual(symbol, quote.Symbol);
            Assert.AreEqual(T0.AddSeconds(seconds), quote.Time);
            Assert.AreEqual(bid, quote.Bid);
            Assert.AreEqual(isHeartbeat, quote.IsHeartbeat);
            return quote;
        }

        private static double SecondsTo(DateTimeOffset time)
        {
            return (time - T0).TotalSeconds;
        }

        /// <summary>
        /// CME Globex's resets, until the test says there are no more.
        /// </summary>
        private sealed class RunningOutResets : ITotalsResets
        {
            public bool HasRunOut { get; set; }

            public TimeZoneInfo TimeZone => TotalsResets.CmeGlobex.TimeZone;

            public IReadOnlyList<TimeOnly> GetPriceResets(DateOnly date)
            {
                return this.HasRunOut ? Array.Empty<TimeOnly>() : TotalsResets.CmeGlobex.GetPriceResets(date);
            }

            public IReadOnlyList<TimeOnly> GetVolumeResets(DateOnly date)
            {
                return this.GetPriceResets(date);
            }
        }

        private sealed class NoResets : ITotalsResets
        {
            public TimeZoneInfo TimeZone => TimeZoneInfo.Utc;

            public IReadOnlyList<TimeOnly> GetPriceResets(DateOnly date)
            {
                return Array.Empty<TimeOnly>();
            }

            public IReadOnlyList<TimeOnly> GetVolumeResets(DateOnly date)
            {
                return Array.Empty<TimeOnly>();
            }
        }
    }
}
