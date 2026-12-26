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

namespace Databento.CSharpApiClient.UnitTests
{
    /// <summary>
    /// The quote feed on fake gateways, which acknowledge and map as the live one does: one for each main session, and one for each replay of the totals. Every price, size and ID is
    /// invented, and so are the texts of the system and error records, on which the feed must not depend.
    /// </summary>
    [TestClass]
    public class DatabentoLiveQuoteFeedTests
    {
        private const string Accepted = "success=1|session_id=1772461800|cram=x";
        private const uint Esh7 = 11;
        private const uint Nqh7 = 12;

        // 08:30 in Chicago on a Monday
        private static readonly DateTimeOffset T0 = LiveStreamBuilder.SessionStart;
        private static readonly DateTimeOffset LastReset = new DateTimeOffset(2026, 3, 1, 23, 0, 0, TimeSpan.Zero);

        // =====================================================================
        // Quotes and totals
        // =====================================================================

        [TestMethod]
        public async Task OneSecond_FirstQuoteAtOnce_ThenTheTotals_ThenOneASecond()
        {
            await using Harness harness = new Harness(new QuoteOptions());
            Gateway main = harness.AddGateway();
            Gateway replay = harness.AddGateway();
            await harness.Feed.ConnectAsync(Datasets.GlbxMdp3);
            await harness.Feed.SubscribeQuotesAsync("ES.v.0");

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
            main.Send(Bar(Esh7, 1, 101, 102, 100, 10), Bar(Esh7, 2, 101, 106, 101, 20), Bbo(Esh7, 3, 101, 3, 101.25, 4, 101.25, 2), EndOfInterval("ohlcv-1s", 3), EndOfInterval("bbo-1s", 3));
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
            await using Harness harness = new Harness(new QuoteOptions());
            Gateway main = harness.AddGateway();
            Gateway replay = harness.AddGateway();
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
            await using Harness harness = new Harness(new QuoteOptions { IncludeTotals = false });
            Gateway main = harness.AddGateway();
            await harness.StartAsync("ESH7");
            Assert.AreEqual(QuoteTotalsStatus.NotRequested, (await harness.NextAsync()).TotalsStatus);

            main.Send(Bbo(Esh7, 3, 101, 3, double.NaN, 0, double.NaN, 0), EndOfInterval("bbo-1s", 3));
            Quote quote = await harness.NextAsync();
            AssertBook(quote, 101, 3, null, null, null, null);
            Assert.IsTrue(quote.HasQuote);
            Assert.IsNull(quote.Volume);
            Assert.AreEqual(0, main.SubscriptionsTo("ohlcv-1s").Count);
        }

        [TestMethod]
        public async Task Reset_StartsTheTotalsAnew()
        {
            await using Harness harness = new Harness(new QuoteOptions());
            Gateway main = harness.AddGateway();
            Gateway replay = harness.AddGateway();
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

            main.Send(Bar(Esh7, reset, 103, 104, 103, 5), EndOfInterval("bbo-1s", reset + 1));
            AssertTotals(await harness.NextAsync(), 103, 104, 103, 5);
        }

