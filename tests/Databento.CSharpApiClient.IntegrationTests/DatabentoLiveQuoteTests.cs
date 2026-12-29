using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using Databento.CSharpApiClient.DataModel;
using Databento.CSharpApiClient.DataModel.Dbn;
using Databento.CSharpApiClient.Exceptions;

using Xunit;
using Xunit.Abstractions;

namespace Databento.CSharpApiClient.IntegrationTests
{
    /// <summary>
    /// Live quotes on GLBX.MDP3's gateway, whose totals are compared with the one-second bars a session of its own replays since the same reset. They need a CME live license, as
    /// <see cref="DatabentoLiveClientTests"/> do, and an open market: while it is closed no quote comes to compare, and they end skipped.
    /// </summary>
    public class DatabentoLiveQuoteTests : IntegrationTestBase
    {
        private const string Symbol = "ES.v.0";

        // its bid and ask change often enough for a first quote to come soon, but not every second
        private const string QuietSymbol = "CL.v.0";

        private static readonly TimeSpan ReadFor = TimeSpan.FromSeconds(15);
        private static readonly TimeSpan TimeLimit = TimeSpan.FromSeconds(120);

        private readonly ITestOutputHelper output;

        public DatabentoLiveQuoteTests(ITestOutputHelper output)
        {
            this.output = output;
        }

        [SkippableTheory]
        [InlineData(QuoteGranularity.OneSecond)]
        [InlineData(QuoteGranularity.EveryTrade)]
        [InlineData(QuoteGranularity.EveryChange)]
        public async Task Stream_SubscribedDuringTheDay_HasTheTotalsOfAllItsBars(QuoteGranularity granularity)
        {
            this.SkipIfNoApiKey();

            List<Quote> quotes = await this.ReadStreamAsync(new QuoteStreamOptions { Granularity = granularity });

            await this.AssertTotalsAreThoseOfTheBarsAsync(quotes, granularity);
        }

        [SkippableFact]
        public async Task Stream_QuoteHeartbeatsOfASecond_FillTheSecondsWithoutAQuote()
        {
            this.SkipIfNoApiKey();

            List<Quote> quotes = await this.ReadStreamAsync(new QuoteStreamOptions { QuoteHeartbeatInterval = TimeSpan.FromSeconds(1) }, otherSymbol: QuietSymbol);

            DateTimeOffset firstSecond = quotes.First(quote => quote.RequestedSymbol == Symbol).Time;
            DateTimeOffset lastSecond = quotes.Max(quote => quote.Time);
            foreach(string symbol in new[] { Symbol, QuietSymbol })
            {
                List<Quote> symbolQuotes = quotes.Where(quote => quote.RequestedSymbol == symbol && quote.HasQuote).ToList();
                List<DateTimeOffset> seconds = symbolQuotes.Select(quote => quote.Time).Distinct().ToList();
                this.output.WriteLine($"{symbol}: {symbolQuotes.Count} quotes in {seconds.Count} seconds, {symbolQuotes.Count(quote => quote.IsHeartbeat)} of them heartbeats");
                Skip.If(
                    seconds.Count == 0 || lastSecond - firstSecond < TimeSpan.FromSeconds(5),
                    $"{symbol} has {seconds.Count} seconds with a quote, too few to check: the market is closed, or the contract is too quiet now.");
                Assert.InRange(lastSecond - seconds.Last(), TimeSpan.Zero, TimeSpan.FromSeconds(2));

                // a quote may come again within its second only to tell that the totals are ready; twice otherwise, a heartbeat came before the second's own
                Assert.All(symbolQuotes.GroupBy(quote => (quote.Time, quote.TotalsStatus)), sameSecond => Assert.Single(sameSecond));

                // a new quote can come before the heartbeat for the second before it, which then is not needed; before a heartbeat no second is missing
                Assert.All(
                    symbolQuotes.DistinctBy(quote => quote.Time).Zip(symbolQuotes.DistinctBy(quote => quote.Time).Skip(1)),
                    pair => Assert.InRange(pair.Second.Time - pair.First.Time, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(pair.Second.IsHeartbeat ? 1 : 2)));
            }

            // a heartbeat's totals can be a second ahead of its time
            await this.AssertTotalsAreThoseOfTheBarsAsync(quotes.Where(quote => quote.RequestedSymbol == Symbol && !quote.IsHeartbeat).ToList(), QuoteGranularity.OneSecond);
        }

