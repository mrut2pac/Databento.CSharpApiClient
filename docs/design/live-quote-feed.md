# Live quotes (`DatabentoLiveQuoteFeed` and `DatabentoLiveQuoteStream`) - design

Status: approved 2026-12-27 and built, except for what "Still to check" below lists. Issue: [#112](https://github.com/mrut2pac/Databento.CSharpApiClient/issues/112).

## Intent

Many programs want a quote, not records: the bid and ask, the last trade, and the open, high, low and volume of the trading day so far. Some market data APIs keep those totals on their side and send
them on subscribing. Databento's Live API sends records only, so each caller has to combine schemas, replay the session so far, and work around the gateway taking a replay start only before the
session starts. Two classes do that work: one keeps the latest quote of every symbol, the other gives a stream of quotes.

## Goals

- Subscribe a symbol at any time and get its quotes at once, with its totals as soon as they are worked out.
- Never give a wrong total: until the totals are complete they are `null`.
- A symbol added later, or its replay failing, does not disturb the symbols already subscribed.
- `DatabentoLiveClient` stays one gateway session, for callers who want records. Its only change is a new `Disconnected` event beside its `Reconnected`, which its callers lack.
  The feed does not use it: it reads the client itself, and so sees a loss first.

Not goals: every past trade of a symbol added late, order books, venue calendars, and totals that match another vendor's to the lot.

## What the caller writes

There are two classes, for two needs. In what follows, "the feed" is either.

`DatabentoLiveQuoteFeed` keeps the latest quote of each symbol, for a caller who looks at a price when it needs one. Nothing has to be read:

```csharp
await using DatabentoLiveQuoteFeed quoteFeed = new DatabentoLiveQuoteFeed(
    new DatabentoLiveOptions { ApiKey = apiKey },
    new QuoteOptions()); // quotes every second, with the totals reset as the dataset's venue does
await quoteFeed.ConnectAsync(Datasets.GlbxMdp3);
await quoteFeed.SubscribeQuotesAsync("ESH7");

Quote quote = quoteFeed.GetQuote("ESH7"); // from any thread, at any time, without waiting
```

`DatabentoLiveQuoteStream` gives the quotes one after another, for a caller who acts on every update:

```csharp
await using DatabentoLiveQuoteStream quoteStream = new DatabentoLiveQuoteStream(
    new DatabentoLiveOptions { ApiKey = apiKey },
    new QuoteStreamOptions { Granularity = QuoteGranularity.EveryTrade });
await quoteStream.ConnectAsync(Datasets.GlbxMdp3);
await quoteStream.SubscribeQuotesAsync("ESH7");

await foreach(Quote quote in quoteStream.ReadQuotesAsync(cancellationToken))
{
    // from any thread, at any time: quoteStream.SubscribeQuotesAsync("NQH7")
}
```

They are two classes since one that did both would fill queues nobody reads for a caller who only asks for the latest quote. What they share is in their base class, `DatabentoLiveQuoteSource`, which cannot be
extended outside the library, and in one internal background loop.

| Member of both | Does |
|---|---|
| The constructor (live options, quote options) | Checks and copies both, so later changes to them do not reach the feed. The quote options hold for every symbol. |
| `ConnectAsync(dataset)` | Connects and starts the session. There is no separate start call. |
| `SubscribeQuotesAsync(symbol)` | Adds one contract, by its own symbol (`ESH7`) or a continuous one (`ES.v.0`), and returns once the contract is known. A symbol that does not resolve throws (`LiveFailureReason.SymbolNotResolved`), as does one subscribed already. |
| `UnsubscribeQuotesAsync(symbol)` | Removes it, by the symbol it was subscribed with. |
| `ReconnectAsync()` | Opens a new session and subscribes every symbol again, for a caller who reconnects by hand. |
| `Dataset` | The dataset, or `null` before the first connection. |
| `ConnectionStatus` | The main session's status now, `Connected` or `Disconnected`. Any thread may read it. |
| `ConnectionStatusChanged` | Raised when it changes, with the new status and, for a loss, the reason. |
| `SubscriptionFaulted` | A contract is gone after a reconnect, or a symbol's totals could not be worked out, with the reason. Quotes of the latter go on without totals. |

| Member of one | Does |
|---|---|
| `DatabentoLiveQuoteFeed.GetQuote(symbol)` | The symbol's latest quote. It never waits, and throws for a symbol that is not subscribed. |
| `DatabentoLiveQuoteStream.ReadQuotesAsync()` | The one stream of quotes, one reader at a time. Canceling it only stops the reading: the session goes on, and the quotes can be read again. |
| `DatabentoLiveQuoteStream.DroppedQuoteCount` | How many quotes were dropped because the caller did not keep up; see The queues. |

Each asynchronous call but `ReadQuotesAsync` has a synchronous form.

Events are raised by the background loop, so a handler should return quickly, and must not wait for a call of the feed, which the loop could not answer meanwhile. No caller could catch an exception a handler
throws there, so it is ignored.

### Losing the connection

The caller chooses who reconnects, with `DatabentoLiveOptions.AutoReconnect`, `false` by default as in `DatabentoLiveClient`:

| `AutoReconnect` | On a loss | Then |
|---|---|---|
| `true` | `ConnectionStatusChanged` with `Disconnected` | The feed reconnects and raises `Connected`; a read goes on waiting meanwhile. When the attempts run out, or an attempt's failure is not worth retrying, `Disconnected` is raised again, with `IsReconnecting` `false`, and it is as with `false`. |
| `false` | `ConnectionStatusChanged` with `Disconnected` | The caller calls `ReconnectAsync` when it wants to, which raises `Connected`. A read gives the quotes still queued and then throws the failure; after `ReconnectAsync` it can be started again, and one that had not come to the failure yet goes on. |

- `ReconnectAsync` is one call: the feed keeps its symbols, so it subscribes them itself. It throws while the feed is connected or is reconnecting by itself.
- The feed reconnects with a new `DatabentoLiveClient` for each session rather than with the client's own `AutoReconnect`, which would subscribe a continuous symbol again and might get another contract.
- A symbol subscribed while the feed reconnects by itself waits for the new session. With no session, and none on its way, subscribing throws.
- During an outage `GetQuote` goes on giving the last quote. `ConnectionStatus` and the quote's `Time` tell how old it is.
- Either way the totals are rebuilt as on subscribing.
- `Disconnected` is raised as soon as the loss is noticed, before any wait, and once for each outage, not for each attempt; only giving up is told of too. A caller can mark its quotes as stale, or turn to another source.
- The event's data are `Status`, `Failure` (`null` for `Connected`), `IsReconnecting`, whether the feed goes on to reconnect by itself, and `LastHeardAt`, when the main session was last heard from. The property changes before the event is raised. `Dispose` raises none.
- The second session has no part in it: losing it stops no quotes, and it is tried again by itself whatever `AutoReconnect` says.
- A closed connection is noticed at once. One that only goes silent is noticed after the heartbeat interval and 5 seconds, 35 s by default; `DatabentoLiveOptions.HeartbeatInterval` can be set as low
  as 5 s, which makes it 10 s.
- The background loop reads the session all the time, so a loss is noticed whether or not the caller is reading.

### One symbol, one contract

- The feed takes a symbol as it is, without a symbol type, and tells a continuous one by its form, `ROOT.c.0` (or `n` or `v`, and another rank). A parent (`ES.FUT`) or `ALL_SYMBOLS` throws
  `ArgumentException`, since a quote is of one contract.
- No resolve call is needed: the live gateway takes a continuous symbol and answers with a mapping record that has the contract's instrument ID and raw symbol.
- From then on the feed goes by that instrument ID: the second session replays it, and a reconnect subscribes it. So the quotes, the totals and a reconnect are always of the same contract.
- The contract is fixed until the caller unsubscribes and subscribes again, so it never changes in the middle of a running subscription. A caller who wants the next month on a roll subscribes again
  when the totals are reset.
- `ESH7` and `ES.v.0` may both be subscribed and be the same contract. The gateway sends each record once, however many subscriptions cover it (checked live 2026-12-23), and the feed keeps one state
  for the contract. It gives each update once for each symbol subscribed, the same but for `RequestedSymbol`, so a caller finds the quotes under the symbol it asked for.
  - The second of them needs no replay: it takes over the contract's totals as they are.
  - Unsubscribing one of them only stops its quotes. The gateway is told once the last is unsubscribed, since taking `ESH7` off there ends an `ES.v.0` subscription as well.
- Checked live 2026-12-25: `ES.v.0`, `ES.c.0` and `NQ.v.0` added to a started session were mapped to `ESH7`, `ESH7` and `NQH7`, and an instrument ID was taken on a started session and in a replay.

### `Quote`

An immutable snapshot, a new one whenever a record changes it:

- `RequestedSymbol`, as it was subscribed (`ES.v.0`); `Symbol`, the contract's own (`ESH7`); `InstrumentId`; `Time`
- `Bid`, `BidSize`, `Ask`, `AskSize`, `Last`, `LastSize`; `null` for a side nobody quotes
- `IsHeartbeat`, `true` for the last quote given again since no new one came; see Quote heartbeats
- `HasQuote`, `false` while neither a bid, an ask nor a last trade has come for the symbol; see No quote yet
- `Open`, `High`, `Low` and `PriceTotalsSince`, the reset they count from; `Volume` and `VolumeSince`, the same for the volume
- `TotalsStatus`: `NotRequested`, `Pending`, `Ready` or `Unavailable`. `Volume` is `null` unless it is `Ready`. Open, high and low are also `null` until the first trade since the reset, when the volume
  is 0.

### No quote yet

The gateway sends nothing for a contract that is not quoted, so on a weekend or a holiday a caller would hear nothing at all. So the first quote of a symbol comes as soon as its contract
is known, with `HasQuote` `false` and `Bid`, `Ask` and `Last` `null`. Another follows when the totals are ready, and may have the last session's while there is still no bid or
ask. With `WaitForTotals` only that one comes. `GetQuote` so has a quote to give as soon as `SubscribeQuotesAsync` has returned.

- While the market is open the first real quote replaces it, within about a second for an active contract.
- `HasQuote` `false` means that there is neither a bid, an ask nor a last trade, normally since none has come yet, and not that the market is closed: the feed has no calendar of
  market hours, and needs neither one nor a timer for this.
- A quote from before the close is not rebuilt. It could be, from a replay of `bbo-1m`, but only for 24 hours after it, and that took 9 s for two contracts. It can be added later.

### `QuoteOptions`

Given to the constructor, so every symbol of a feed follows the same rules, and whoever reads its quotes knows which:

- `Granularity`, `OneSecond` by default, says how often a symbol's quote comes; see the table in How it works.
- `IncludeTotals`, `true` by default. `false` gives quotes without totals, and no second session is needed.
- `TotalsResets`, an `ITotalsResets`, says when the totals start again from nothing. Left `null`, the dataset's default is used. See When the totals are reset.

`QuoteStreamOptions` adds three for the stream:

- `MaxQueuedQuotesPerSymbol`, 1,000 by default, is how many quotes of one symbol wait for a caller that does not keep up; see The queues. `1` gives always the latest, `null` sets no limit.
- `WaitForTotals`, `false` by default, says what happens while the totals are `Pending`:
  - `false`: quotes flow at once, without totals until they are ready.
  - `true`: the symbol's quotes are held back until its totals are ready. The first one given is then the latest, not the backlog. It is the same after a reconnect, while the totals are rebuilt.
    Should the totals turn out `Unavailable`, the quotes start without them, after `SubscriptionFaulted`, rather than never. Without `IncludeTotals` there is nothing to wait for, so the constructor throws.

- `QuoteHeartbeatInterval`, `null` by default, gives a symbol without a new quote for that long its last one again, marked as a heartbeat; see Quote heartbeats.

So a caller of the stream has three choices: quotes only, quotes at once with the totals following, or quotes only once they are complete. `GetQuote` needs no such option: the quote's `TotalsStatus` says
whether its totals are complete.

There is no option for precision. The totals are never more than about a second behind, and a choice between more and less right totals would only add a way to get them wrong.

The feed takes the connection's settings from `DatabentoLiveOptions`, but not `ReconnectReplay` and `ReconnectSnapshot`, which are about records, since it rebuilds its totals its own way, nor, with
`EveryChange` or `QuoteHeartbeatInterval`, `SlowReaderBehavior`, which it then sets itself.

### When the totals are reset

A total counts everything since its last reset, and has no end: it goes on until the next one. The open, high and low have their own resets, and the volume its own. The caller only lists the times, and the feed does the rest:

```csharp
public interface ITotalsResets
{
    TimeZoneInfo TimeZone { get; }
    IReadOnlyList<TimeOnly> GetPriceResets(DateOnly date);  // open, high and low: the resets of that date, none on a day without
    IReadOnlyList<TimeOnly> GetVolumeResets(DateOnly date); // the same for the volume
}
```

`TotalsResets` implements it from times of day in a time zone, each with the first and last day of the week it applies to. The ready-made ones are static properties of it, and a caller who needs something else makes another:

```csharp
new TotalsResets("America/New_York",
    priceResets: new[] { new DailyReset(new TimeOnly(4, 0), DayOfWeek.Monday, DayOfWeek.Friday), new DailyReset(new TimeOnly(9, 30), DayOfWeek.Monday, DayOfWeek.Friday) },
    volumeResets: new[] { new DailyReset(new TimeOnly(4, 0), DayOfWeek.Monday, DayOfWeek.Friday) })
```

| Ready-made | Open, high, low reset at | Volume reset at | Default for |
|---|---|---|---|
| `TotalsResets.CmeGlobex` | 17:00 Chicago, Sunday to Thursday | the same | `GLBX.MDP3` |
| `TotalsResets.UsEquities` | 04:00 and 09:30 New York, Monday to Friday | 04:00 | the US equities datasets |
| `TotalsResets.UsEquitiesOvernight` | 21:00 New York, Sunday to Thursday, then as `UsEquities` | 21:00 | `OCEA.MEMOIR` |
| `TotalsResets.UsOptions` | 20:15 New York, Sunday to Thursday, and 09:30, Monday to Friday | 20:15 | `OPRA.PILLAR` |
| `TotalsResets.UsIndices` | 00:00 and 09:30 New York, Monday to Friday | the same | `DBIX.CORE` |
| `TotalsResets.UtcMidnight` | 00:00 UTC, every day | the same | every other dataset, such as those of ICE and Eurex |

- All are in the first version, since they are only lists of times. The feed itself still takes `GLBX.MDP3` alone, so the others wait for their datasets, and are checked against real data then.
- The default is chosen in `ConnectAsync`, where the dataset is known. It is there to work without settings, not to suit every product: `UtcMidnight` is the day of Databento's own daily bars, and serves
  any dataset without a better one. A caller who needs something else passes its own.
- `UsEquitiesOvernight` follows the overnight session that Nasdaq, NYSE Arca and others have had since 2026-12-06, when the consolidated tape's trading day began to start at 21:00.
- `UsOptions` serves equity and index options alike, which come in one dataset and so may be on one feed. Index options (SPX, XSP, VIX) trade from 20:15 the evening before; the equity options that
  trade before the open do so from 07:30, and nothing of theirs trades between 20:15 and then. So the same resets are right for both.
- `UsIndices` has midnight so that values from before the open count in the new day, whenever an index starts. An index has no volume.

So with `UsEquities` a stock has:

| Time | Open, high, low | Volume |
|---|---|---|
| 08:00 | of the pre-market so far, since 04:00 | since 04:00 |
| 11:00 | since 09:30 | since 04:00 |
| 17:00 | since 09:30, with the trades after the close | since 04:00 |

- A date without resets keeps the totals: Friday's stay over the weekend. `TotalsResets` knows no holidays, so on one the totals are reset and stay empty until something trades: on 2026-12-25 `CmeGlobex` counts from the evening before and has
  nothing, while a calendar without that reset gives the session of 2026-12-24. A caller who minds
  implements the interface with its own calendar and returns no times for a holiday.
- `CmeGlobex` serves the products that close for the weekend; one that opens later than 17:00 only has no bars before it does. It does not serve those that trade around the clock, as the
  cryptocurrency futures have since 2026-05-29: they stop for two minutes at 16:00 Chicago time and trade over the weekend. They need resets, and so a feed, of their own.
- A reset has to be at a whole second, since bars cannot be split; the feed refuses another time. One that the clocks skip in spring counts at the first time after the gap, and one that comes twice in
  autumn counts the first time.

A stock's totals can differ from the consolidated tape's. There, trades after the close count in the volume but not in the high and low, and trades such as odd lots are left out of the high and low
too, which a bar does not show. And a dataset covers certain venues only: the volume of `XNAS.ITCH` is Nasdaq's own.

### One implementation, options for the whole feed

- Granularity has to be the feed's in any case: a quote for every trade needs `tbbo` and one for every change needs `mbp-1`, and one session cannot have both, since their records cannot be told apart.
- Connecting, the replay, the totals, reconnecting and the resets are the same at every granularity. What differs is the quote schema and how live updates feed the totals, so that
  is one internal piece, chosen by the option, and not a class of the public API for each.
- A caller who wants two behaviors makes two feeds. Each is a session of its own, and a second one while it replays.
- Should one symbol ever need its own setting, `SubscribeQuotesAsync` can get an optional argument without breaking callers. Moving options the other way would break them.

## How it works

### The schemas

| `Granularity` | A quote comes | Bid and ask from | Last trade from | Totals, once ready, from |
|---|---|---|---|---|
| `OneSecond` (default) | with every `bbo-1s` record, at most once a second | `bbo-1s` | `bbo-1s` | `ohlcv-1s` |
| `EveryTrade` | on every trade | `tbbo` | `tbbo` | `tbbo`'s trades |
| `EveryChange` | on every trade and every change of the best bid and ask or their sizes | `mbp-1` | `mbp-1`'s trades | `mbp-1`'s trades |

- The past always comes from a replay of `ohlcv-1s`, whatever the granularity, so there is one replay to get right.
- There is no `OneMinute` from `bbo-1m`: the totals would still need `ohlcv-1s`, so it would save little, and a caller can take the latest `OneSecond` quote each minute. It can be added later.
- With `OneSecond` a `bbo-1s` record gives the quote, with the totals as they are then. An `ohlcv-1s` bar only updates the totals and gives no quote of its own to the stream, while `GetQuote` has the new
  totals at once. The feed does not need the end-of-interval records for this, only in a replay and for quote heartbeats.
- With `EveryTrade` and `EveryChange` the live trades go into the totals themselves, so the high is never below the last trade, as it could be for up to a second with bars.
- With `EveryTrade` the bid and ask are those just before the trade, and stay so until the next one: for a quiet contract they may be old, and nothing comes before its first trade. A caller who needs
  the bid and ask at all times takes `OneSecond` or `EveryChange`.
- `EveryChange` needs `mbp-1` alone, which has every trade too, so trades and changes of the bid and ask come in one order.
- With `EveryChange` the feed sets `SlowReaderBehavior` to `Warn` itself, whatever the caller's options say. Unset, the gateway skips `mbp-1` records for a reader that falls behind, and a skipped trade
  would make the volume wrong. With `Warn` it keeps every record, and a feed that is behind is late instead.
- With the others the caller's setting holds, since no total depends on it: the gateway never skips `tbbo` or `ohlcv-1s`, and a skipped `bbo-1s` quote is put right by the next one. The exception is
  `QuoteHeartbeatInterval`, with which it is `Warn` too: a contract whose record was skipped would be taken for unchanged, and its old quote given as the current one.
- An `ohlcv-1s` bar covers its own second only, so the feed adds the bars up: the open is the first bar's, the high and low are the extremes of all, the volume is the sum. A second
  without trades has no bar and adds nothing. An invented example:

| Bar | High | Low | Volume | Session high / low | Session volume |
|---|---|---|---|---|---|
| 18:00:00 | 100.50 | 100.00 | 40 | 100.50 / 100.00 | 40 |
| 18:00:01 | 100.75 | 100.25 | 25 | 100.75 / 100.00 | 65 |
| 18:00:03 | 100.25 | 99.75 | 10 | 100.75 / 99.75 | 75 |

### Quote heartbeats

The gateway sends no `bbo-1s` record for a second in which a contract had no trade and no change of its bid and ask. A caller that takes a quote of some age for stale would then mistake a quiet
contract for a problem. With `QuoteHeartbeatInterval` a symbol without a quote for that long gets its last one again, and then again each interval, with `IsHeartbeat`, a new `Time` and the totals as
they are then.

- It has the last quote's values and not only a time, so a caller that only wants a current quote takes it like any other, and one that minds the difference looks at `IsHeartbeat`. With only a time
  every reader would have to look first, and a second type of message would change every reader's loop.
- It is each symbol's own: one for the whole stream would never come while another symbol trades, and would tell nothing of the quiet one.
- It goes by the end-of-interval records, which come every second also while the market is closed, and not by the gateway's heartbeats or a timer: those only say that the connection is alive, while
  these say that everything of a second was sent, so a contract without a record did not change.
- Each schema has its own, and with totals there are two each second, which only their text tells apart. The one for `ohlcv-1s` can come before the second's quotes, so an end does not say that the
  quotes of its own second have come, but it does say so of the second before. So a heartbeat is as of the second before, and the other schema's end finds none due any more: neither counting them nor
  reading their text is needed.
- An invented example, with an interval of 5 seconds: CL has a quote at 10:00:00 and then none. The first end of 10:00:06 gives a heartbeat as of 10:00:05, that of 10:00:11 one as of 10:00:10.
- A new quote that comes before that end puts the heartbeat off, since it is the more current one. So with an interval of 1 second not every second has a quote or a
  heartbeat, but two in a row never lack one.
- It would go wrong only should a second's quote come after another schema's end of the next second. In a live check a second's bar and its quote were at most 45 ms apart.
- Without a session there are no such records, so no heartbeat comes during an outage. A new session starts without a quote, so one from before never comes again.
- A symbol without a bid, an ask and a last trade gets none. On a closed market the last quote before the close goes on being given: the feed has no calendar, and it still is the latest.
- The interval is at least a second, and needs `OneSecond`: `tbbo` and `mbp-1` have no intervals, so the constructor throws with the others. `GetQuote` has no such option, since it gives the last
  quote at any time.
- Its totals are the latest, as in any quote, so they can already have the bar of the second after its `Time`, which often comes just before the end that gives the heartbeat.
- Heartbeats are queued like any other quote, and count toward `MaxQueuedQuotesPerSymbol`. In a full queue one can displace the quote it repeats, so a reader that slow can get
  a change with a heartbeat first.

### The background loop

One loop, started by `ConnectAsync`, reads the main session and owns everything the feed knows: the contracts, the symbols, the totals and the session itself. Nothing else changes them, so they need no
locks.

- Subscribing, unsubscribing and reconnecting are requests to the loop, which it takes in the order they came; the call waits for its answer.
- The second session is read on the thread pool, so adding up a day's bars does not hold up the quotes. Its totals are handed to the loop when they are done.
- An update is applied when it arrives, and each quote is made then. Queuing the gateway's messages and applying them in `ReadQuotesAsync` was considered: `GetQuote` would then be as late as the reader, and
  dropping a message would mean applying it first.
- The latest quote of each symbol, which `GetQuote` reads, and the stream's queues are all that other threads share with the loop.
- The loop never waits for the caller. If it did, it would see neither a loss nor the answer to a subscription meanwhile, and the gateway would fall behind.

### The queues

The stream has a queue for each symbol. The loop adds each quote to its symbol's, and `ReadQuotesAsync` takes them out.

- **A full queue drops its own oldest quote.** So a busy symbol never displaces a quiet one's quotes, and the newest quote of every symbol is always there to be read. Every quote is complete in itself, so what is
  lost is only the steps between: the volume, high and low of the next one still count every trade. `DroppedQuoteCount` counts them.
- **The reader gets the quote that arrived first**, of all symbols. The loop numbers the quotes as it queues them, and a read compares the numbers at the front of the queues. The order is that of a single queue.
  `Time` would not do: two symbols can have the same, and a quote given again because its totals are ready has that of the one before.
- A quiet symbol's new quote therefore comes after the older ones of a busy symbol, but those are at most `MaxQueuedQuotesPerSymbol`.
- A caller that stays too slow is always about one full queue behind: with 1,000 quotes and 500 a second, two seconds. A smaller maximum keeps it closer.
- Quotes queue from the subscription on, also before the first read and between two reads. Unsubscribing discards the symbol's queue.
- A quote is estimated at 250 bytes, so 100 symbols with full queues of 1,000 take about 25 MB.

Taking turns between the symbols was considered. It gives a quiet symbol its turn sooner, but while the caller is behind the quotes would no longer be in order across symbols.

**Later, for very many symbols.** Each read looks at the front of every queue, which is nothing for a hundred symbols but adds up for thousands, such as an option chain. A min-heap that holds the queues
themselves, ordered by the arrival number at the front of each, finds the next quote at once:

- Reading takes the first quote of the queue at the top, which then sinks to its new place, or leaves the heap once it is empty. A symbol's first waiting quote puts its queue in.
- Dropping a quote changes the front of its queue to a later one, so that queue sinks too. Only the one queue moves, in O(log n), if it knows its place in the heap; .NET's `PriorityQueue` does not keep
  that, so the heap would be a small one of our own.
- The heap holds queues and not quotes: a quote taken out of its queue to stand in the heap could no longer be dropped, and with a maximum of 1 the caller would get it before the latest.

It changes nothing for the caller, so it can come when it is needed.

### The bars from before the subscription

The gateway ends a started session that is sent a subscription with a start, so past bars come from a second, short session:

1. Subscribe the granularity's schemas on the main session, without a start. Quotes flow at once, with `TotalsStatus.Pending`, or are held back with `WaitForTotals`.
2. When the gateway has sent a mapping record for each of them, set the cut: the first whole second after the last one's time, plus one second to spare.
3. A second session replays `ohlcv-1s` from the last reset, the earlier of the two if they differ, and runs on past the end of the replay until the gateway's end-of-interval record reaches the cut. Then it is closed.
4. Bars that start before the cut are taken from the second session. From the main one come the bars that start at the cut or later, or the trades received at it or later. They are
   added up from the start, so none has to be kept.
5. When step 3 is done, the replayed totals are joined with the live ones: the open is the replayed one, or the live one without any, the high and low are the extremes of both, the volume is the sum.

A reset can come while the replay runs. The live totals then start again, as at any time: nothing from before the last reset counts. The replayed totals count from an earlier reset, so they are dropped, for the
prices and the volume apart, since those can have different resets. Either way the totals are complete. Without a replay, as after a failed one, each kind is complete only from its next reset on.

A trade is placed by its receive time, `ts_recv`, and not by its event time, since that is how Databento makes the bars. Checked on an hour of ES and NQ: grouped by `ts_recv`, the trades gave all 6,739
bars exactly; grouped by `ts_event`, 16 bars were different.

Invented example: mapped at 11:00:05.3, so the cut is 11:00:07. The second session gives every bar up to and including 11:00:06, the main session 11:00:07 and later. No bar can count twice
or be missed, without comparing records, and the bar in progress on subscribing comes whole from the replay.

Every subscription goes this way, the first ones too, so there is one path to test. One second session runs at a time; symbols added while it runs share the next one. It starts one second after the
first symbol that needs it and takes every symbol added by then, so that symbols subscribed one after another share it. That delays their totals by a second, and never the quotes. The feed so never has
more than two sessions open, of the 10 a team has for each dataset on the Standard plan.

### What the feed takes from the gateway's records

Only typed fields: the kind of record, its code, its time, its instrument ID and, in a mapping record, the symbol as it was sent. The texts of system and error records are written for people. They are no
part of DBN, and Databento can change them at any time, so the feed does not read them. Nor does `DatabentoLiveClient` under it, but for the reason it gives for a missing license and for a heartbeat without a
code.

| The feed needs to know | It goes by | Not by the text |
|---|---|---|
| That a subscription is in effect, since when, and for which contract | The mapping records, one for each request: the symbol sent, the instrument ID and the time | `Subscription request 0 for ...` |
| That a second's records have all come | The code `EndOfInterval` and the time | `End of interval for bbo-1s` |
| That a symbol does not resolve | The code `SymbolResolutionFailed`, while only that symbol's requests are unanswered | `Failed to resolve symbol: ...` |

- The `ohlcv-1s` request is sent before that for the quotes, so the contract is known before its first quote record.
- A contract counts as known only once every request was mapped. A record left from an earlier subscription so cannot be taken for one of a symbol that was unsubscribed and subscribed again.
- The error record for an unknown symbol has a code but no field for the symbol. So the loop subscribes one symbol at a time, and sends the next once each request of this one was answered, with a mapping or an
  error: an error in between can only be this symbol's. A subscription costs one round trip.
- After a reconnect all contracts are subscribed at once, by instrument ID, and the feed again waits until every request was answered. Those without a mapping are then the ones that failed.
- Should an answer not come within 10 seconds, those without a mapping count as failed too, except after a reconnect when no error came either: the gateway is then slow or stuck, which says nothing about the
  contracts, so the session is given up like a lost one and the feed keeps its symbols. The gateway's errors are passed on in the exception or the event's message, for people to read.
- A replay goes by the mapping records too. A contract without one gets `Unavailable`, so that missing bars do not pass for a day without trades.
- Resolving the symbols with the Historical API first was considered. It would tell at once, but adds a second service that can fail, or disagree with the gateway.

### A reset

For each of the two kinds the feed keeps the last reset and the next one. To find the last, it asks the caller's object for today's times, then yesterday's, and so on until a date has one, since weekends
and holidays have none. On an ordinary day that is within 24 hours; over a weekend it is three days, from Thursday evening to Sunday evening for CME Globex, and a holiday can add one or two. It looks
back 7 days at most, and the gateway keeps bars no longer than that. `TotalsResets` needs at least one time of each kind, or its constructor throws. A caller's own `ITotalsResets` without any in 7 days makes
`ConnectAsync` throw.

- When a bar, trade or quote has a time at or after the next reset, those totals start again from nothing, that reset becomes the last, and the one after it is looked up. The feed has everything since,
  having listened from before it. The two kinds are apart: at 09:30 a stock's open, high and low start again while its volume goes on.
- It goes by the records' own time and not the computer's clock, which may be off, and records come a little late. A bar or trade from before a reset that arrives after it does not count in the totals
  that were reset, but still does in the others.
- A replay, on subscribing and after a reconnect alike, starts from the last reset at that moment, never from the one the feed had first. If the two kinds differ, it starts from the earlier, and each bar
  counts only in the totals whose last reset is not after it. Invented example: a stock's feed reconnects at 10:00. The replay starts at 04:00; every bar counts in the volume, and those from 09:30 on
  also in the open, high and low.
- So a reset missed while disconnected needs nothing more, and one that comes during a replay is met by the bars in their order like any other.

`TotalsStatus` is for both together. After a failed replay it stays `Unavailable`, with all totals `null`, until both have been reset, and is then `Ready`.

### Failures

| What happens | Result |
|---|---|
| The main session drops | `Disconnected`, then the feed or the caller reconnects, as above. Every total goes back to `Pending` and is rebuilt by the same steps. |
| The second session drops or cannot connect | It is tried again from the start, with the attempts and delays `DatabentoLiveOptions` sets. Its bars count only once it is done, so a half-read replay leaves nothing behind. |
| The attempts run out, or the start is refused | `SubscriptionFaulted`, and `Unavailable` until both kinds of totals have been reset. Quotes go on. |
| The last reset was before the gateway's weekly restart, on Saturday morning | The gateway no longer has the bars and refuses the start, as above. So from then until the reset on Sunday evening, Friday's totals are not to be had. |
| The gateway keeps to the documented 24 hours for bars too, one day | The same. It would be noticed only when the last reset is older than that, on weekends and holidays. |
| A symbol does not resolve | `SubscribeQuotesAsync` throws. The other symbols go on. |
| A contract is gone after a reconnect | `SubscriptionFaulted`. The other symbols go on. |
| The stream's caller does not keep up | The oldest quotes of each full queue are dropped and counted. The totals stay right. |
| Unsubscribed during its replay | Its bars are ignored; the second session is closed if no other symbol needs it. |

## Known limits

- A symbol's totals are seen to be reset with its next quote, not at the reset's exact time. Without `QuoteHeartbeatInterval` the feed does not make a quote of its own then: most symbols have an update
  soon after, and one can be added later if it is ever needed. A caller can tell from `PriceTotalsSince` and `VolumeSince` which reset a quote's totals count from.
- The bars cover the electronic session only, so block trades are not in the volume.
- With `OneSecond` a quote and its totals may differ by a second, since they come from separate records. If a second's bar comes after its `bbo-1s` record, the stream has its trades in the next quote, which
  for a quiet contract, or after the last trade before the close, may take a while; with `QuoteHeartbeatInterval` the heartbeat has them. `GetQuote` has them as soon as the bar is there.
- The two sessions may stamp a trade with a slightly different `ts_recv`. One right at the cut could then count twice or not at all, so the volume may be a few contracts off until the next reset. It can
  happen once for each subscription and does not grow. This is accepted: comparing the sessions at the cut would add more than it is worth.
- An error that comes only after the 10 seconds were up would be taken for the next symbol's. The gateway normally answers at once.
- Exchanges may send test data on Saturdays, which the gateway passes on. The feed cannot tell it from other data, so it shows in the quotes, and in totals that are still `Ready`, until the reset on Sunday
  evening. The client has no schedule of the restarts either: they differ by dataset, can change, and also come unannounced, so reconnecting has to do in any case. A caller who does not need the weekend
  disconnects over it.
- The schemas are those of CME Globex. Options need consolidated ones, such as `cbbo-1s`, and neither options nor equities can be tested without a live license for them, so the first version refuses
  datasets other than `GLBX.MDP3`.

## Checked on the live gateway

2026-12-24, `GLBX.MDP3`, after a session of 19 hours that closed early, timed from `start_session` to the end of the replay; connecting and logging in took 0.5 s more:

| Replayed | Time | Bars | Received |
|---|---|---|---|
| `ohlcv-1s`, two contracts, from the session start (three runs) | 3.1 to 3.3 s | 61,510 | 26.5 MB |
| `ohlcv-1m`, the same (three runs) | 1.1 s | 2,310 | 0.5 MB |
| `ohlcv-1s`, six roots with every month | 4.8 s | 177,535 | 33 MB |
| `ohlcv-1m`, the same | 1.3 s | 7,569 | 0.8 MB |
| `ohlcv-1s`, two contracts, `start=0` | 32 s | 368,405 | 171 MB |
| `ohlcv-1m`, the same | 1.6 s | 10,590 | 3.1 MB |
| Historical API, `ohlcv-1s`, the session, CSV (three runs) | 6 to 14 s | 61,510 | 6.5 MB |
| Historical API, `ohlcv-1m`, the same (three runs) | 6 to 8 s | 2,310 | 0.25 MB |

- Most of what an `ohlcv-1s` replay sends is the end-of-interval record of every second, traded or not.
- The end-of-interval record's time is the interval's end, and it came after that second's bars.
- For both contracts the open, high, low and volume from `ohlcv-1s`, from `ohlcv-1m` and from the `trades` schema were the same, to the lot.
- The replay of a symbol that does not resolve ends like any other.
- `tbbo` and `mbp-1` each held the same trades as the `trades` schema, all 70,340 of an hour, and the license covers both.
- Databento documents a replay of 24 hours at most, and longer ones only for `mbo` and `definition` on `GLBX.MDP3`. The gateway kept to it for `trades`, `tbbo`, `mbp-1`, `bbo-1s` and `bbo-1m`. It gave
  bars from further back: on Friday 2026-12-25 it took a start on Sunday 23:00 UTC, 4.6 days before, and refused earlier ones with "Must be 2026-12-19T08:15:00Z or later", that Saturday.
- On that holiday, with the market closed, a replay from the session's start on 2026-12-23 gave the whole last session, in 4.6 s with `ohlcv-1s`.
- The Historical API's data ended 88 s before the one time it was asked, so a replay would still have to follow.

- An hour of `mbp-1` for the two contracts, 1,437,423 records, came through `DatabentoLiveClient` in 9.6 s, with 0.93 us of processor time a record. Updating the totals and making a new quote took
  about 0.05 us more.
- The most `mbp-1` records of the two contracts within one second were 10,493, in the first two minutes after each of 13 openings of the US stock market (2026-12-07 to 2026-12-23) and after 14:00 on
  2026-12-09 and 08:30 on 2026-12-10, New York time. That is about 10 ms of processor time.

2026-12-25, with the market closed for the holiday:

- Every subscription request that resolves is answered with a mapping record of its own, which has the gateway's time and names the symbol as it was sent: also a second request for the same symbol with
  another schema, another name of a contract already subscribed, and an instrument ID. A symbol that does not resolve gives an error for each schema and no mapping record.
- The end-of-interval record comes every second although nothing trades, once for each schema, also with two names subscribed, with the interval's end as its time, and in a replay without a gap from
  the past to the present. So the cut is reached, and the totals are worked out, on a closed market too.
- The feed itself, with resets that leave out the holiday's, gave the last session's totals for two contracts: about 5 s after subscribing, of which 2 s are the cut's. They were the same after unsubscribing
  and subscribing again and on another feed. A second name of a contract, a name subscribed again while another one held the contract, an unknown symbol, and `ReconnectAsync` after a canceled read did as
  described above.

- How long the totals take varies: over 12 more subscriptions, on two feeds at a time, from 5 to 22 s. The same replay with `DatabentoLiveClient` alone took 5 to 7 s ten times and 15 s once, its records
  coming slowly but without a pause, so it is the delivery that varies and not the feed's own work.

So the past bars come from the live replay. `ohlcv-1s` alone is chosen over `ohlcv-1m` with `ohlcv-1s` for the last minutes: that saves about 2 s for each addition, while quotes flow already, and costs a second
schema and a second boundary to join. It is an internal choice, which can change without the caller noticing.

**Later, for quicker totals.** The replay can take `ohlcv-1m` from the last reset to a whole minute shortly before the cut, and `ohlcv-1s` from there. It is worth it for many symbols, or should several
seconds without totals after a reconnect matter. The tables above say what it saves: about 2 s for two contracts at the end of a session and 3.5 s for six roots with every month, and more when the gateway
sends slowly, since it sends far less. About 2 s stay, for the wait before the replay and for the cut. What it needs:

- The minute to change over at lies far enough back for its bar to be complete. A bar of either schema counts only on its own side of it, so none counts twice or is missed.
- A reset that is not on a whole minute, which a caller's own can be, still takes `ohlcv-1s` from the start.
- To check first on the live gateway: that one session replays the two schemas from different starts, and that the last one-minute bar is there in time.

2026-12-27 and 2026-12-28, ES and NQ while the market traded, 1 to 15 minutes after the open and again seven hours into the session. Eight streams were subscribed late, four of them with `OneSecond` and
two each with `EveryTrade` and `EveryChange`, next to one subscribed before them and to a session of `DatabentoLiveClient` with the `ohlcv-1s` bars since the open:

- The late streams missed no trade and counted none twice, the bar in progress on subscribing and the trades at the cut included. With `EveryTrade` and `EveryChange` the open, high, low and volume after the
  last quote of each second were those of the bars, in all 522 seconds. With `OneSecond` they were in all 586 quotes, 54 of which were one bar behind.
- That is because a second's bar mostly comes before its `bbo-1s` record, but came after it in 152 of 1,440 cases, by up to 45 ms. The next quote then has it, as the known limits say.
- The totals came 2.0 to 2.2 s after the first quote just after the open, and 3.2 to 3.5 s after it seven hours later, once 8.3 s.
- After the connection was cut, the stream reconnected to the same contract, and its new totals were those of the bars.
- A replay from before the weekly restart was refused on Monday too, naming Saturday 08:15 UTC. The totals were then `Unavailable`, `SubscriptionFaulted` told so, and the quotes went on.

- Against Interactive Brokers' data, eight hours into the session: the day's open, high and low were the same for both contracts, and the volumes over the whole minutes differed by one contract for ES and by
  none for NQ. Of 951 minutes 949 had the same open, high and low, and 938 the same volume too; the others were 1 to 3 contracts off, nearly all in neighboring pairs that cancel out, so a trade at the turn
  of a minute was put on its other side.

Not run live: the weekly restart itself, on Saturday at 02:15 Chicago time, when Databento disconnects every client. What the feed then goes through is tested in its parts: attempts that fail, the reconnect, a
replay from before the restart that is refused, and the reset on Sunday.

## Testing

Unit tests on the fake gateway, for each granularity where it matters: the cut (bars on both sides of it, on both sessions, none counted twice or missed), no trades since the reset, a reset of both totals and of only one, while disconnected and during a replay, a bar that comes after the reset it precedes, each failure above, a symbol without any quote,
`WaitForTotals` on subscribing, after a reconnect and when the totals fail, heartbeats for the second before, once an interval, and never from before a reconnect, two symbols of one
contract, symbols added during a replay, unsubscribing during one, an unknown symbol before a known one, a contract gone after a reconnect, the connection's status with and without `AutoReconnect`
and without a reader, `ReconnectAsync`, stopping and resuming the read, and `Dispose`.
The queues: a full one drops its own oldest quote and no other symbol's, the newest quote of each symbol is always given, the order across symbols, a maximum of 1 and none, and the count of the dropped. `GetQuote` before the first
quote, during an outage, for a symbol not subscribed and from several threads.
`TotalsResets` and each ready-made one over a week and both clock changes, the default of each dataset and of an unknown one, and a caller's own `ITotalsResets`.
A weekend with and without a reconnect, a reset missed while disconnected, and a replay with a bar for every second since the reset.

Live tests on ES compare the totals with the bars a session of their own replays: for each granularity, for the feed, since the weekly restart, and after a reconnect, for which a local relay to the gateway cuts
the connection. Another subscribes with the last reset before the weekly restart. They need an open market and end skipped without one.

## Steps

1. `Quote`, `QuoteOptions`, `ITotalsResets`, `TotalsResets` with the ready-made ones, and the totals, which need no gateway: done.
2. The base class with the background loop, and `DatabentoLiveQuoteFeed` with `GetQuote`, on the fake gateway: done.
3. `DatabentoLiveQuoteStream` with the queues: done.
4. README and CHANGELOG: done.
5. The live tests: done.