        [TestMethod]
        public async Task EveryTrade_AQuoteForEachTrade_WhichMakeTheTotals()
        {
            await using Harness harness = new Harness(new QuoteOptions { Granularity = QuoteGranularity.EveryTrade });
            Gateway main = harness.AddGateway();
            Gateway replay = harness.AddGateway();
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
        public async Task EveryChange_CombinesWhatHasArrived_AndCountsEveryTrade()
        {
            await using Harness harness = new Harness(new QuoteOptions { Granularity = QuoteGranularity.EveryChange });
            Gateway main = harness.AddGateway();
            Gateway replay = harness.AddGateway();
            await harness.StartAsync("ESH7");
            await harness.NextAsync();
            replay.Send(EndOfInterval("ohlcv-1s", 2));
            await harness.NextAsync();

            main.Send(
                TopOfBook(Esh7, 3, 'T', 101, 1, 100.75, 5, 101, 6),
                TopOfBook(Esh7, 3.1, 'T', 102, 2, 100.75, 5, 102, 6),
                TopOfBook(Esh7, 3.2, 'A', 90, 9, 101.75, 7, 102, 8));
            Quote combined = await harness.NextAsync();
            AssertBook(combined, 101.75, 7, 102, 8, 102, 2);
            AssertTotals(combined, 101, 102, 101, 3);
            await harness.AssertNoQuoteAsync();
            StringAssert.Contains(main.Stream.Lines.Single(line => line.StartsWith("auth=", StringComparison.Ordinal)), "slow_reader_behavior=warn");
        }

        [TestMethod]
        public async Task EveryChange_WithoutCombining_GivesEach()
        {
            await using Harness harness = new Harness(new QuoteOptions { Granularity = QuoteGranularity.EveryChange, CombineChanges = false, IncludeTotals = false });
            Gateway main = harness.AddGateway();
            await harness.StartAsync("ESH7");
            await harness.NextAsync();

            main.Send(TopOfBook(Esh7, 3, 'A', 101, 1, 100, 5, 102, 6), TopOfBook(Esh7, 3.1, 'A', 101, 1, 101, 5, 102, 6));
            Assert.AreEqual(100, (await harness.NextAsync()).Bid);
            Assert.AreEqual(101, (await harness.NextAsync()).Bid);
        }

        [TestMethod]
        public async Task EveryChange_ALongBurst_StillGivesQuotes()
        {
            await using Harness harness = new Harness(new QuoteOptions { Granularity = QuoteGranularity.EveryChange, IncludeTotals = false });
            Gateway main = harness.AddGateway();
            await harness.StartAsync("ESH7");
            await harness.NextAsync();

            int count = (DatabentoLiveQuoteFeed.RecordsBetweenQuotes * 5) / 2;
            main.Send(Enumerable.Range(1, count).Select(i => TopOfBook(Esh7, 3, 'A', 101, 1, i, 5, 9999, 6)).ToArray());
            List<double?> bids = new List<double?>();
            do
            {
                bids.Add((await harness.NextAsync()).Bid);
            }
            while(bids[^1] != count);

            Assert.IsTrue(bids.Count >= 3, bids.Count + " quotes");
        }

        [TestMethod]
        public async Task WaitForTotals_HoldsTheQuotesBack()
        {
            await using Harness harness = new Harness(new QuoteOptions { WaitForTotals = true });
            Gateway main = harness.AddGateway();
            Gateway replay = harness.AddGateway();
            await harness.StartAsync("ESH7");
            main.Send(Bbo(Esh7, 1, 101, 3, 102, 4, 101, 2), EndOfInterval("bbo-1s", 1), Bbo(Esh7, 2, 101.5, 3, 102, 4, 101, 2), EndOfInterval("bbo-1s", 2));
            await harness.AssertNoQuoteAsync();

            replay.Send(Bar(Esh7, -60, 100, 105, 95, 500), EndOfInterval("ohlcv-1s", 2));
            Quote quote = await harness.NextAsync();
            Assert.AreEqual(101.5, quote.Bid);
            AssertTotals(quote, 100, 105, 95, 500);
        }

        [TestMethod]
        public async Task WaitForTotals_AfterAReconnect_HoldsTheQuotesBackAgain()
        {
            await using Harness harness = new Harness(new QuoteOptions { WaitForTotals = true }, autoReconnect: true);
            Gateway first = harness.AddGateway();
            Gateway firstReplay = harness.AddGateway();
            Gateway second = harness.AddGateway();
            Gateway secondReplay = harness.AddGateway();
            await harness.StartAsync("ESH7");
            firstReplay.Send(Bar(Esh7, -60, 100, 105, 95, 500), EndOfInterval("ohlcv-1s", 2));
            await harness.NextAsync();
            first.End();

            second.Send(Bbo(Esh7, 1, 101, 3, 102, 4, 101, 2), EndOfInterval("bbo-1s", 1));
            await harness.AssertNoQuoteAsync();
            secondReplay.Send(Bar(Esh7, -60, 100, 105, 95, 650), EndOfInterval("ohlcv-1s", 2));
            Quote quote = await harness.NextAsync();
            Assert.AreEqual(650, quote.Volume);
            Assert.AreEqual(101, quote.Bid);
        }

        [TestMethod]
        public async Task ResetDuringAReplay_CountsFromIt()
        {
            await using Harness harness = new Harness(new QuoteOptions
            {
                TotalsResets = new TotalsResets("UTC", new[] { new DailyReset(new TimeOnly(14, 30, 3)) }, new[] { new DailyReset(TimeOnly.MinValue) }),
            });
            Gateway main = harness.AddGateway();
            Gateway replay = harness.AddGateway();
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

        // =====================================================================
        // Symbols
        // =====================================================================

        [TestMethod]
        public async Task TwoNamesOfAContract_AQuoteForEach_AndOneReplay()
        {
            await using Harness harness = new Harness(new QuoteOptions());
            Gateway main = harness.AddGateway();
            Gateway replay = harness.AddGateway();
            await harness.StartAsync("ESH7");
            await harness.NextAsync();
            replay.Send(Bar(Esh7, -60, 100, 105, 95, 500), EndOfInterval("ohlcv-1s", 2));
            await harness.NextAsync();

            await harness.Feed.SubscribeQuotesAsync("ES.v.0");
            Quote joined = await harness.NextAsync();
            Assert.AreEqual("ES.v.0", joined.RequestedSymbol);
            AssertTotals(joined, 100, 105, 95, 500);

            main.Send(Bbo(Esh7, 3, 101, 3, 102, 4, 101, 2), EndOfInterval("bbo-1s", 3));
            CollectionAssert.AreEqual(new[] { "ESH7", "ES.v.0" }, new[] { (await harness.NextAsync()).RequestedSymbol, (await harness.NextAsync()).RequestedSymbol });

            // one of them goes, and the gateway is told only once the other goes too
            await harness.Feed.UnsubscribeQuotesAsync("ESH7");
            main.Send(Bbo(Esh7, 4, 101, 3, 102, 4, 101, 2), EndOfInterval("bbo-1s", 4));
            Assert.AreEqual("ES.v.0", (await harness.NextAsync()).RequestedSymbol);
            Assert.AreEqual(0, main.Unsubscriptions.Count);

            await harness.Feed.UnsubscribeQuotesAsync("ES.v.0");
            CollectionAssert.AreEqual(
                new[] { "unsubscribe|schema=ohlcv-1s|stype_in=instrument_id|symbols=11|is_last=1", "unsubscribe|schema=bbo-1s|stype_in=instrument_id|symbols=11|is_last=1" },
                main.Unsubscriptions.ToArray());
            main.Send(Bbo(Esh7, 5, 101, 3, 102, 4, 101, 2), EndOfInterval("bbo-1s", 5));
            await harness.AssertNoQuoteAsync();
            Assert.AreEqual(2, harness.Connections);
        }

        [TestMethod]
        public async Task SubscribedAgain_StartsAnew()
        {
            await using Harness harness = new Harness(new QuoteOptions());
            Gateway main = harness.AddGateway();
            Gateway firstReplay = harness.AddGateway();
            Gateway secondReplay = harness.AddGateway();
            await harness.StartAsync("ESH7");
            await harness.NextAsync();
            firstReplay.Send(Bar(Esh7, -60, 100, 105, 95, 500), EndOfInterval("ohlcv-1s", 2));
            await harness.NextAsync();
            await harness.Feed.UnsubscribeQuotesAsync("ESH7");

            await harness.Feed.SubscribeQuotesAsync("ESH7");
            Assert.AreEqual(QuoteTotalsStatus.Pending, (await harness.NextAsync()).TotalsStatus);
            secondReplay.Send(Bar(Esh7, -60, 100, 105, 95, 600), EndOfInterval("ohlcv-1s", 2));
            Assert.AreEqual(600, (await harness.NextAsync()).Volume);
            Assert.AreEqual(2, main.SubscriptionsTo("bbo-1s").Count);
        }

        [TestMethod]
        public async Task SubscribedDuringAReplay_FollowsWithItsOwn()
        {
            await using Harness harness = new Harness(new QuoteOptions());
            harness.AddGateway();
            Gateway firstReplay = harness.AddGateway();
            Gateway secondReplay = harness.AddGateway();
            await harness.StartAsync("ESH7");
            await harness.NextAsync();
            Task<Quote> next = harness.NextAsync();
            await harness.UntilAsync(() => harness.Connections == 2);
            await harness.Feed.SubscribeQuotesAsync("NQH7");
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
            await using Harness harness = new Harness(new QuoteOptions());
            harness.Feed.ReplayWait = TimeSpan.FromMinutes(1);
            harness.Feed.MappingTimeout = TimeSpan.FromMinutes(2);
            Gateway main = harness.AddGateway();
            Gateway replay = harness.AddGateway();
            await harness.StartAsync("ESH7");
            main.HoldsAnswers = true;
            await harness.Feed.SubscribeQuotesAsync("NQH7");
            await harness.NextAsync();
            await harness.AssertNoQuoteAsync();
            Assert.AreEqual(1, harness.Connections);

            main.SendHeldAnswers();
            Assert.AreEqual("NQH7", (await harness.NextAsync()).RequestedSymbol);
            replay.Send(Bar(Esh7, -60, 100, 105, 95, 500), Bar(Nqh7, -60, 200, 205, 195, 70), EndOfInterval("ohlcv-1s", 2));
            CollectionAssert.AreEquivalent(new long?[] { 500, 70 }, new[] { (await harness.NextAsync()).Volume, (await harness.NextAsync()).Volume });
            StringAssert.Contains(replay.SubscriptionsTo("ohlcv-1s").Single(), "symbols=11,12|");
        }

        [TestMethod]
        public async Task UnsubscribedBeforeItsContractIsKnown_IsTakenOffOnceItIs()
        {
            await using Harness harness = new Harness(new QuoteOptions { IncludeTotals = false });
            Gateway main = harness.AddGateway();
            main.HoldsAnswers = true;
            await harness.StartAsync("ES.v.0");
            await harness.Feed.UnsubscribeQuotesAsync("ES.v.0");
            await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => harness.Feed.UnsubscribeQuotesAsync("ES.v.0"));
            Assert.AreEqual(0, main.Unsubscriptions.Count);

            main.SendHeldAnswers();
            await harness.AssertNoQuoteAsync();
            await harness.UntilAsync(() => main.Unsubscriptions.Count == 1);
        }

        [TestMethod]
        public async Task UnsubscribeWhileAnotherIsUnresolved_WaitsForIt()
        {
            await using Harness harness = new Harness(new QuoteOptions { IncludeTotals = false });
            Gateway main = harness.AddGateway();
            await harness.StartAsync("ESH7");
            await harness.NextAsync();
            main.HoldsAnswers = true;
            await harness.Feed.SubscribeQuotesAsync("ES.v.0");

            // it may be the same contract, whose records would end
            await harness.Feed.UnsubscribeQuotesAsync("ESH7");
            Assert.AreEqual(0, main.Unsubscriptions.Count);
            main.SendHeldAnswers();
            Assert.AreEqual("ES.v.0", (await harness.NextAsync()).RequestedSymbol);
            Assert.AreEqual(0, main.Unsubscriptions.Count);
        }

        [TestMethod]
        public async Task UnknownSymbol_RaisesOnce_AndTheOthersGoOn()
        {
            await using Harness harness = new Harness(new QuoteOptions());
            harness.Feed.MappingTimeout = TimeSpan.FromMilliseconds(300);
            Gateway main = harness.AddGateway();
            harness.AddGateway();
            await harness.StartAsync("ZZZZ9");
            await harness.Feed.SubscribeQuotesAsync("ESH7");

            Assert.AreEqual("ESH7", (await harness.NextAsync()).RequestedSymbol);
            Assert.AreEqual(0, harness.Faults.Count);
            Task<Quote> next = harness.NextAsync();
            await harness.UntilAsync(() => harness.Faults.Count > 0);
            main.Send(Bbo(Esh7, 3, 101, 3, 102, 4, 101, 2), EndOfInterval("bbo-1s", 3));
            Assert.AreEqual(101, (await next).Bid);
            QuoteSubscriptionFaultedEventArgs fault = harness.Faults.Single();
            Assert.AreEqual("ZZZZ9", fault.RequestedSymbol);
            Assert.AreEqual(QuoteSubscriptionFault.SymbolNotResolved, fault.Fault);
            Assert.AreEqual("The gateway did not say which contract ZZZZ9 is. Its errors over symbols meanwhile: unknown: ZZZZ9", fault.Message);

            // it can be tried again
            await harness.Feed.SubscribeQuotesAsync("ZZZZ9");
        }

        [TestMethod]
        public async Task UnknownSymbol_HoldsUpTheOthersTotalsOnlyBriefly()
        {
            await using Harness harness = new Harness(new QuoteOptions());
            harness.Feed.ReplayWait = TimeSpan.FromMilliseconds(50);
            harness.AddGateway();
            Gateway replay = harness.AddGateway();
            await harness.StartAsync("ZZZZ9");
            await harness.Feed.SubscribeQuotesAsync("ESH7");
            await harness.NextAsync();
            replay.Send(Bar(Esh7, -60, 100, 105, 95, 500), EndOfInterval("ohlcv-1s", 2));
            Assert.AreEqual(500, (await harness.NextAsync()).Volume);
            Assert.AreEqual(0, harness.Faults.Count);
        }

        [TestMethod]
        public async Task ContractIsKnown_OnlyOnceEveryRequestWasMapped()
        {
            await using Harness harness = new Harness(new QuoteOptions());
            harness.Feed.MappingTimeout = TimeSpan.FromMilliseconds(300);
            harness.AddGateway().UnansweredSchema = "bbo-1s";
            await harness.StartAsync("ESH7");
            await harness.AssertNoQuoteAsync();
            await harness.UntilAsync(() => harness.Faults.Count > 0);
            Assert.AreEqual("The gateway did not say which contract ESH7 is.", harness.Faults.Single().Message);
        }

        [TestMethod]
        public async Task TheWaitBeforeASubscription_DoesNotCountAsWaitingForItsMapping()
        {
            await using Harness harness = new Harness(new QuoteOptions());
            harness.Feed.MappingTimeout = TimeSpan.FromMilliseconds(600);
            Gateway main = harness.AddGateway();
            main.UnansweredSchema = "bbo-1s";
            await harness.Feed.ConnectAsync(Datasets.GlbxMdp3);
            Task<Quote> next = harness.NextAsync();
            await Task.Delay(500);
            await harness.Feed.SubscribeQuotesAsync("ESH7");

            // the answer to the second request comes on its own, after the wait has gone on for longer than the timeout
            await Task.Delay(200);
            main.Send(LiveStreamBuilder.Mapping(3, Esh7, DbnSType.RawSymbol, "ESH7", "ESH7", 0.4));
            Assert.AreEqual("ESH7", (await next).RequestedSymbol);
            Assert.AreEqual(0, harness.Faults.Count);
        }

        [TestMethod]
        public async Task ConnectionBreaksBetweenTheRequests_SubscribingAgainSaysSo()
        {
            await using Harness harness = new Harness(new QuoteOptions());
            Gateway main = harness.AddGateway();
            main.BreaksAfterARequest = true;
            await harness.Feed.ConnectAsync(Datasets.GlbxMdp3);
            await Assert.ThrowsExceptionAsync<DatabentoLiveException>(() => harness.Feed.SubscribeQuotesAsync("ESH7"));
            Assert.AreEqual(1, main.SubscriptionsTo("ohlcv-1s").Count);
            await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => harness.Feed.SubscribeQuotesAsync("ESH7"));
        }

