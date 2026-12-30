# Databento.CSharpApiClient

[![NuGet](https://img.shields.io/nuget/v/Databento.CSharpApiClient.svg)](https://www.nuget.org/packages/Databento.CSharpApiClient)
[![CI](https://github.com/mrut2pac/Databento.CSharpApiClient/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/mrut2pac/Databento.CSharpApiClient/actions/workflows/ci.yml)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](https://github.com/mrut2pac/Databento.CSharpApiClient/blob/main/LICENSE)
[![Databento](https://img.shields.io/badge/Databento-Historical%20%7C%20Live%20API-474BD7)](https://databento.com)

C# client for the [Databento Historical API](https://databento.com/docs/api-reference-historical) and [Live API](https://databento.com/docs/api-reference-live).

- Timeseries streaming: DBN binary and JSON — full schema coverage (MBO, MBP-1/10, CBBO, BBO, TBBO, TCBBO, CMBP-1, Trades, OHLCV, Status, Imbalance, Statistics, Definitions)
- Live data: several schemas and symbol sets in one session, replay, unsubscribing, automatic reconnect with gap replay
- Live quotes: bid, ask and last trade with the day's open, high, low and volume, for symbols subscribed at any time (CME Globex)
- Metadata: datasets, schemas, fields, publishers, unit prices, conditions, date ranges, record count, cost
- Symbology: symbol resolution across SType encodings
- Batch jobs: submit, list, download files
- Retry / backoff: exponential + equal jitter, honors `Retry-After`, configurable via `DatabentoHistoricalOptions`

See [CHANGELOG.md](https://github.com/mrut2pac/Databento.CSharpApiClient/blob/main/CHANGELOG.md) for the full version history.

**Related package:** [Databento.CSharpApiClient.Caching](https://github.com/mrut2pac/Databento.CSharpApiClient.Caching) serves these time-series calls from a disk cache and a Parquet archive, so each day of data is paid for once.

## Installation

```
dotnet add package Databento.CSharpApiClient
```

Targets .NET 8.0 and .NET 11.0. On .NET 11 the package has no NuGet dependencies, and Zstandard comes from the runtime's own `ZstandardStream`; on .NET 8 it has one, [ZstdSharp.Port](https://www.nuget.org/packages/ZstdSharp.Port), a pure C# port of zstd, since .NET 8 has no built-in Zstandard decoder.

## Quick start

```csharp
using Databento.CSharpApiClient;
using Databento.CSharpApiClient.DataModel.Dbn;

var options = new DatabentoHistoricalOptions { ApiKey = Environment.GetEnvironmentVariable("DATABENTO_API_KEY") };
using var client = new DatabentoHistoricalClient(options);

CbboRecordDbn[] quotes = await client.GetCbbo1sAsync(
    dataset: Datasets.OpraPillar,
    symbol: "SPXW 240119C04800000",
    startUtc: new DateTimeOffset(2024, 1, 18, 14, 30, 0, TimeSpan.Zero),
    endUtc:   new DateTimeOffset(2024, 1, 18, 21, 0,  0, TimeSpan.Zero));

foreach (var q in quotes)
    Console.WriteLine($"{q.TsEventUtc:O}  bid={q.BidPrice:F2}  ask={q.AskPrice:F2}");
```

## Streaming large requests

Every timeseries `Get*Async` method returns its records as one array. For a large request, stream the records instead with the matching `Stream*Async` method (or the synchronous `Stream*`). It yields each record as soon as it is decoded from the response, so only the records you keep stay in memory:

```csharp
await foreach (TcbboRecordDbn trade in client.StreamTcbboAsync(Datasets.OpraPillar, "SPXW  240119C04800000", start, end, cancellationToken))
{
    // aggregate, write to a file, ...
}
```

A stream is retried only before any of the body is read: on a 429 or 5xx status, or when no response arrives because the API cannot be reached or the connection drops. The API may have handled a request whose response was lost, so it could bill a retried one twice; set `MaxRetries` to 0 to retry yourself. A failure while reading the body is thrown rather than retried, so no record is seen twice. The response is released when the enumeration ends, including when you stop early or cancel. Each enumeration sends a new request, which is billed again, so enumerate a stream once, for example not `Any()` and then `foreach`.

`DbnReader` streams DBN data you already have, such as a downloaded batch file. The record types that carry a `Symbol` take it from the file's own metadata:

```csharp
using FileStream file = File.OpenRead("opra-pillar-20240118.tcbbo.dbn");
await foreach (TcbboRecordDbn trade in DbnReader.ReadTcbboAsync(file))
{
    // ...
}
```

Batch files are Zstandard-compressed (`.dbn.zst`) by default. `DbnReader` recognizes a zstd frame at the start of the data and decompresses it as it reads, so a `.dbn.zst` file is passed as it is:

```csharp
using FileStream file = File.OpenRead("opra-pillar-20240118.tcbbo.dbn.zst");
await foreach (TcbboRecordDbn trade in DbnReader.ReadTcbboAsync(file))
{
    // ...
}
```

Data that is neither DBN nor zstd fails with an `InvalidDataException` saying it does not start with `DBN`.

`JsonRecordReader` does the same for JSON data, such as a batch file submitted with `Encoding = BatchEncoding.Json`. It reads the JSON with or without pretty prices and timestamps, and a record names its symbol when the job was submitted with `MapSymbols`:

```csharp
using FileStream file = File.OpenRead("xnas-itch-20220516.trades.json");
await foreach (TradeRecordJson trade in JsonRecordReader.ReadTradesAsync(file))
{
    // ...
}
```

## Metadata

The metadata calls are on `DatabentoHistoricalJsonClient`. Price a request before sending it, and find how far a dataset's data reaches:

```csharp
using var json = new DatabentoHistoricalJsonClient(options);

double usd = await json.GetCostAsync(Datasets.XnasItch, new[] { "SPY" }, Schema.Trades, start, end);
DateRange range = await json.GetDatasetRangeAsync(Datasets.XnasItch);
Console.WriteLine($"${usd:F4}; data from {range.Start:O} to {range.End:O}");
```
## Symbology

`ResolveSymbolsAsync` maps symbols from one symbology type to another over a date range:

```csharp
SymbologyResolution resolved = await json.ResolveSymbolsAsync(new SymbologyRequest
{
    Dataset = Datasets.XnasItch,
    Symbols = new[] { "SPY", "QQQ" },
    StartDate = "2024-01-02",
    EndDate = "2024-01-31",
});

foreach (MappedSymbol mapping in resolved.Result["SPY"])
    Console.WriteLine($"{mapping.StartDate}..{mapping.EndDate}: instrument {mapping.Symbol}");
```

## Writing DBN

`DbnWriter` writes what `DbnReader` reads, one method per schema (`WriteTradesAsync`, `WriteTcbbo`, ...): the metadata, in the layout of its `Version` (DBN 1, 2 or 3), then the records in that version's layout. A file read with `DbnReader` and written again with its own metadata keeps every value the record classes hold, so records can be filtered and saved as DBN that Databento's own tools open:

```csharp
DbnMetadata metadata;
using (FileStream input = File.OpenRead("opra-pillar-20240118.tcbbo.dbn"))
using (BinaryReader reader = new BinaryReader(input))
{
    metadata = DbnMetadata.ReadFromBinaryReader(reader);
}

using FileStream source = File.OpenRead("opra-pillar-20240118.tcbbo.dbn");
using FileStream output = File.Create("opra-pillar-20240118.large.tcbbo.dbn");
DbnWriter.WriteTcbbo(output, metadata, DbnReader.ReadTcbbo(source).Where(trade => trade.Size >= 10));
```

The writer writes uncompressed DBN; for `.dbn.zst`, pass it a compressing stream from the zstd library of your choice, such as ZstdSharp.Port's `CompressionStream`. A record's `Symbol` is not written: the reader takes it from the metadata's symbol mappings again. Each record class also has `WriteToBytes`, the counterpart of its `ReadFromBytes`, and `DbnMetadata` has `WriteToBinaryWriter`.

The record classes hold timestamps as `DateTime`, to 100 ns, so finer digits are dropped when DBN is read and are not written back. Undefined values are written as DBN's: a `NaN` price as `i64::MAX`, and a record's `DateTime.MinValue` or `null` timestamp as `u64::MAX` (an unset metadata `Start` as 0). A status flag DBN sent as `~` (not available) reads as `null` and is written as `~` again; any byte other than `Y`, `N` and `~` reads as `null` too.

A value DBN cannot hold is refused with `ArgumentException` rather than altered: text that is not ASCII or too long for its field, a timestamp before 1970 or after 2554, or a number too large for the field it goes in, such as a statistics quantity beyond 32 bits in DBN v1 or v2. A field the version's layout does not have, such as a definition's legs in v1, is not written. Metadata with `TsOut` set, and DBN v2 definitions, which the reader does not read either, throw `NotSupportedException`.

## Saving DBN records as JSON

`ToJsonRecord()` turns every DBN record that has a record interface, except a definition, into its JSON model, with the values `DatabentoHistoricalJsonClient` reads from the JSON encoding of the same record. Records downloaded as DBN can then be saved as JSON and read back like records downloaded as JSON. The extension methods are in `DbnToJsonExtensions`, in the `Databento.CSharpApiClient.DataModel.Dbn` namespace, and the JSON records in `Databento.CSharpApiClient.DataModel.Json`:

```csharp
using System.Text.Json;

using (StreamWriter writer = File.CreateText("opra-pillar-20240118.tcbbo.json"))
{
    await foreach (TcbboRecordDbn trade in client.StreamTcbboAsync(Datasets.OpraPillar, "SPXW  240119C04800000", start, end, cancellationToken))
    {
        await writer.WriteLineAsync(JsonSerializer.Serialize(trade.ToJsonRecord()));
    }
}

// later
using FileStream saved = File.OpenRead("opra-pillar-20240118.tcbbo.json");
foreach (TcbboRecordJson trade in JsonRecordReader.ReadTcbbo(saved))
{
    // ...
}
```

A value the JSON model can't hold, such as a CBBO size beyond `int.MaxValue`, throws `OverflowException`.

## Batch jobs

`SubmitBatchJobAsync` takes a `BatchJobRequest`, which also says how the output is split into files: by period (`SplitDuration`, a day unless set), by symbol (`SplitSymbols`) and by size in bytes (`SplitSize`):

```csharp
BatchJob job = await client.SubmitBatchJobAsync(new BatchJobRequest
{
    Dataset = Datasets.XnasItch,
    Symbols = new[] { "SPY", "QQQ" },
    Schema = Schema.Trades,
    StartUtc = start,
    EndUtc = end,
    Encoding = BatchEncoding.Json,
    Compression = BatchCompression.None,   // zstd by default, which JsonRecordReader can only read through a zstd library
    MapSymbols = true,
    SplitDuration = BatchSplitDuration.Week,
    SplitSymbols = true,
});
```

The encoding, compression and split duration are enums of the values the API takes; a value cast from outside them throws before anything is sent.

Poll `GetBatchJobDetailsAsync(job.JobId)` until its `State` is `"done"`, then list its files with `ListBatchFilesAsync` and download each with `DownloadBatchFileAsync`.

## Live data

`DatabentoLiveClient` holds one session of the Live API: connect, subscribe, start, then read one stream of every subscribed schema's records. It needs a live license for the dataset.

The client is verified live on CME Globex (`Datasets.GlbxMdp3`), except its mbo and mbp-10 schemas, which are tested only against made-up streams. It takes any other dataset too, such as OPRA options or equities, and should work with them the same way, but none has been tested live.

```csharp
await using var live = new DatabentoLiveClient(new DatabentoLiveOptions { ApiKey = Environment.GetEnvironmentVariable("DATABENTO_API_KEY") });
await live.ConnectAsync(Datasets.GlbxMdp3);
await live.SubscribeAsync(Schema.Trades, SymbolTypes.Parent, new[] { "ES.FUT" });
await live.StartAsync();

await foreach (IRecord record in live.ReadAllAsync(cancellationToken))
{
    if (record is TradeRecordDbn trade)
        Console.WriteLine($"{trade.Symbol} {trade.Price} x {trade.Size}");   // Symbol is the contract's raw symbol, such as ESH7
}
```

A subscription's `start` replays from a time, or from `DatabentoLiveClient.ReplayWindowStart` for everything the gateway holds (about 24 hours). It is given before `StartAsync`: after it, only live subscriptions can be added. Heartbeats are dropped unless `DeliverHeartbeats` is set. `Compression = DataCompression.Zstd` has the gateway send the session zstd-compressed, which the client decompresses as it reads. Symbol-mapping, system (subscription acks, replay completed) and error records come in the stream and are told apart by type. A session that fails throws `DatabentoLiveException`, whose `Reason` tells a missing license from a dropped connection or a silent gateway, and it is then closed.

`UnsubscribeAsync` takes symbols off a running session, any of the subscribed ones, or `ALL_SYMBOLS` (`DatabentoConstants.AllSymbols`) for a whole schema. A parent subscription is removed as a parent, and a continuous one by the raw symbol or instrument ID it resolved to, once its symbol-mapping record was read. `ActiveSubscriptions` lists the subscriptions a reconnect sends again, each with the ID `SubscribeAsync` returned:

```csharp
int id = await live.SubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "ESH7", "NQH7" });
await live.UnsubscribeAsync(Schema.Trades, SymbolTypes.RawSymbol, new[] { "NQH7" });   // ESH7 goes on
```

- Subscriptions may overlap (`ESH7` with `ES.FUT` or `ES.c.0`): each record is sent once. Subscribing the same symbol twice in a schema and symbology throws.
- A symbol must have its symbology's format (`ES.FUT` as a parent, `ES.c.0` as a continuous symbol), or `SubscribeAsync` throws: the gateway would end the whole session over it. One that has it and does not resolve only brings an error record.
- The gateway acknowledges an unsubscribe with a system record (`UnsubscribeAck`), after which the removed symbols send nothing.
- Unsubscribing a symbol the client has not subscribed to by name throws before anything is sent. One the gateway cannot remove comes back as an error record, and the session goes on.
- Unsubscribing `ESH7` also ends a subscription to `ES.c.0` that resolved to it. A contract subscribed both by itself and through its parent (`NQH7` and `NQ.FUT`) goes on until both are unsubscribed.
- One symbol cannot be taken off an `ALL_SYMBOLS` subscription.

With `AutoReconnect` a dropped or silent connection does not end the reading: `ReadAllAsync` connects again, sends the subscriptions again and goes on. `ReconnectReplay.FromLastRecord` also replays what was sent in between, for outages up to 23 hours, and leaves out what was read already:

```csharp
await using var live = new DatabentoLiveClient(new DatabentoLiveOptions
{
    ApiKey = Environment.GetEnvironmentVariable("DATABENTO_API_KEY"),
    AutoReconnect = true,                              // default false: the failure is thrown
    ReconnectReplay = ReconnectReplay.FromLastRecord,  // default None: records sent while disconnected are lost
});
live.Reconnected += (sender, e) => Console.WriteLine($"Down from {e.FailedAt} to {e.ResumedAt}, gap replayed: {e.IsGapReplayed}");
```

It tries 60 times, about 1 to 30 seconds apart, unless `MaxReconnectAttempts`, `ReconnectBaseDelay` and `MaxReconnectDelay` say otherwise. A refused login, a missing license and a session the gateway ended with an error are thrown at once. To reconnect by hand instead, call `ReconnectAsync`, `ResubscribeAsync` and `StartAsync`, then `ReadAllAsync` again.

Databento restarts its live gateways every week, CME Globex's on Saturday at 02:15 Chicago time ([maintenance schedule](https://databento.com/docs/api-reference-live/basics/maintenance-schedule)), and disconnects every client. `AutoReconnect`'s default attempts last about half an hour, longer than the 15 minutes Databento advises to wait. Exchanges may also send test data on Saturdays, which the gateway passes on and the client does not tell from other data: unless you need the weekend, disconnect after Friday's close and connect again on Sunday after the restart.

## Live quotes

Two classes give quotes instead of records: each contract's best bid and ask and last trade, with the open, high, low and volume of its day so far. The Live API does not send those totals, so they are worked out from one-second bars, and the bars from before the subscription are replayed. Both serve `GLBX.MDP3`.

`DatabentoLiveQuoteFeed` keeps the latest quote of each symbol, for whenever you need a price:

```csharp
await using DatabentoLiveQuoteFeed quoteFeed = new DatabentoLiveQuoteFeed(
    new DatabentoLiveOptions { ApiKey = apiKey, AutoReconnect = true },
    new QuoteOptions());
await quoteFeed.ConnectAsync(Datasets.GlbxMdp3);
await quoteFeed.SubscribeQuotesAsync("ES.v.0"); // or a contract, such as ESH7

Quote quote = quoteFeed.GetQuote("ES.v.0"); // from any thread, without waiting
Console.WriteLine($"{quote.Symbol} {quote.Bid} x {quote.Ask}, last {quote.Last}, volume {quote.Volume}");
```

`DatabentoLiveQuoteStream` gives every quote, one after another:

```csharp
await using DatabentoLiveQuoteStream quoteStream = new DatabentoLiveQuoteStream(
    new DatabentoLiveOptions { ApiKey = apiKey, AutoReconnect = true },
    new QuoteStreamOptions { Granularity = QuoteGranularity.EveryTrade });
await quoteStream.ConnectAsync(Datasets.GlbxMdp3);
await quoteStream.SubscribeQuotesAsync("ES.v.0");

await foreach(Quote quote in quoteStream.ReadQuotesAsync(cancellationToken))
{
    Console.WriteLine($"{quote.Symbol} {quote.Bid} x {quote.Ask}, last {quote.Last}, volume {quote.Volume}");
}
```

- Symbols can be subscribed and unsubscribed at any time, from any thread. A symbol the gateway does not know throws. A continuous symbol stays the contract it was when subscribed, also over a reconnect.
- The first quote is there once the symbol is subscribed, also while the market is closed; `HasQuote` is then `false`. The totals follow a few seconds later; until `TotalsStatus` is `Ready` they are `null`. Set `QuoteStreamOptions.WaitForTotals` to get no quote from a stream before that.
- `QuoteOptions.Granularity` gives quotes every second (default), on every trade, or on every change of the bid and ask.
- With one-second quotes, a symbol gets none for a second in which nothing changed. Set `QuoteStreamOptions.QuoteHeartbeatInterval`, to 5 seconds for example, to get its last one again whenever none came for that long, with `Quote.IsHeartbeat` and a new `Time`. So while connected, a symbol whose last quote is older than that by more than a few seconds has a problem, and is not just quiet. After a reconnect its heartbeats start again with its first new quote.
- A stream keeps up to 1,000 quotes of each symbol for a reader who does not keep up (`QuoteStreamOptions.MaxQueuedQuotesPerSymbol`), then drops that symbol's oldest and counts them in `DroppedQuoteCount`. The totals count every trade all the same.
- The totals start again at the times `QuoteOptions.TotalsResets` lists: by default 17:00 Chicago time, Sunday to Thursday. `TotalsResets` has others ready-made and makes more from times and days of the week; implement `ITotalsResets` for a calendar with holidays.
- `ConnectionStatusChanged` tells of a lost connection and of the new one, `SubscriptionFaulted` of a symbol whose totals could not be worked out or whose contract is gone after a reconnect. Handlers run on the background loop, so they should return quickly and not block on a call of the feed. Without `AutoReconnect`, `ReconnectAsync` opens a new session with the same symbols.
- Each uses one session of the dataset, and a second one for a few seconds after subscribing or reconnecting.
- After Saturday's restart the gateway no longer has Friday's bars, so a feed that reconnects or subscribes then has quotes but no totals (`Unavailable`) until the reset on Sunday evening. One that is connected on Saturday can also show the exchange's test data until that reset.

The [design](https://github.com/mrut2pac/Databento.CSharpApiClient/blob/main/docs/design/live-quote-feed.md) has the details.

## Configuration

```csharp
var options = new DatabentoHistoricalOptions
{
    ApiKey        = Environment.GetEnvironmentVariable("DATABENTO_API_KEY"),
    Timeout       = TimeSpan.FromMinutes(10),  // default 5m, for each wait
    MaxRetries    = 3,                          // default 3
    RetryBaseDelay = TimeSpan.FromSeconds(1),  // default 1s
    MaxRetryDelay  = TimeSpan.FromSeconds(30), // default 30s
    Compression    = DataCompression.Zstd,     // default: each client's own
};
```

`Timeout` is the longest a request waits for the server: for the response's headers, and then for each next piece of its body. It does not limit the whole download, so a large one that keeps coming is never cut off. A successful response whose body stalls for that long throws `TimeoutException`.

`Compression` is the compression timeseries responses are asked for in (the API's `compression` parameter); the clients decompress them as they read. Left unset, `DatabentoHistoricalClient` asks for zstd, since the API sends DBN uncompressed otherwise: an hour of SPY trades came as 601 KB rather than 1.86 MB. `DatabentoHistoricalJsonClient` asks for none, as JSON is gzipped by the transport (`RequestCompressedResponses`) about as small: 1.05 MB gzipped against 1.11 MB with zstd for the same hour.

## Clients

| Class | Encoding | Use when |
|---|---|---|
| `DatabentoHistoricalClient` | DBN binary | Highest fidelity — nanosecond timestamps, nano-price integers, exact byte layout |
| `DatabentoHistoricalJsonClient` | JSON | Simpler integration, all metadata + batch endpoints |

Both implement `IDatabentoTimeseriesClient`: the MBO, MBP-1, MBP-10, TBBO, BBO, CBBO, TCBBO, CMBP-1, trades, OHLCV, statistics, definition, status and imbalance calls, returning the record interfaces (`IMboRecord`, `ICbboRecord`, ...). Code written against it takes either client, or another implementation such as a cache, and tests can hand it a fake. The interface holds the async calls for several symbols; extension methods add the one-symbol and synchronous forms, so an implementation writes only these 19 methods. Each call added after the first version has a default implementation that throws `NotSupportedException`, so an implementation written earlier keeps compiling.

```csharp
using IDatabentoTimeseriesClient client = useDbn
    ? new DatabentoHistoricalClient(options)
    : new DatabentoHistoricalJsonClient(options);

ICbboRecord[] quotes = await client.GetCbbo1mAsync(Datasets.OpraPillar, symbols, startUtc, endUtc);
```

## Supported datasets

| Constant | Description |
|---|---|
| `Datasets.OpraPillar` | OPRA options (CBBO + definitions) |
| `Datasets.XnasItch` | Nasdaq equities (Trades, MBP-1, OHLCV) |
| `Datasets.GlbxMdp3` | CME Globex futures |
| `Datasets.XnysTrades` | NYSE trades |

## License

MIT — see [LICENSE](https://github.com/mrut2pac/Databento.CSharpApiClient/blob/main/LICENSE).