        [SkippableFact]
        public async Task Stream_LastResetAfterTheWeeklyRestart_HasTheTotalsOfAllBarsSince()
        {
            this.SkipIfNoApiKey();

            // the longest replay the gateway gives, of the whole week so far: it keeps nothing from before its restart, on Saturday at 08:15 UTC
            List<Quote> quotes = await this.ReadStreamAsync(new QuoteStreamOptions { TotalsResets = OnSaturdays(9) });

            Assert.All(quotes.Where(HasTotals), quote => Assert.Equal(DayOfWeek.Saturday, quote.VolumeSince.Value.DayOfWeek));
            await this.AssertTotalsAreThoseOfTheBarsAsync(quotes, QuoteGranularity.OneSecond);
        }

        [SkippableFact]
        public async Task Stream_LastResetBeforeTheWeeklyRestart_TellsThatTheTotalsAreUnavailable_AndTheQuotesGoOn()
        {
            this.SkipIfNoApiKey();
            DateTime now = DateTime.UtcNow;
            Skip.If(now.DayOfWeek == DayOfWeek.Saturday && now.Hour < 9, "The gateway may not have restarted yet this week, and then it still has the bars.");
            List<QuoteSubscriptionFaultedEventArgs> faults = new List<QuoteSubscriptionFaultedEventArgs>();

            List<Quote> quotes = await this.ReadStreamAsync(
                new QuoteStreamOptions { TotalsResets = OnSaturdays(0) },
                configureStream: stream => stream.SubscriptionFaulted += (sender, eventArgs) => faults.Add(eventArgs));

            QuoteSubscriptionFaultedEventArgs fault = Assert.Single(faults);
            Assert.Equal(Symbol, fault.RequestedSymbol);
            this.output.WriteLine(fault.Fault + ": " + fault.Message);
            Assert.DoesNotContain(quotes, HasTotals);
            Assert.Equal(QuoteTotalsStatus.Unavailable, quotes.Last().TotalsStatus);
            Skip.If(!quotes.Any(quote => quote.HasQuote), "No quote came, so the market is closed.");
            Assert.True(quotes.Count(quote => quote.HasQuote && quote.TotalsStatus == QuoteTotalsStatus.Unavailable) > 1, "The quotes go on without totals.");
        }

        [SkippableFact]
        public async Task Stream_ConnectionCut_ReconnectsToTheSameContract_AndMissesNoTrade()
        {
            this.SkipIfNoApiKey();
            using GatewayRelay relay = new GatewayRelay("glbx-mdp3.lsg.databento.com");
            List<LiveConnectionStatusChangedEventArgs> statusChanges = new List<LiveConnectionStatusChangedEventArgs>();
            bool isCut = false;

            List<Quote> quotes = await this.ReadStreamAsync(
                new QuoteStreamOptions(),
                options =>
                {
                    options.GatewayHost = "127.0.0.1";
                    options.GatewayPort = relay.Port;
                    options.AutoReconnect = true;
                },
                stream => stream.ConnectionStatusChanged += (sender, eventArgs) => statusChanges.Add(eventArgs),
                quote =>
                {
                    if(!isCut && HasTotals(quote))
                    {
                        isCut = true;
                        relay.Cut();
                    }
                });

            Assert.Equal(new[] { LiveConnectionStatus.Connected, LiveConnectionStatus.Disconnected, LiveConnectionStatus.Connected }, statusChanges.Select(change => change.Status));
            Assert.True(statusChanges[1].IsReconnecting);
            Assert.Single(quotes.Select(quote => quote.InstrumentId).Distinct());
            int firstTotals = quotes.FindIndex(HasTotals);
            int pendingAgain = quotes.FindIndex(firstTotals, quote => quote.TotalsStatus == QuoteTotalsStatus.Pending);
            Assert.True(pendingAgain > firstTotals, "The totals are worked out anew after the reconnect.");
            await this.AssertTotalsAreThoseOfTheBarsAsync(quotes.Skip(pendingAgain).ToList(), QuoteGranularity.OneSecond);
        }