        [TestMethod]
        public async Task TheCallersOwnTime_DoesNotCountAsWaitingForAMapping()
        {
            await using Harness harness = new Harness(new QuoteOptions { IncludeTotals = false });
            harness.Feed.MappingTimeout = TimeSpan.FromMilliseconds(300);
            Gateway main = harness.AddGateway();
            await harness.StartAsync("ESH7");
            await harness.NextAsync();
            main.HoldsAnswers = true;
            await harness.Feed.SubscribeQuotesAsync("NQH7");
            main.Send(Bbo(Esh7, 3, 101, 3, 102, 4, 101, 2), EndOfInterval("bbo-1s", 3));
            await harness.NextAsync();
            await Task.Delay(500);
            Task<Quote> next = harness.NextAsync();
            await Task.Delay(50);
            main.SendHeldAnswers();
            Assert.AreEqual("NQH7", (await next).RequestedSymbol);
            Assert.AreEqual(0, harness.Faults.Count);
        }

        [TestMethod]
        public async Task ContractGoneAfterAReconnect_Raises_AndTheOthersGoOn()
        {
            await using Harness harness = new Harness(new QuoteOptions { IncludeTotals = false }, autoReconnect: true);
            harness.Feed.MappingTimeout = TimeSpan.FromMilliseconds(300);
            Gateway first = harness.AddGateway();
            Gateway second = harness.AddGateway();
            second.UnknownSymbols.Add("11");
            await harness.StartAsync("ES.v.0");
            await harness.Feed.SubscribeQuotesAsync("NQH7");
            await harness.NextAsync();
            await harness.NextAsync();
            first.End();

            Assert.AreEqual("NQH7", (await harness.NextAsync()).RequestedSymbol);
            Task<Quote> next = harness.NextAsync();
            await harness.UntilAsync(() => harness.Faults.Count > 0);
            QuoteSubscriptionFaultedEventArgs fault = harness.Faults.Single();
            Assert.AreEqual("ES.v.0", fault.RequestedSymbol);
            Assert.AreEqual(QuoteSubscriptionFault.SymbolNotResolved, fault.Fault);

            // it can be subscribed again, to the contract it is now
            second.UnknownSymbols.Clear();
            await harness.Feed.SubscribeQuotesAsync("ES.v.0");
            Assert.AreEqual("ES.v.0", (await next).RequestedSymbol);
        }

        [TestMethod]
        public async Task ContractUnknownToTheReplay_HasNoTotals_AndTheOthersDo()
        {
            await using Harness harness = new Harness(new QuoteOptions());
            Gateway main = harness.AddGateway();
            Gateway replay = harness.AddGateway();
            replay.UnknownSymbols.Add("11");
            main.HoldsAnswers = true;
            await harness.StartAsync("ESH7");
            await harness.Feed.SubscribeQuotesAsync("NQH7");
            main.SendHeldAnswers();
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
            await using Harness harness = new Harness(new QuoteOptions());
            harness.AddGateway();
            await harness.Feed.ConnectAsync(Datasets.GlbxMdp3);
            await Assert.ThrowsExceptionAsync<ArgumentException>(() => harness.Feed.SubscribeQuotesAsync(symbol));
        }

        [TestMethod]
        public async Task Subscribe_TwiceInAnyCase_Throws()
        {
            await using Harness harness = new Harness(new QuoteOptions());
            Gateway main = harness.AddGateway();
            await harness.StartAsync("ES.V.0");
            await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => harness.Feed.SubscribeQuotesAsync("ES.v.0"));
            StringAssert.Contains(main.SubscriptionsTo("bbo-1s").Single(), "symbols=ES.v.0|");
        }

        // =====================================================================
        // Replays that fail
        // =====================================================================