        [SkippableFact]
        public async Task Feed_KeepsTheLatestQuote_WithItsTotals()
        {
            this.SkipIfNoApiKey();
            await using DatabentoLiveQuoteFeed feed = new DatabentoLiveQuoteFeed(new DatabentoLiveOptions { ApiKey = this.ApiKey }, new QuoteOptions());
            using CancellationTokenSource timeLimit = new CancellationTokenSource(TimeLimit);
            try
            {
                await feed.ConnectAsync(Datasets.GlbxMdp3, timeLimit.Token);
                await feed.SubscribeQuotesAsync(Symbol, timeLimit.Token);
            }
            catch(DatabentoLiveException ex)
            {
                SkipIfNoLiveLicense(ex);
                throw;
            }

            List<Quote> quotes = new List<Quote>();
            for(int i = 0; i < 40; ++i)
            {
                quotes.Add(feed.GetQuote(Symbol));
                await Task.Delay(250, timeLimit.Token);
            }

            Assert.All(quotes, quote => Assert.StartsWith("ES", quote.Symbol));
            Assert.Equal(QuoteTotalsStatus.Ready, quotes.Last().TotalsStatus);
            await this.AssertTotalsAreThoseOfTheBarsAsync(quotes, QuoteGranularity.OneSecond);
        }

        private static TotalsResets OnSaturdays(int utcHour)
        {
            DailyReset[] resets = { new DailyReset(new TimeOnly(utcHour, 0), DayOfWeek.Saturday, DayOfWeek.Saturday) };
            return new TotalsResets("UTC", resets, resets);
        }

        private static bool HasTotals(Quote quote)
        {
            return quote.TotalsStatus == QuoteTotalsStatus.Ready;
        }

        private static (double? Open, double? High, double? Low, long Volume) TotalsOf(Quote quote)
        {
            return (quote.Open, quote.High, quote.Low, quote.Volume.Value);
        }

        /// <summary>
        /// Subscribes the symbol, and another one if given, on a stream and reads its quotes until <see cref="ReadFor"/> after its totals came last, or were given up; a missing live license skips
        /// the test.
        /// </summary>
        private async Task<List<Quote>> ReadStreamAsync(
            QuoteStreamOptions quoteOptions,
            Action<DatabentoLiveOptions> configureOptions = null,
            Action<DatabentoLiveQuoteStream> configureStream = null,
            Action<Quote> onQuote = null,
            string otherSymbol = null)
        {
            DatabentoLiveOptions options = new DatabentoLiveOptions { ApiKey = this.ApiKey };
            configureOptions?.Invoke(options);
            List<Quote> quotes = new List<Quote>();
            await using DatabentoLiveQuoteStream stream = new DatabentoLiveQuoteStream(options, quoteOptions);
            using CancellationTokenSource time = new CancellationTokenSource(TimeLimit);
            configureStream?.Invoke(stream);
            try
            {
                await stream.ConnectAsync(Datasets.GlbxMdp3, time.Token);
                await stream.SubscribeQuotesAsync(Symbol, time.Token);
                if(otherSymbol != null)
                {
                    await stream.SubscribeQuotesAsync(otherSymbol, time.Token);
                }

                await foreach(Quote quote in stream.ReadQuotesAsync(time.Token))
                {
                    if(quote.TotalsStatus != QuoteTotalsStatus.Pending && (quotes.Count == 0 || quotes.Last().TotalsStatus != quote.TotalsStatus))
                    {
                        time.CancelAfter(ReadFor);
                    }

                    quotes.Add(quote);
                    onQuote?.Invoke(quote);
                }
            }
            catch(OperationCanceledException) when(time.IsCancellationRequested)
            {
                // the time is up: the test asserts what came
            }
            catch(DatabentoLiveException ex)
            {
                SkipIfNoLiveLicense(ex);
                throw;
            }

            Assert.Equal(0, stream.DroppedQuoteCount);
            Assert.NotEqual(QuoteTotalsStatus.Pending, quotes.Last().TotalsStatus);
            return quotes;
        }

        /// <summary>
        /// Compares the quotes' totals with those added up from the bars since the same reset. A one-second quote may be a bar behind, when the second's bar came just after its quote; of the other
        /// quotes the last of each second has them all. A quote is left out if it only told that the totals came, since they are then later than the quote's time, as is the last second, which was
        /// not read to its end.
        /// </summary>
        private async Task AssertTotalsAreThoseOfTheBarsAsync(List<Quote> quotes, QuoteGranularity granularity)
        {
            Assert.Contains(quotes, HasTotals);
            List<Quote> compared = quotes.Where(HasTotals).Skip(1).ToList();
            if(granularity != QuoteGranularity.OneSecond)
            {
                compared = compared.GroupBy(quote => quote.Time.Ticks / TimeSpan.TicksPerSecond).Select(second => second.Last()).SkipLast(1).ToList();
            }

            Skip.If(compared.Count == 0, "No quote came after the totals, so the market is closed and there is nothing to compare.");
            Quote last = compared.Last();
            List<OhlcvRecordDbn> bars = await this.ReplayBarsAsync(last.InstrumentId, last.VolumeSince.Value, last.Time);
            List<(double? Open, double? High, double? Low, long Volume)> totals = new List<(double? Open, double? High, double? Low, long Volume)>();
            foreach(OhlcvRecordDbn bar in bars)
            {
                (double? open, double? high, double? low, long volume) = totals.LastOrDefault();
                totals.Add((open ?? bar.Open, high >= bar.High ? high : bar.High, low <= bar.Low ? low : bar.Low, volume + (long)bar.Volume));
            }

            int behind = 0;
            foreach(Quote quote in compared)
            {
                // a bar has the time its second starts at, a one-second quote the time it ends at
                int count = bars.Count(bar => bar.TsEventUtc < quote.Time.UtcDateTime);
                Assert.True(count > 0, "No bar came before " + quote.Time.ToString("O") + ".");
                if(granularity == QuoteGranularity.OneSecond && count > 1 && TotalsOf(quote) == totals[count - 2])
                {
                    ++behind;
                    continue;
                }

                Assert.Equal(totals[count - 1], TotalsOf(quote));
            }

            this.output.WriteLine(compared.Count + " quotes compared with " + bars.Count + " bars, " + behind + " a bar behind.");
        }

        /// <summary>
        /// Replays a contract's one-second bars on a session of its own, those that start before <paramref name="end"/>.
        /// </summary>
        private async Task<List<OhlcvRecordDbn>> ReplayBarsAsync(uint instrumentId, DateTimeOffset start, DateTimeOffset end)
        {
            List<OhlcvRecordDbn> bars = new List<OhlcvRecordDbn>();
            await using DatabentoLiveClient client = new DatabentoLiveClient(new DatabentoLiveOptions { ApiKey = this.ApiKey });
            using CancellationTokenSource timeLimit = new CancellationTokenSource(TimeLimit);
            await client.ConnectAsync(Datasets.GlbxMdp3, timeLimit.Token);
            await client.SubscribeAsync(Schema.Ohlcv1Sec, SymbolTypes.InstrumentId, new[] { instrumentId.ToString(CultureInfo.InvariantCulture) }, start, timeLimit.Token);
            await client.StartAsync(timeLimit.Token);
            await foreach(IRecord record in client.ReadAllAsync(timeLimit.Token))
            {
                if(record is OhlcvRecordDbn bar && bar.TsEventUtc < end.UtcDateTime)
                {
                    bars.Add(bar);
                }
                else if(record is SystemRecordDbn system && system.Code == LiveSystemCode.EndOfInterval && system.TsEventUtc >= end.UtcDateTime.AddSeconds(1))
                {
                    break;
                }
            }

            return bars;
        }
    }
}