        [TestMethod]
        public async Task ReplayDrops_IsTriedAgainFromTheStart()
        {
            await using Harness harness = new Harness(new QuoteOptions());
            harness.AddGateway();
            Gateway droppedReplay = harness.AddGateway();
            Gateway secondReplay = harness.AddGateway();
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
            await using Harness harness = new Harness(new QuoteOptions { WaitForTotals = true });
            Gateway main = harness.AddGateway();
            Gateway replay = harness.AddGateway();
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
            main.Send(Bar(Esh7, reset, 103, 104, 103, 5), EndOfInterval("bbo-1s", reset + 1));
            AssertTotals(await harness.NextAsync(), 103, 104, 103, 5);
        }

        [TestMethod]
        public async Task ReplayAttemptsRunOut_ToldOnce()
        {
            await using Harness harness = new Harness(new QuoteOptions(), maxReconnectAttempts: 1);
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
            await using Harness harness = new Harness(new QuoteOptions { TotalsResets = new TotalsResets("UTC", resets, resets) });
            Gateway main = harness.AddGateway();
            Gateway replay = harness.AddGateway();
            await harness.StartAsync("ESH7");
            await harness.NextAsync();
            main.Send(Bar(Esh7, 1, 90, 90, 90, 20));
            replay.Send(LiveStreamBuilder.Error(3, "Invalid start time.", LiveErrorCode.InvalidSubscription, isLast: true));
            replay.End();
            await harness.NextAsync();

            main.Send(Bar(Esh7, 2, 101, 102, 101, 30), EndOfInterval("bbo-1s", 3));
            Quote quote = await harness.NextAsync();
            Assert.AreEqual(QuoteTotalsStatus.Unavailable, quote.TotalsStatus);
            Assert.IsNull(quote.Volume);
        }

        [TestMethod]
        public async Task ResetsRunOut_EndsTheReadLoudly()
        {
            RunningOutResets resets = new RunningOutResets();
            await using Harness harness = new Harness(new QuoteOptions { TotalsResets = resets }, autoReconnect: true);
            harness.AddGateway();
            await harness.Feed.ConnectAsync(Datasets.GlbxMdp3);
            resets.HasRunOut = true;
            await harness.Feed.SubscribeQuotesAsync("ESH7");
            await harness.NextAsync();

            await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => harness.NextAsync());
            Assert.AreEqual(LiveConnectionStatus.Disconnected, harness.StatusChanges.Last().Status);
            Assert.AreEqual(2, harness.StatusChanges.Count);
        }

        [TestMethod]
        public async Task UnsubscribedDuringAReplay_ClosesIt()
        {
            await using Harness harness = new Harness(new QuoteOptions());
            harness.AddGateway();
            Gateway replay = harness.AddGateway();
            await harness.StartAsync("ESH7");
            await harness.NextAsync();
            await harness.AssertNoQuoteAsync();
            await harness.UntilAsync(() => replay.SubscriptionsTo("ohlcv-1s").Count == 1);

            await harness.Feed.UnsubscribeQuotesAsync("ESH7");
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
            await using Harness harness = new Harness(new QuoteOptions { Granularity = QuoteGranularity.EveryChange, IncludeTotals = false });
            Gateway main = harness.AddGateway();
            await harness.StartAsync("ESH7");
            Assert.AreEqual(LiveConnectionStatus.Connected, harness.StatusChanges.Single().Status);
            await harness.NextAsync();
            main.Send(TopOfBook(Esh7, 3, 'A', 101, 1, 100, 5, 102, 6));
            main.Stream.End();

            Assert.AreEqual(100, (await harness.NextAsync()).Bid);
            Assert.AreEqual(1, harness.StatusChanges.Count);
            DatabentoLiveException thrown = await Assert.ThrowsExceptionAsync<DatabentoLiveException>(() => harness.NextAsync());
            LiveConnectionStatusChangedEventArgs lost = harness.StatusChanges.Last();
            Assert.AreEqual(2, harness.StatusChanges.Count);
            Assert.AreEqual(LiveConnectionStatus.Disconnected, lost.Status);
            Assert.AreSame(thrown, lost.Failure);
            Assert.AreEqual(T0, lost.LastHeardAt);
            Assert.AreEqual(LiveConnectionStatus.Disconnected, harness.Feed.ConnectionStatus);
            await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => harness.Feed.SubscribeQuotesAsync("NQH7"));
            Assert.ThrowsException<InvalidOperationException>(() => harness.Feed.ReadQuotesAsync());

            // by hand, to the contract it was
            Gateway second = harness.AddGateway();
            await harness.StopReadingAsync();
            await harness.Feed.ReconnectAsync();
            Assert.AreEqual(LiveConnectionStatus.Connected, harness.StatusChanges.Last().Status);
            Quote again = await harness.NextAsync();
            Assert.AreEqual("ESH7", again.RequestedSymbol);
            Assert.IsFalse(again.HasQuote);
            StringAssert.Contains(second.SubscriptionsTo("mbp-1").Single(), "stype_in=instrument_id|");
        }

        [TestMethod]
        public async Task AutoReconnect_KeepsTheContract_AndWorksTheTotalsOutAnew()
        {
            await using Harness harness = new Harness(new QuoteOptions(), autoReconnect: true);
            Gateway first = harness.AddGateway();
            Gateway firstReplay = harness.AddGateway();
            harness.AddUnreachable();
            Gateway second = harness.AddGateway();
            Gateway secondReplay = harness.AddGateway();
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
            await harness.Feed.UnsubscribeQuotesAsync("ES.v.0");
            Assert.AreEqual(2, second.Unsubscriptions.Count);
        }

        [TestMethod]
        public async Task AutoReconnect_DuringAReplay_StartsAnother()
        {
            await using Harness harness = new Harness(new QuoteOptions(), autoReconnect: true);
            Gateway first = harness.AddGateway();
            Gateway abandonedReplay = harness.AddGateway();
            await harness.StartAsync("ESH7");
            await harness.NextAsync();
            Task<Quote> next = harness.NextAsync();
            await harness.UntilAsync(() => abandonedReplay.SubscriptionsTo("ohlcv-1s").Count == 1);
            harness.AddGateway();
            Gateway secondReplay = harness.AddGateway();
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
            await using Harness harness = new Harness(new QuoteOptions { IncludeTotals = false }, autoReconnect: true, maxReconnectAttempts: 2);
            Gateway main = harness.AddGateway();
            harness.AddUnreachable();
            harness.AddUnreachable();
            await harness.StartAsync("ESH7");
            await harness.NextAsync();
            main.Stream.End();

            await Assert.ThrowsExceptionAsync<DatabentoLiveException>(() => harness.NextAsync());
            Assert.AreEqual(2, harness.Delays.Count);
            Assert.AreEqual(2, harness.StatusChanges.Count);
        }

        [TestMethod]
        public async Task AutoReconnect_ClosedRightAfterASymbolsErrorTwice_ThrowsInsteadOfTryingOn()
        {
            await using Harness harness = new Harness(new QuoteOptions { IncludeTotals = false }, autoReconnect: true);
            for(int i = 0; i < 3; ++i)
            {
                // as the live gateway does over a symbol it cannot parse: the error, and nothing after it
                Gateway gateway = harness.AddGateway();
                gateway.UnansweredSchema = "bbo-1s";
                gateway.Send(LiveStreamBuilder.Error(3, "malformed", LiveErrorCode.SymbolResolutionFailed));
                gateway.End();
            }

            await harness.StartAsync("ESH7");

            DatabentoLiveException thrown = await Assert.ThrowsExceptionAsync<DatabentoLiveException>(() => harness.NextAsync());

            StringAssert.Contains(thrown.Message, "malformed");
            Assert.AreEqual(2, harness.Connections);
        }

        [TestMethod]
        public async Task SubscribedFromTheDisconnectedEvent_GoesToTheNewSession()
        {
            await using Harness harness = new Harness(new QuoteOptions { IncludeTotals = false }, autoReconnect: true);
            Gateway first = harness.AddGateway();
            Gateway second = harness.AddGateway();
            await harness.StartAsync("ESH7");
            await harness.NextAsync();
            harness.Feed.ConnectionStatusChanged += (sender, eventArgs) =>
            {
                if(eventArgs.Status == LiveConnectionStatus.Disconnected)
                {
                    harness.Feed.SubscribeQuotes("NQH7");
                }
            };
            first.Stream.End();

            CollectionAssert.AreEquivalent(new[] { "ESH7", "NQH7" }, new[] { (await harness.NextAsync()).RequestedSymbol, (await harness.NextAsync()).RequestedSymbol });
            Assert.AreEqual(2, second.SubscriptionsTo("bbo-1s").Count);
        }

        [DataTestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public async Task DisconnectedHandler_CancelsOrThrows_LaterSubscriptionsAreSent(bool isCanceling)
        {
            await using Harness harness = new Harness(new QuoteOptions { IncludeTotals = false }, autoReconnect: true);
            Gateway first = harness.AddGateway();
            await harness.StartAsync("ESH7");
            using CancellationTokenSource cancellation = new CancellationTokenSource();
            EventHandler<LiveConnectionStatusChangedEventArgs> handler = (sender, eventArgs) =>
            {
                if(!isCanceling)
                {
                    throw new NotSupportedException("handler");
                }

                cancellation.Cancel();
            };
            harness.Feed.ConnectionStatusChanged += handler;
            first.End();
            Func<Task> read = async () =>
            {
                await foreach(Quote quote in harness.Feed.ReadQuotesAsync(cancellation.Token))
                {
                }
            };
            if(isCanceling)
            {
                await Assert.ThrowsExceptionAsync<OperationCanceledException>(read);
            }
            else
            {
                await Assert.ThrowsExceptionAsync<NotSupportedException>(read);
            }

            harness.Feed.ConnectionStatusChanged -= handler;
            await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => harness.Feed.SubscribeQuotesAsync("NQH7"));

            Gateway second = harness.AddGateway();
            await harness.Feed.ReconnectAsync();
            await harness.Feed.SubscribeQuotesAsync("NQH7");
            CollectionAssert.AreEqual(new[] { "ESH7", "NQH7" }, new[] { (await harness.NextAsync()).RequestedSymbol, (await harness.NextAsync()).RequestedSymbol });
            Assert.AreEqual(2, second.SubscriptionsTo("bbo-1s").Count);
        }

        [TestMethod]
        public async Task SubscribedOnALostConnection_BeforeItIsNoticed_GoesToTheNewSession()
        {
            await using Harness harness = new Harness(new QuoteOptions { IncludeTotals = false }, autoReconnect: true);
            Gateway first = harness.AddGateway();
            harness.AddGateway();
            await harness.StartAsync("ESH7");
            await harness.NextAsync();
            first.Stream.FailWrites = true;

            await harness.Feed.SubscribeQuotesAsync("NQH7");
            CollectionAssert.AreEquivalent(new[] { "ESH7", "NQH7" }, new[] { (await harness.NextAsync()).RequestedSymbol, (await harness.NextAsync()).RequestedSymbol });
            Assert.AreEqual(2, harness.Connections);
        }

        [TestMethod]
        public async Task Canceled_ClosesTheSession_WithoutAnEvent()
        {
            await using Harness harness = new Harness(new QuoteOptions { IncludeTotals = false }, autoReconnect: true);
            Gateway main = harness.AddGateway();
            await harness.Feed.ConnectAsync(Datasets.GlbxMdp3);
            using(CancellationTokenSource cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(50)))
            {
                await Assert.ThrowsExceptionAsync<OperationCanceledException>(async () =>
                {
                    await foreach(Quote quote in harness.Feed.ReadQuotesAsync(cancellation.Token))
                    {
                        Assert.Fail("a quote");
                    }
                });
            }

            Assert.IsTrue(main.Stream.IsDisposed);
            Assert.AreEqual(LiveConnectionStatus.Disconnected, harness.Feed.ConnectionStatus);
            Assert.AreEqual(1, harness.StatusChanges.Count);
        }

        [TestMethod]
        public async Task ReadingStopped_GoesOnWhereItWas()
        {
            await using Harness harness = new Harness(new QuoteOptions { IncludeTotals = false });
            Gateway main = harness.AddGateway();
            await harness.StartAsync("ESH7");
            await harness.NextAsync();
            Assert.ThrowsException<InvalidOperationException>(() => harness.Feed.ReadQuotesAsync());
            await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => harness.Feed.ReconnectAsync());

            await harness.StopReadingAsync();
            main.Send(Bbo(Esh7, 3, 101, 3, 102, 4, 101, 2), EndOfInterval("bbo-1s", 3));
            Assert.AreEqual(101, (await harness.NextAsync()).Bid);
            Assert.AreEqual(1, harness.StatusChanges.Count);
        }

        [TestMethod]
        public async Task Disposed_EndsTheReadAndTheReplay()
        {
            Harness harness = new Harness(new QuoteOptions(), autoReconnect: true);
            Gateway main = harness.AddGateway();
            Gateway replay = harness.AddGateway();
            await harness.StartAsync("ESH7");
            await harness.NextAsync();
            Task<Quote> next = harness.NextAsync();
            await harness.UntilAsync(() => replay.SubscriptionsTo("ohlcv-1s").Count == 1);

            harness.Feed.Dispose();
            await Assert.ThrowsExceptionAsync<ObjectDisposedException>(() => next);
            Assert.IsTrue(main.Stream.IsDisposed);
            await harness.UntilAsync(() => replay.Stream.IsDisposed);
            Assert.AreEqual(1, harness.StatusChanges.Count);
            await Assert.ThrowsExceptionAsync<ObjectDisposedException>(() => harness.Feed.SubscribeQuotesAsync("NQH7"));
        }

        [TestMethod]
        public async Task Connect_RefusesWhatItCannotServe()
        {
            await using Harness harness = new Harness(new QuoteOptions());
            await Assert.ThrowsExceptionAsync<ArgumentException>(() => harness.Feed.ConnectAsync(Datasets.OpraPillar));
            await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => harness.Feed.SubscribeQuotesAsync("ESH7"));
            await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => harness.Feed.ReconnectAsync());

            // a failed connection can be tried again, a made one not
            harness.AddUnreachable();
            await Assert.ThrowsExceptionAsync<DatabentoLiveException>(() => harness.Feed.ConnectAsync(Datasets.GlbxMdp3));
            harness.AddGateway();
            await harness.Feed.ConnectAsync(Datasets.GlbxMdp3);
            await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => harness.Feed.ConnectAsync(Datasets.GlbxMdp3));
        }

        [TestMethod]
        public async Task Connect_ResetsWithoutALastOne_Throws()
        {
            await using Harness harness = new Harness(new QuoteOptions { TotalsResets = new NoResets() });
            await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => harness.Feed.ConnectAsync(Datasets.GlbxMdp3));
            Assert.AreEqual(0, harness.Connections);
        }

        [TestMethod]
        public void Constructor_RefusesOptionsThatCannotBe()
        {
            DatabentoLiveOptions options = new DatabentoLiveOptions { ApiKey = "databento-fake-key" };
            Assert.ThrowsException<ArgumentNullException>(() => new DatabentoLiveQuoteFeed(null, new QuoteOptions()));
            Assert.ThrowsException<ArgumentNullException>(() => new DatabentoLiveQuoteFeed(options, null));
            Assert.ThrowsException<ArgumentException>(() => new DatabentoLiveQuoteFeed(options, new QuoteOptions { IncludeTotals = false, WaitForTotals = true }));
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => new DatabentoLiveQuoteFeed(options, new QuoteOptions { Granularity = (QuoteGranularity)3 }));
            options.MaxReconnectAttempts = -1;
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => new DatabentoLiveQuoteFeed(options, new QuoteOptions()));
        }

        // =====================================================================
        // Helpers
        // =====================================================================

        private static byte[] Bbo(uint instrumentId, double seconds, double bid, uint bidSize, double ask, uint askSize, double last, uint lastSize)
        {
            byte[] recordBytes = TopOfBook(instrumentId, seconds, '\0', last, lastSize, bid, bidSize, ask, askSize);
            recordBytes[1] = (byte)RType.Bbo1S;
            return recordBytes;
        }

        private static byte[] TopOfBook(uint instrumentId, double seconds, char action, double price, uint size, double bid, uint bidSize, double ask, uint askSize)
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

        private static byte[] Bar(uint instrumentId, double seconds, double open, double high, double low, ulong volume)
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

        private static byte[] EndOfInterval(string schema, double seconds)
        {
            return System(LiveSystemCode.EndOfInterval, "interval over: " + schema, seconds);
        }

        private static byte[] System(LiveSystemCode code, string message, double seconds)
        {
            SystemRecordDbn record = new SystemRecordDbn { RecordType = RType.System, TsEventUtc = T0.AddSeconds(seconds).UtcDateTime, Code = code, Message = message };
            return Write(writer => record.WriteToBytes(writer, 3));
        }

        private static byte[] Write(Action<BinaryWriter> writeRecord)
        {
            using(MemoryStream recordStream = new MemoryStream())
            using(BinaryWriter writer = new BinaryWriter(recordStream))
            {
                writeRecord(writer);
                writer.Flush();
                return recordStream.ToArray();
            }
        }

        private static void AssertTotals(Quote quote, double open, double high, double low, long volume)
        {
            Assert.AreEqual(QuoteTotalsStatus.Ready, quote.TotalsStatus);
            Assert.AreEqual(open, quote.Open);
            Assert.AreEqual(high, quote.High);
            Assert.AreEqual(low, quote.Low);
            Assert.AreEqual(volume, quote.Volume);
        }

        private static void AssertBook(Quote quote, double? bid, long? bidSize, double? ask, long? askSize, double? last, long? lastSize)
        {
            Assert.AreEqual(bid, quote.Bid);
            Assert.AreEqual(bidSize, quote.BidSize);
            Assert.AreEqual(ask, quote.Ask);
            Assert.AreEqual(askSize, quote.AskSize);
            Assert.AreEqual(last, quote.Last);
            Assert.AreEqual(lastSize, quote.LastSize);
        }

        /// <summary>
        /// A gateway that answers as the live one: a subscription, once the session has started, with an acknowledgment and its symbol's mapping, or an error before the acknowledgment.
        /// </summary>
        private sealed class Gateway
        {
            private readonly object sendLock = new object();
            private readonly List<byte[]> heldAnswers = new List<byte[]>();
            private readonly List<byte[]> heldRecords = new List<byte[]>();
            private bool isStarted;
            private bool isEnding;

            public Gateway()
            {
                this.Stream = new FakeGatewayStream { OnLine = this.Answer };
                this.Stream.Handshake("test-challenge-000", Accepted);
            }

            public FakeGatewayStream Stream { get; }

            /// <summary>Gets or sets whether the answers to subscriptions wait for <see cref="SendHeldAnswers"/>.</summary>
            public bool HoldsAnswers { get; set; }

            /// <summary>Gets the symbols, or instrument IDs, the gateway answers with an error.</summary>
            public HashSet<string> UnknownSymbols { get; } = new HashSet<string> { "ZZZZ9" };

            /// <summary>Gets or sets a schema whose subscriptions are not answered at all.</summary>
            public string UnansweredSchema { get; set; }

            /// <summary>Gets or sets whether writing to the gateway fails after its first subscription request.</summary>
            public bool BreaksAfterARequest { get; set; }

            public List<string> Unsubscriptions => this.Stream.Lines.Where(line => line.StartsWith("unsubscribe|", StringComparison.Ordinal)).ToList();

            public List<string> SubscriptionsTo(string schema)
            {
                return this.Stream.Lines.Where(line => line.StartsWith("schema=" + schema + "|", StringComparison.Ordinal)).ToList();
            }

            /// <summary>Sends records in one piece, after the metadata and the acknowledgments if the session has not started yet.</summary>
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

            /// <summary>Drops the connection once what was sent has been read, at the earliest when the session starts.</summary>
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
                    mappings.Add(LiveStreamBuilder.Mapping(3, isNq ? Nqh7 : Esh7, stypeIn, symbol, isNq ? "NQH7" : "ESH7", 0.4));
                }

                byte[] acknowledgment = System(LiveSystemCode.SubscriptionAck, "accepted", 0.4);
                return LiveStreamBuilder.Concat(errors.Append(acknowledgment).Concat(mappings).ToArray());
            }
        }

        /// <summary>A feed whose connections are the test's gateways, in the order they were added, on the test's clock; the waits before attempts are kept and not waited out.</summary>
        private sealed class Harness : IAsyncDisposable
        {
            private readonly Queue<Func<Stream>> connections = new Queue<Func<Stream>>();
            private IAsyncEnumerator<Quote> enumerator;
            private Task<bool> waitingMove;
            private int connectionCount;

            public Harness(QuoteOptions quoteOptions, bool autoReconnect = false, int maxReconnectAttempts = 10)
            {
                DatabentoLiveOptions options = new DatabentoLiveOptions { ApiKey = "databento-fake-key", AutoReconnect = autoReconnect, MaxReconnectAttempts = maxReconnectAttempts };
                this.Feed = new DatabentoLiveQuoteFeed(options, quoteOptions, (host, port, cancellationToken) =>
                {
                    Interlocked.Increment(ref this.connectionCount);
                    lock(this.connections)
                    {
                        return Task.FromResult(this.connections.Dequeue()());
                    }
                })
                {
                    GetUtcNow = () => T0,
                    DelayAsync = (delay, cancellationToken) =>
                    {
                        this.Delays.Add(delay);
                        return Task.CompletedTask;
                    },
                };
                this.Feed.ConnectionStatusChanged += (sender, eventArgs) => this.StatusChanges.Add(eventArgs);
                this.Feed.SubscriptionFaulted += (sender, eventArgs) => this.Faults.Add(eventArgs);
            }

            public DatabentoLiveQuoteFeed Feed { get; }

            public List<TimeSpan> Delays { get; } = new List<TimeSpan>();

            public List<LiveConnectionStatusChangedEventArgs> StatusChanges { get; } = new List<LiveConnectionStatusChangedEventArgs>();

            public List<QuoteSubscriptionFaultedEventArgs> Faults { get; } = new List<QuoteSubscriptionFaultedEventArgs>();

            public int Connections => Volatile.Read(ref this.connectionCount);

            public Gateway AddGateway()
            {
                Gateway gateway = new Gateway();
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
                await this.Feed.ConnectAsync(Datasets.GlbxMdp3);
                await this.Feed.SubscribeQuotesAsync(symbol);
            }

            /// <summary>Gives the next quote, or fails after 5 seconds without one.</summary>
            public async Task<Quote> NextAsync()
            {
                Assert.IsTrue(await this.Move().WaitAsync(TimeSpan.FromSeconds(5)));
                this.waitingMove = null;
                return this.enumerator.Current;
            }

            /// <summary>Checks that what was sent gives no quote; the read goes on with the next one.</summary>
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
                return this.Feed.DisposeAsync();
            }

            private Task<bool> Move()
            {
                this.enumerator ??= this.Feed.ReadQuotesAsync().GetAsyncEnumerator();
                return this.waitingMove ??= this.enumerator.MoveNextAsync().AsTask();
            }
        }

        /// <summary>CME Globex's resets, until the test says there are no more.</summary>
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
