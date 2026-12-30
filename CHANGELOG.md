# Changelog

All notable changes to this project will be documented in this file.
Format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/).
This project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [4.2.2] - 2026-12-30

### Fixed
- A historical request that gets no response, because the API cannot be reached or the connection drops, is retried like one answered with a 429 or 5xx, up to `MaxRetries` times ([#129](https://github.com/mrut2pac/Databento.CSharpApiClient/issues/129)). Before, it failed at once with an `HttpRequestException`, as when the server had just closed an idle connection. A timeout, a download cut off part way and submitting a batch job are still not retried.
- `ResolveSymbolsAsync` is retried like every other read; before, it was sent once.

## [4.2.1] - 2026-12-29

### Fixed
- Live quotes work in an application on Windows that runs without ICU, as with `System.Globalization.UseNls`: .NET knows no IANA time zone names there, so `TotalsResets` failed to load and no quote feed could connect. New York and Chicago are now found by their Windows names too.

## [4.2.0] - 2026-12-29

### Added
- `QuoteStreamOptions.QuoteHeartbeatInterval` ([#122](https://github.com/mrut2pac/Databento.CSharpApiClient/issues/122)): with one-second quotes, `DatabentoLiveQuoteStream` gives a symbol without a new quote for that long its last one again, marked by the new `Quote.IsHeartbeat`, so a caller can tell a quiet contract from a problem. It goes by the gateway's own word that a second is over, so no heartbeat comes while the connection is down, nor on a new one before the symbol's first quote. Off by default.

## [4.1.1] - 2026-12-28

### Fixed
- The release notes on the package's NuGet page no longer break in the middle of a sentence. The code is that of 4.1.0.

## [4.1.0] - 2026-12-28

### Added
- Live quotes for `GLBX.MDP3` ([#112](https://github.com/mrut2pac/Databento.CSharpApiClient/issues/112)): each contract's bid, ask and last trade with the open, high, low and volume of its day so far, which are worked out from a replay of one-second bars on a second, short session. `DatabentoLiveQuoteFeed` keeps the latest quote of each symbol for `GetQuote`; `DatabentoLiveQuoteStream` gives the quotes one after another, and drops a symbol's oldest for a caller who does not keep up. Contracts are subscribed at any time, by their own symbol or a continuous one. `QuoteOptions` sets how often quotes come (every second, trade or change) and when the totals are reset; `TotalsResets` has ready-made resets for CME Globex, US stocks, options and indices. Both reconnect by themselves with `DatabentoLiveOptions.AutoReconnect`, or on `ReconnectAsync`, and tell of it by `ConnectionStatusChanged`.
- `LiveFailureReason.SymbolNotResolved`, for a symbol the gateway does not know on `SubscribeQuotesAsync`.
- `DatabentoLiveClient.Disconnected`, raised once when the session fails while it is read, before the first wait to reconnect or before the failure is thrown.

### Changed
- `DatabentoLiveClient` with `AutoReconnect`: a session closed right after a `SymbolResolutionFailed` error is always reconnected, like after any other drop, up to `MaxReconnectAttempts`. Before, some wordings of the error ended the reading at once.
- `DatabentoLiveClient`: an error line from the gateway before the login is always `LiveFailureReason.GatewayError`, which `AutoReconnect` retries. Before, one with the word "license" was `LicenseRequired`.

### Fixed
- `DatabentoLiveClient` no longer depends on the wording of the gateway's messages, which Databento can change at any time ([#114](https://github.com/mrut2pac/Databento.CSharpApiClient/issues/114)). It tells the end of a replay and a refused replay by the records' codes and by what it has sent itself. With another wording for the end of a replay, it would have gone on leaving out records older than an instrument's last one. Only `LiveFailureReason.LicenseRequired` still goes by the text, as the gateway sends no code for it; with another wording the reason would be a different one, and still not retried. A heartbeat without a code is recognized by its text, as DBN defines it.

## [4.0.1] - 2026-12-23

### Fixed
- Decoding DBN is as fast as in 3.0.0 again. In 4.0.0 `DbnReader` and `DatabentoHistoricalClient` passed every record through one more async iterator than before, which made decoding with `DbnReader` about a third slower. The records read were the same.
- A Historical API response that stalls after its headers no longer waits forever ([#108](https://github.com/mrut2pac/Databento.CSharpApiClient/issues/108)). `DatabentoHistoricalOptions.Timeout` ended only the wait for the headers; now a read of a successful response's body that receives nothing for that long throws `TimeoutException`, for timeseries, batch file downloads and every other call. It limits each wait, not the whole download, so a large one that keeps coming still completes, and the time the caller spends between reads does not count. `DefaultHttpTransport` applies its `HttpClient`'s `Timeout`, so one built with your own `HttpClient` now limits each wait for the body to that: 100 seconds unless you set it, and no limit with `Timeout.InfiniteTimeSpan`. A client given another transport leaves the timeout to it.
- `DatabentoHistoricalJsonClient` throws what went wrong when a successful response's body cannot be read, such as a dropped connection or the caller's cancellation. Before, its calls other than timeseries and batch file downloads read such a body as empty, and failed with a JSON parsing error.

## [4.0.0] - 2026-12-23

### Added
- Zstandard support. `DbnReader`, and the DBN client's timeseries calls, recognize a zstd frame at the start of the data and decompress it as they read, so a `.dbn.zst` file (as batch files are by default) is passed as it is; plain DBN reads as before. `DatabentoHistoricalOptions.Compression` (`DataCompression.None` or `Zstd`) sets the compression timeseries responses are asked for in, which both clients decompress.
- The package targets .NET 11 beside .NET 8. On .NET 11 it uses the built-in `System.IO.Compression.ZstandardStream` and has no NuGet dependencies; on .NET 8 it depends on one managed package, `ZstdSharp.Port`, a pure C# port of zstd.
- DBN's symbol-mapping, system and error records, which the live gateway sends among the data records: `SymbolMappingRecordDbn` (`STypeIn`, `STypeInSymbol`, `STypeOut`, `STypeOutSymbol`, `StartUtc`, `EndUtc`), `SystemRecordDbn` (`Message`, `Code`, `IsHeartbeat`) and `ErrorRecordDbn` (`Message`, `Code`, `IsLast`), each read and written in its DBN v1 layout (80 bytes) and its v2 and v3 layout (176 bytes for a mapping, 320 for the other two). `LiveSystemCode` and `LiveErrorCode` hold DBN's system and error codes; a code DBN leaves unset (255), and every code in v1, reads as `null`.
- The decoder of the live gateway's DBN stream that `DatabentoLiveClient` reads with: records of every type in one stream, each data record with its contract's raw symbol (such as `ESH7` for an `ES.FUT` subscription) from the stream's symbol-mapping records. `IRecord.Symbol` and the DBN records' `Symbol` docs say so.
- `DatabentoLiveClient`, a session of Databento's Live API after the official C++ client's `LiveBlocking` ([#88](https://github.com/mrut2pac/Databento.CSharpApiClient/issues/88), [#90](https://github.com/mrut2pac/Databento.CSharpApiClient/issues/90)). The flow is `ConnectAsync(dataset)` (TCP to `{dataset}.lsg.databento.com:13000`, CRAM authentication), then `SubscribeAsync` as often as needed, `StartAsync`, and `await foreach` over `ReadAllAsync()`. That yields every subscribed schema's records in one stream, with the symbol-mapping, system and error records among them, and each data record carries its contract's raw symbol. It is verified live on CME Globex (GLBX.MDP3), except mbo and mbp-10; other datasets have not been tested live.
  - `SubscribeAsync(schema, stypeIn, symbols, start)` sends more than 500 symbols in several requests and may be called after `StartAsync`. Its `start` replays from a time (by `ts_event`, inclusive); `DatabentoLiveClient.ReplayWindowStart` asks for everything the gateway holds (`start=0`). `SubscribeWithSnapshotAsync` asks for mbo's order-book snapshot and refuses any other schema. tbbo and mbp-1 cannot both be subscribed in one session, since up to DBN v3 their records cannot be told apart.
  - `Connect`, `Subscribe`, `SubscribeWithSnapshot` and `Start` are the synchronous forms; there is no synchronous `ReadAll`.
  - `DatabentoLiveOptions`: `ApiKey`, `UserAgent`, `GatewayHost`, `GatewayPort`, `HeartbeatInterval` (whole seconds from 5 to 1800), `DeliverHeartbeats` (default `false`: heartbeats are dropped), `SlowReaderBehavior` (`Warn` / `Skip`), `Compression` (`DataCompression.None` by default, or `Zstd`: the gateway compresses everything after the handshake and the client decompresses it as it reads), `ConnectTimeout` (10 s) and `AuthenticationTimeout` (30 s). A session that reads nothing for the heartbeat interval and 5 seconds (35 s by default) is taken as dead.
  - `DatabentoLiveException` and its `Reason` (`LiveFailureReason`): `LicenseRequired` covers both the login refused for a dataset without a live license and the "Not authorized for <schema> schema" error record, which is raised rather than delivered. The others are `AuthenticationFailed`, `HeartbeatTimeout`, `ConnectionClosed` (an unreachable gateway, a dropped connection, or a close after the gateway's fatal error record, which the message names) and `GatewayError`. Connect and authentication timeouts throw `TimeoutException`. A failure, a canceled read, a send that fails or is canceled part-way, or `Dispose` closes the session. The client copies its options at construction.
  - Subscribing a symbol twice in the same schema and symbology, or with a `start` after `StartAsync`, throws `InvalidOperationException` before sending: the gateway ends a started session that is sent a subscription with a start.
  - A symbol without the format of its symbology (such as `NQH7` as a parent, `NQ` as a continuous symbol, or an instrument ID that is no number) throws `ArgumentException` before sending: the gateway ends the session over one, and an automatic reconnect would send it again.
- `DatabentoLiveClient` reconnects ([#89](https://github.com/mrut2pac/Databento.CSharpApiClient/issues/89)).
  - `DatabentoLiveOptions.AutoReconnect` (default `false`) has `ReadAllAsync` open a new session when the connection drops or goes silent, send the subscriptions again and read on. `MaxReconnectAttempts` (60), `ReconnectBaseDelay` (1 s, also the least) and `MaxReconnectDelay` (30 s) set the attempts. A refused login, a missing license and a session the gateway ended with an error are thrown, not retried.
  - `ReconnectReplay.FromLastRecord` (default `None`) replays the records sent while disconnected, for outages up to 23 hours, and leaves out those already read, so each record is read once.
  - `ReconnectSnapshot` (`Resend` by default, or `None`) says whether mbo subscriptions made with a snapshot ask for a new one.
  - The `Reconnected` event tells of each automatic reconnect before the new session's first record: `FailedAt`, `ResumedAt`, `AttemptCount`, `IsGapReplayed` and `IsSnapshotResent`.
  - `ReconnectAsync` and `ResubscribeAsync`, with synchronous forms, do it by hand: then call `StartAsync` and `ReadAllAsync` again. `ResubscribeAsync` returns whether the gap is replayed.
- `DatabentoLiveClient.UnsubscribeAsync(schema, stypeIn, symbols)` and `Unsubscribe` take symbols off a session ([#99](https://github.com/mrut2pac/Databento.CSharpApiClient/issues/99)): any of the subscribed ones, or `ALL_SYMBOLS` for a whole schema. A reconnect does not send them again, and they can be subscribed again.
  - `stypeIn` is `raw_symbol`, `instrument_id` or `parent`. A continuous symbol is removed by the raw symbol or instrument ID it resolved to, once its symbol-mapping record was read. A symbol the client is not subscribed to throws `InvalidOperationException` before sending.
  - `SubscribeAsync` and `SubscribeWithSnapshotAsync`, and their synchronous forms, return the subscription's ID, which the gateway's acknowledgement names.
  - `ActiveSubscriptions` lists the subscriptions as they are now (`LiveSubscriptionInfo`: `Id`, `Schema`, `STypeIn`, `Symbols`, `Start`, `IsMadeWithSnapshot`), and can be read from any thread.
- `DatabentoConstants`: `AllSymbols` (`ALL_SYMBOLS`, for the clients' `symbols`), and `FutureParentSuffix`, `OptionParentSuffix` and `SpotParentSuffix` (`.FUT`, `.OPT`, `.SPOT`), which a parent symbol ends with.

### Changed
- `DatabentoHistoricalClient` and `DatabentoHistoricalJsonClient` copy their `DatabentoHistoricalOptions` at construction, as `DatabentoLiveClient` does its options. Before, they kept the caller's object, so a change made to it later reached the requests sent after it; now it reaches only clients built after the change.
- `DatabentoHistoricalClient` asks for zstd-compressed timeseries responses unless `DatabentoHistoricalOptions.Compression` says otherwise. The API sends DBN uncompressed whatever `Accept-Encoding` asks, so a DBN response is now about a third of its bytes: an hour of SPY trades came as 601 KB rather than 1.86 MB. Set `Compression = DataCompression.None` for the uncompressed response of before. `DatabentoHistoricalJsonClient` still asks for none, as its responses are gzipped about as small (1.05 MB against 1.11 MB with zstd for the same hour).
- Source Link is built with `Microsoft.SourceLink.GitHub` 10.0.116 rather than 8.0.0, whose `Microsoft.Build.Tasks.Git` has a known vulnerability (GHSA-23fw-v26w-5fgq). It is a build-time package only, not a dependency of the package.
- **Breaking:** the Historical API's clients and options say so in their names, beside the live client's: `DatabentoClient` is `DatabentoHistoricalClient`, `DatabentoJsonClient` is `DatabentoHistoricalJsonClient`, and `DatabentoOptions` is `DatabentoHistoricalOptions`. Apart from the members listed under Removed, code needs only the new names; the default `User-Agent` values stay `DatabentoClient/1.0` and `DatabentoJsonClient/1.0`.
- **Breaking:** `DbnSType` has DBN's names and values. Only `InstrumentId` (0), `RawSymbol` (1) and `Null` (0xFF) were right before: `Continuous` and `Parent` were 2 and 3 rather than 3 and 4, so a stream whose metadata named either read as the wrong symbol type, and the members at 4 to 15 (`Cfi`, `ISIN`, `SEDOL`, `RIC`, `Bloomberg`, `Cusip`, `Ocid`, `Composite`, `Root`, `OccSymbol`, `SecurityId`, `Ticker`) were none of DBN's. It now holds `Smart` (2), `Continuous` (3), `Parent` (4), `NasdaqSymbol`, `CmsSymbol`, `Isin`, `UsCode`, `BbgCompId`, `BbgCompTicker`, `Figi`, `FigiTicker`, `ListingId`, `IssuerId` and `SecurityId` (15).
- **Breaking:** `OrderBookAction` has DBN's actions. `Reset` is `Clear` (`'R'`), as DBN names it, and `Delete` (`'D'`) and `Update` (`'U'`), which DBN doesn't define, are gone: a JSON record with either action now reads as `Unknown`.
- **Breaking:** `RType.Tbbo` is 0xC5, DBN's TBBO record type from DBN version 4 on; it was 0x03, which DBN doesn't define. Versions 1 to 3 send TBBO records as `Mbp1`, as before, and a TBBO stream now accepts both.
- **Breaking:** `SymbolTypes.OccSymbol` (`occ_symbol`) and `SymbolTypes.Cfi` (`cfi`) are gone: neither is a DBN symbol type, and the API refused both.
- **Breaking:** some public members have fuller names. `DatabentoHttpException.Create` is `CreateFromResponse`, `DbnMetadata.FromBinaryReader` is `ReadFromBinaryReader`, and the prices of `ImbalanceRecordDbn` have the names they have in `IImbalanceRecord` and `ImbalanceRecordJson`: `ContBookClrPrice` is `ContinuousBookClearingPrice`, `AuctInterestClrPrice` is `AuctionInterestClearingPrice` and `IndMatchPrice` is `IndicativeMatchPrice`.
- **Breaking** for calls that name their arguments: some public parameters have fuller names. `ct` is `cancellationToken` in `DatabentoHistoricalJsonClient`, as it was in the other clients; `stream` is `dbnStream` in `DbnReader` and `DbnWriter`, and `jsonStream` in `JsonRecordReader`; `dateStr`, `startDateStr` and `endDateStr` are `date`, `startDate` and `endDate` in the dataset-condition calls; and `body` is `responseBody` in `DatabentoHttpException.ExtractErrorCase`. An `ArgumentException` from these calls names the new parameter in `ParamName`.

### Removed
**Breaking:** the members marked `[Obsolete]` in the releases before are gone.

- `GetSymbolMappings` / `GetSymbolMappingsAsync`, which always failed; use `ResolveSymbols`. `SymbolMappingRecordJson` and `Schema.SymbolMapping`, which only they used, are gone with them.
- `GetOhlcvEod` / `GetOhlcvEodAsync` in both clients, which always failed; use `GetOhlcv1d`.
- `ListBatchJobs(dataset, state)` / `ListBatchJobsAsync(dataset, state)`, which ignored the dataset; use `ListBatchJobs(states, since)`, as in `ListBatchJobs(new[] { "done" })`.
- `SymbolTypes.Nasdaq` and `SymbolTypes.Isin`, which the Historical API refuses.
- `ImbalanceRecordDbn.AuctionTimeUtc`; use `AuctionTime`, which is `null` when the venue doesn't set it.
- Properties that were always `null` or 0: `BatchJob.Files` (use `ListBatchFiles`), `UnitPriceInfo.UnitPrice` (use `UnitPrices`), `DatasetCondition.DateGenerated`, `PublisherInfo.Name` (use `Venue` or `Description`), `FieldInfo.Description`, `TsInDelta` of `BboRecordDbn` and `BboRecordJson`, and `Depth` and `Sequence` of `TcbboRecordDbn`, `TcbboRecordJson`, `Cmbp1RecordDbn` and `Cmbp1RecordJson`. Serializing these classes no longer writes them.

### Fixed
- The docs of the instrument class on definition records list DBN's classes: `'K'` is a stock and `'S'` a future spread, not an FX forward and a stock, and the bond, index, option-spread, FX-spot and commodity-spot classes were missing.
- The docs of `StatusRecordDbn.Reason` and `TradingEvent` say they are Databento's numberings, the same for every venue, rather than exchange-defined codes.
- `DbnRecordHeader.ReadFromBytes` throws `InvalidDataException` for a record header cut short by the end of the stream, as a truncated record body does ([#96](https://github.com/mrut2pac/Databento.CSharpApiClient/issues/96)). It returned `null`, its end-of-stream signal, so a read loop over a stream cut 1 to 15 bytes into a record stopped as if the stream were complete. It still returns `null` when the stream ends before a header.

## [3.0.0] - 2026-12-12

### Added
- `ToJsonRecord()` for `StatusRecordDbn`, its flags as `"Y"`, `"N"` or `"~"`, now that the DBN record keeps "not available" ([#77](https://github.com/mrut2pac/Databento.CSharpApiClient/issues/77)). Definition records are the only ones with a record interface that still have none.

### Changed
- **Breaking:** `IStatusRecord.IsTrading`, `IsQuoting` and `IsShortSellRestricted` are `bool?`, `null` when Databento sends `~` (not available), and so are the three flags of `StatusRecordDbn`. Before, `~` read as `false` and a DBN record wrote it back as `N`, so "not available" couldn't be told from "no". A DBN record now writes `null` as `~`, so a record whose flags are `Y`, `N` or `~` keeps its bytes through a round trip; any other flag byte reads as `null`. A `StatusRecordDbn` whose flags are left unset now writes `~` rather than `N`; set them to write `Y` or `N` ([#77](https://github.com/mrut2pac/Databento.CSharpApiClient/issues/77)).

### Fixed
- The package's release notes and README link the CHANGELOG and the LICENSE at its own version's tag. Before, they linked `main`, so a package showed the CHANGELOG of whatever was being made after it.

## [2.10.0] - 2026-12-02

### Added
- Record interfaces for the remaining schemas, implemented explicitly by their JSON and DBN record classes as the existing ones are: `IMboRecord` (`mbo`), `IMbp1Record` (`mbp-1`), `IMbp10Record` (`mbp-10`, its levels as `IBookLevel`, which `Mbp1LevelJson` and `Mbp1LevelDbn` implement), `ITbboRecord` (`tbbo`), `ICmbp1Record` (`cmbp-1`), `IImbalanceRecord` (`imbalance`), `IStatusRecord` (`status`) and `IDefinitionRecord` (`definition`).
  - Undefined prices and timestamps read as `null`, as in the existing interfaces. A definition's empty text or character code reads as `null` too, and an imbalance character code the venue doesn't set as `'\0'`.
  - A status flag reads as the DBN record reads it: `true` only for `Y`, so a JSON `~` (not available) reads as `false`.
  - A DBN definition lacks the leg fields in the older DBN layout and four fields in the newer one; `IDefinitionRecord`'s remarks list them.
- `IDatabentoTimeseriesClient`: the calls for those schemas (`GetMboAsync`, `GetMbp1Async`, `GetMbp10Async`, `GetTbboAsync`, `GetCmbp1Async`, `GetImbalanceAsync`, `GetStatusAsync`, `GetDefinitionsAsync`), implemented by both clients, with their one-symbol and sync forms in `DatabentoTimeseriesClientExtensions`. Each has a default implementation that throws `NotSupportedException`, so an implementation written against an earlier version keeps compiling. `ohlcv-eod` stays off the interface, since no dataset serves it.
- `Symbol` on `MboRecordDbn`, `Mbp1RecordDbn`, `Mbp10RecordDbn`, `TbboRecordDbn`, `Cmbp1RecordDbn`, `ImbalanceRecordDbn`, `StatusRecordDbn` and `DefinitionRecordDbn`, from the stream's symbol mappings on the date of the record's `ts_recv`, as the other DBN records get it.
- `Datasets.XnysTrades` (`XNYS.TRADES`), the one dataset `metadata.list_datasets` lists that `Datasets` had no constant for.
- `ToJsonRecord()` for `MboRecordDbn`, `Mbp1RecordDbn`, `Mbp10RecordDbn`, `TbboRecordDbn`, `Cmbp1RecordDbn` and `ImbalanceRecordDbn`. Status and definition records have none, since the DBN record holds less than the JSON encoding sends.

### Fixed
- README: the datasets table named a `Datasets.XnyseTradesplus` constant that doesn't exist; it now names `Datasets.XnysTrades`.

## [2.9.1] - 2026-12-01

### Changed
- DBN records are decoded in place, from the decoder's own buffer, instead of through a byte array, a stream and a reader made for each record. This covers `DbnReader.Read*Async` and their sync forms and the timeseries calls of `DatabentoClient`. The decoder reads the stream 64 KiB at a time, into a buffer it rents, and still yields one record at a time. It looks up a record's symbol only when the instrument or the date changes from the record before. On invented CBBO symbol-days held in memory, decoding took 3.3 times less time and allocated 4.7 times less for a `cbbo-1s` day of 19,569 records. For a `cbbo-1m` day of 413 records it took 3.4 times less time and allocated 6 times less.
  - The records hold the same values as before, undefined timestamps and prices included, and a stream cut short, a record shorter than its layout or a record of another schema is refused with the same `InvalidDataException`.
  - The public `ReadFromBytes(DbnRecordHeader, BinaryReader)` methods of the record and level types read the same records as before, through the same code.

## [2.9.0] - 2026-11-28

### Added
- `DbnWriter`: writes uncompressed DBN that `DbnReader` and Databento's own tools read, with one method per schema, async and sync, as `DbnReader` has: CBBO, trades, MBP-1, MBO, MBP-10, TBBO, BBO, TCBBO, CMBP-1, OHLCV, statistics, definitions, status and imbalance.
  - The metadata is written in the layout of its `Version`, 1, 2 or 3, as Databento's encoder lays it out: `record_count` in v1 only, the symbol width in v2 and v3, the block padded to a multiple of 8 bytes in v3 only. Any other version is refused, as `DbnMetadata.FromBinaryReader` refuses it.
  - The records are written in that version's layout: statistics with a 32-bit quantity in v1 and v2 and a 64-bit one in v3, definitions in the v1 or v3 layout. DBN v2 definitions are refused, as the reader refuses them.
  - Data read with `DbnReader` and written again with its own metadata keeps every value the record classes hold. It comes out byte for byte the same when its timestamps are whole multiples of 100 ns, which is what a `DateTime` holds; finer digits are dropped when the data is read. Undefined values are written as DBN's undefined values, so a timestamp of 0 comes back as `u64::MAX`, and a status flag of `~` (not available), which reads as `false`, as `N`.
  - A value too large or too long for the field it goes in, such as text too long for its field or a timestamp before 1970 or after 2554, is refused with `ArgumentException` rather than altered. A field the version's layout does not have, such as a definition's legs in v1, is not written. Metadata with `TsOut` set throws `NotSupportedException`: the record classes keep no `ts_out`.
- `WriteToBytes` on every DBN record class and on `Mbp1LevelDbn` and `CbboLevelDbn`, the counterpart of their `ReadFromBytes`, and `DbnMetadata.WriteToBinaryWriter`, the counterpart of `DbnMetadata.FromBinaryReader`.

### Fixed
- `DbnMetadata.FromBinaryReader` reads an `end` of `u64::MAX`, which Databento's encoder writes for an open-ended stream, as `null`, as it reads 0. It read as `DateTimeOffset.MinValue` before.

## [2.8.0] - 2026-11-26

### Changed
- `DatabentoJsonClient`: a time-series request whose `end` is after the dataset's available end now throws `DatabentoHttpException` (`422`, `Code` `DataEndAfterAvailableEnd`), as `DatabentoClient` always has. It returned no records before, so a refused range could not be told from a range without records.
  - This covers every time-series call, `Get*Async`, `Stream*Async` and their sync forms, of every schema.
  - Compatibility: code that relied on an empty answer for such a range must catch the exception, or end the range at the dataset's available end (`GetDatasetRangeAsync`). A range that has no records still returns an empty array or stream.

### Fixed
- The README's link to the CHANGELOG points at GitHub, so it works on the nuget.org package page, which cannot resolve a relative link.

## [2.7.2] - 2026-11-26

### Fixed
- `JsonRecordReader`, and the JSON client's responses, read a JSON array document one record at a time as it arrives, as they read JSON lines, instead of reading the whole document into strings first. Reading a large array, such as a day of 1-second CBBO records saved as one array, held the whole day several times over on the large object heap; on invented `cbbo-1s` days of 12,000 records it allocated a sixth as much and took no longer. An array is still recognized by a leading `[` (after a UTF-8 byte order mark), and text after it, or a record that does not parse, is still refused with `InvalidDataException`, possibly once records before it have been read, as with JSON lines. The one change in what is read: an array in UTF-16 or UTF-32, which Databento never sends, is no longer recognized as one.

## [2.7.1] - 2026-11-25

### Added
- `StatTypes`: the `stat_type` values of the `statistics` schema (`OpenInterest`, `SettlementPrice`, ...), to compare `IStatisticsRecord.StatType` with instead of a bare number.
- `Datasets`: the current datasets it lacked, among them `DbixCore` (`DBIX.CORE`), `EqusMini`, `XnasBasic`, `XnysPillar`, `IfusImpact` and `XeurEobi` (18 in all).
- `DatabentoErrorCase.DatasetUnavailableRange`: the `dataset_unavailable_range` error case, which Databento answers for a range outside what the dataset makes available to the API key. It mapped to `Unknown` before.

## [2.7.0] - 2026-11-24

### Added
- `IDatabentoTimeseriesClient`: the time-series calls whose records have a record interface (CBBO, BBO, TCBBO, trades, OHLCV and statistics), returning the record interfaces (`ICbboRecord[]`, ...).
  - Code written against it takes either client, or another implementation such as a cache, chosen by configuration or replaced by a fake in tests.
  - It holds the 11 async calls for several symbols, so an implementation writes only those. `DatabentoTimeseriesClientExtensions` adds the one-symbol and synchronous forms of each; a one-symbol call sends what the clients' own one-symbol calls send.
  - `DatabentoJsonClient` and `DatabentoClient` implement it explicitly, so their own methods still return their record classes and nothing changes for existing callers.
  - Each call returns a new array the caller owns: the client's records copied into an array of the interface, which takes any implementation of it.
  - A call added to it later comes with a default implementation that throws `NotSupportedException`, so outside implementations keep compiling.

## [2.6.0] - 2026-11-24

### Changed
- The requests that carry a symbol list now send their parameters as a POST form, as Databento's own client does. These are the timeseries calls of `DatabentoJsonClient` and `DatabentoClient` (`Get*Async`, `Stream*Async` and their sync forms) and `DatabentoJsonClient.GetCostAsync`, `GetRecordCountAsync`, `GetBillableSizeAsync` and their sync forms.
  - So one request can carry the 2,000 symbols the API takes. In the query string of a GET, fewer than 300 OPRA symbols already passed the 8 KB a server accepts, and a longer list was refused before it reached Databento.
  - The parameters and answers are the same, and a 429 or 5xx answer is retried as before.
  - Compatibility: the parameters are no longer in the request's URI. A custom `IHttpTransport`, mock or cache that tells these requests apart by their URI must read the form body instead. A retry policy or cache that acts on GET only no longer acts on them, and a `BaseUri` that answers with a 301 or 302 redirect loses the form, since a redirected POST is sent again as a GET.

## [2.5.0] - 2026-11-23

### Added
- `ToJsonRecord()` extension methods, in `DbnToJsonExtensions`, for `BboRecordDbn`, `CbboRecordDbn`, `TcbboRecordDbn`, `TradeRecordDbn`, `OhlcvRecordDbn` and `StatisticsRecordDbn`, the DBN records that have a record interface. Each returns the record as the JSON model (`BboRecordJson`, ...), holding the values `DatabentoJsonClient` reads from the JSON encoding of the same record.
  - So records downloaded as DBN can be saved as JSON and read back like records downloaded as JSON.
  - An undefined `Price` on a CBBO or BBO record, or an undefined event time in the header, becomes `null`, as the JSON models hold them. Other undefined prices stay `NaN`, and an undefined receive time stays `DateTime.MinValue`.
  - `Symbol` is copied as the DBN record has it. It is `null` where the stream's metadata maps the instrument to no symbol, even for a single-symbol request, whose JSON records get the requested symbol.
  - They throw `OverflowException` when a value doesn't fit the JSON model: a CBBO trade size, or a CBBO or TCBBO bid or ask size, beyond `int.MaxValue`, or an OHLCV volume beyond `long.MaxValue`. The JSON encoding of such a record can't be read either.
- The batch split options. `DatabentoJsonClient.SubmitBatchJobAsync` and `SubmitBatchJob` take a `BatchJobRequest`, which adds `SplitDuration`, `SplitSymbols` and `SplitSize` to the fields the positional overloads take.
  - Its `Encoding`, `Compression` and `SplitDuration` are the enums `BatchEncoding`, `BatchCompression` and `BatchSplitDuration`, which hold only values the API takes. A value cast from outside the enum throws `ArgumentOutOfRangeException` before anything is sent.
  - A split option left unset isn't sent, so the API's default applies: one file per day, not split by symbol or size.
  - The positional overloads stay, still take their encoding and compression as strings, and send what they sent before.
- `JsonRecordReader`, which reads JSON records you already have, such as a downloaded batch file, as `DbnReader` does for DBN. It has an async and a sync method for each schema `DbnReader` reads.
  - It reads the JSON with or without pretty prices and timestamps. A batch job writes it without them by default.
  - A record names its symbol only when the data does, as with a batch job's `map_symbols`.
  - A line that doesn't parse, JSON that is no record (it has no `"hd"` header), or a record of another schema throws `InvalidDataException`. The stream is left open, and compressed data must be decompressed first, e.g. with `GZipStream`.
- `BatchJobStates`, constants for the batch job states (`queued`, `processing`, `done`, `expired`) that `BatchJob.State` holds and `ListBatchJobsAsync` filters on.

### Changed
- `DatabentoJsonClient`: a response read whole as a JSON array that doesn't parse throws `DatabentoException`, as a line that doesn't parse does. It threw the bare `JsonException` before.

### Deprecated
- `SymbolTypes.Nasdaq`, `OccSymbol`, `Cfi` and `Isin`. The Historical API refuses them with HTTP 400, as `stype_in` and `stype_out` alike; it takes only `raw_symbol`, `parent`, `instrument_id` and `continuous`. For OPRA options, the raw symbol is the OCC symbol.

### Fixed
- `CbboRecordJson.Price` and `BboRecordJson.Price` read a price written without pretty prices, an integer of 1e-9, scaled, as the other prices are. They read it unscaled before.

## [2.4.0] - 2026-11-18

### Added
- Streaming versions of every timeseries method that is not obsolete. `DatabentoClient` and `DatabentoJsonClient` gain `Stream*Async` methods, returning `IAsyncEnumerable<T>`, and synchronous `Stream*` methods, returning `IEnumerable<T>`, beside each `Get*Async`.
  - They yield each record as soon as it is decoded from the response, so a large request no longer has to fit in memory.
  - Only the HTTP status (429 and 5xx) is retried, before the body is read; a failure while reading the body is thrown, so no record is handed out twice.
  - The response is released when the enumeration ends, including on early exit and cancellation. Each enumeration sends a new request.
  - Records carry their `Symbol` as the array methods give it, and a JSON "no data" answer yields an empty stream.
- `DbnReader`: streams the records of DBN data the caller already has, such as a downloaded batch file, from any `Stream`.
  - It covers every record type `DatabentoClient` returns, async and sync.
  - Records whose type carries a `Symbol` take it from the data's metadata.
  - Zstandard-compressed data (`.dbn.zst`) has to be decompressed by the caller.

### Changed
- Every `Get*Async` now collects the matching stream instead of reading the whole response body into memory first. Its records are unchanged.
- `DatabentoClient`: a connection that drops while the body is read now throws the `IOException` the response stream raises. Before, it threw `HttpRequestException`. `DatabentoJsonClient` already threw the `IOException`.
- DBN data that is cut short or malformed now fails with `InvalidDataException`. Before:
  - empty data failed with `EndOfStreamException`;
  - a record cut inside its header ended the data quietly;
  - metadata whose contents overran its length failed with `EndOfStreamException`.

### Fixed
- DBN records from DBN v1 data (which the API still serves for some data, e.g. XNAS.ITCH and OPRA.PILLAR) had `Symbol` always `null`, and their `DbnMetadata` was misread after `Limit`.
  - The cause: v1 metadata carries an 8-byte `record_count` after the limit, which later versions dropped, and the decoder read the v2 layout.
  - So `STypeIn` and `STypeOut` read as `Null`, `TsOut` as `true`, and the symbol mappings were lost. `Symbols` came back empty and the requested symbols landed in `NotFound`.
  - The v1 layout is now read, and v1 records get their symbol as v2 and v3 records do.
- `DbnMetadata.FromBinaryReader` now refuses metadata it misreads, instead of quietly skipping the leftover bytes: anything but zero padding after the last field fails with `InvalidDataException`. It also refuses a DBN version other than 1 to 3, which it would otherwise read with the v2 layout.

## [2.3.0] - 2026-11-17

### Added
- Record interfaces that the JSON and DBN record classes both implement, so code can read either encoding the same way: `IRecord` and, per schema, `IBboRecord`, `ICbboRecord`, `ITcbboRecord`, `ITradeRecord`, `IOhlcvRecord` and `IStatisticsRecord`.
  - They follow the DBN layout: the header fields and the single book level sit on the record itself.
  - Where the JSON and DBN classes use different types, the interface uses the DBN type, e.g. `uint` sizes and `int` `TsInDelta`.
  - An undefined price, quantity or timestamp reads as `null`, whether the class holds `NaN`, `null`, `DateTime.MinValue` or the undefined quantity.
  - The classes implement them explicitly, so their own properties are unchanged.
- `Symbol` on `BboRecordDbn`, `CbboRecordDbn`, `TcbboRecordDbn`, `TradeRecordDbn`, `OhlcvRecordDbn` and `StatisticsRecordDbn`: the requested symbol the record belongs to.
  - It comes from the symbol mappings in the stream's metadata, for the record's instrument on the date of its `ts_recv` (`ts_event` for a bar).
  - It is `null` when the metadata maps the instrument to no symbol on that date.
  - Serializing one of these DBN records now writes a `Symbol` property too.
  - Memory, for DBN client users: each decoded record holds one more reference, 8 bytes on a 64-bit process, about 7-10% of a record's size. The symbol string itself is not copied: every record of a symbol points to the one string read from the metadata.

### Changed
- `DatabentoJsonClient`: every record of a single-symbol request now carries that symbol in `Symbol`. Before, it was `null`, since such a request sends no `map_symbols`. This is the value the DBN client's symbol mappings give. Nothing changes on the wire, and a multi-symbol or `ALL_SYMBOLS` request is unchanged.

## [2.2.0] - 2026-10-07

### Added
- `DefinitionRecordDbn` decodes every field of both DBN layouts, including `Underlying`. Before, it read 19 of them. It now has the same properties as `DefinitionRecordJson`: the leg fields come from the v3 layout, and the trading reference fields from v1.
- `ImbalanceRecordDbn.AuctionTime`: `null` when the venue doesn't set the auction time.
- `OrderBookAction.Cancel` (`'C'`) and `OrderBookAction.None` (`'N'`), which the API sends. Before, they read as `Unknown` in JSON and as an undefined enum value in DBN.
- `ListBatchJobs` / `ListBatchJobsAsync(states, since)`, with the filters `batch.list_jobs` takes.
- `BatchJob`: `UserId`, `BillId`, `StypeIn`, `StypeOut`, `Limit`, `SplitSize`, `Packaging`, `Delivery`, `PackageSize` and `Progress`.
- `BatchFile.Urls` (`BatchFileUrls`): the download URLs as the API nests them.

### Fixed
- The DBN decoders misread four record types:
  - MBO: every DBN version lays out `flags`, `channel_id`, `action` and `side` as one byte each. The decoder skipped `channel_id`, so it read the channel as `Action` and the action as `Side`.
  - tcbbo and cmbp-1 book levels: `AskPublisherId` was always 0, because the 2 reserved bytes after `bid_pb` weren't skipped.
  - cbbo-1s / cbbo-1m: the book level was read 8 bytes early, so every bid, ask, size and publisher was wrong.
- `BatchJob.JobId` was always `null`: the API sends the ID as `id`, not `job_id`. A job read from the client couldn't be passed to `GetBatchJobDetails` or `ListBatchFiles`.
- `GetBatchJobDetails` / `SubmitBatchJob` failed on every job: the API sends `symbols` as one comma-joined string, which `BatchJob.Symbols` couldn't read. It now reads a string or an array.
- `BatchFile.HttpsUrl` and `.FtpUrl` were always `null`: the API nests them under `urls`. A listed file can now be passed straight to `DownloadBatchFile`.
- `ListBatchJobs(dataset, state)` ignored both filters: the API takes `states`, not `state`, and has no dataset filter. The state filter now works.

### Changed
- Serializing a batch model with this library now writes what the API sends, so JSON stored by an earlier version reads back differently:
  - `BatchJob.JobId` is written as `id`, not `job_id`.
  - `BatchJob.Symbols` is written as one comma-joined string. It still reads either a string or an array.
  - `BatchFile` writes its URLs under `urls`, not as `https_url` / `ftp_url`. A URL set through `HttpsUrl` / `FtpUrl` isn't written.
- A call to `ListBatchJobs` / `ListBatchJobsAsync` with no arguments now binds to the new `(states, since)` overload, with the same result: every job. The obsolete overload now requires its `dataset` argument, so a call that names only `state:` has to move to `states:`. A call that passes a bare `null` is now ambiguous and needs a named argument.
- `DefinitionRecordJson.ContractMultiplier` read the venue's "undefined" value as a real multiplier of 2,147,483,647. It was read like a price, but `contract_multiplier` is an integer whose undefined value is the largest 32-bit integer, which the API sends as a number, not `null`. It now reads as `double.NaN`, like the model's undefined prices, so test for it with `double.IsNaN` (any comparison with NaN is false). A string form is no longer scaled as a fixed-point price, and a value outside 32 bits now fails instead of passing. OPRA.PILLAR and GLBX.MDP3 both leave it undefined, and the doc no longer suggests that options carry 100.

### Deprecated
These are marked `[Obsolete]` and will be removed in the next major version:
- `ListBatchJobs(dataset, state)`: the API has no dataset filter. Use `ListBatchJobs(states, since)`.
- `BatchJob.Files`: the job responses list no files. Use `ListBatchFiles`.
- `ImbalanceRecordDbn.AuctionTimeUtc`: it reads an undefined auction time as `DateTime.MinValue`. Use `AuctionTime`.

## [2.1.0] - 2026-10-07

### Added
- `UnitPriceInfo.UnitPrices`: the price per GB for each schema, keyed by schema name, as `metadata.list_unit_prices` sends it.
- `DatasetCondition.Date`: the day the condition describes.
- `DefinitionRecordJson`: the 54 fields the API sends that weren't mapped. Among them:
  - currencies, lot and trade-size limits, maturity parts, `UnderlyingId` and `RawInstrumentId`, `Group`, `MatchAlgorithm`, `UnitOfMeasure`;
  - `TradingReferencePrice` / `TradingReferenceDate`, sent in the DBN v1 layout only (e.g. OPRA.PILLAR, XNAS.ITCH);
  - the `Leg*` fields of multi-leg instruments, sent in the DBN v3 layout only (e.g. GLBX.MDP3).
- `ImbalanceRecordJson.AuctionTime`: the scheduled auction time as the venue sends it; `null` where the venue doesn't set it (e.g. XNAS.ITCH).
- `DateRange.Schemas`: the available range of each schema, from `metadata.get_dataset_range`, as `SchemaRange` values.
- `SymbologyResolution.Message` and `.Status`: the summary of a `symbology.resolve` call.

### Fixed
- `GetDatasetCondition` / `GetDatasetConditionAsync` with a date returned the dataset's **first** day instead of the requested one. The client sent `date=`, which `metadata.get_dataset_condition` ignores; it now sends `start_date` and `end_date`, and returns `null` for a day without an entry (a weekend, or before the dataset starts). A day after the dataset's available end throws `DatabentoHttpException` (`422`). Without a date it returns the most recent day, as documented, instead of the oldest.
- `ListConditions` / `ListConditionsAsync` always failed with `404 Not Found`: `metadata.list_conditions` doesn't exist. They now call `metadata.get_dataset_condition`, and `endDateStr` is documented as inclusive, which is how the API reads it.

### Deprecated
These are marked `[Obsolete]` and will be removed in the next major version:
- `GetSymbolMappings` / `GetSymbolMappingsAsync`: they always fail with `400`, because `timeseries.get_range` has no `symbol_mapping` schema. Use `ResolveSymbols`.
- `GetOhlcvEod` / `GetOhlcvEodAsync` (both clients): no dataset serves the `ohlcv-eod` schema. Use `GetOhlcv1d`.
- Properties the API never sends, so they are always `null` or `0`:
  - `UnitPriceInfo.UnitPrice`; use `UnitPrices`.
  - `DatasetCondition.DateGenerated`.
  - `PublisherInfo.Name`.
  - `FieldInfo.Description`.
  - `BboRecordJson.TsInDelta`.
  - `TcbboRecordJson.Depth` and `.Sequence`.
  - `Cmbp1RecordJson.Depth` and `.Sequence`.
  - In the DBN records, the same fields read bytes the format reserves, so they are always 0 too, and the decoder no longer reads them. Nothing else changes, because every other field keeps its offset:
    - `BboRecordDbn.TsInDelta`.
    - `TcbboRecordDbn.Depth` and `.Sequence`.
    - `Cmbp1RecordDbn.Depth` and `.Sequence`.

## [2.0.1] - 2026-10-07

### Fixed
- `ResolveSymbols` / `ResolveSymbolsAsync` returned every interval with `Symbol`, `StartDate` and `EndDate` all `null`. `MappedSymbol` was mapped to `symbol`, `start_date` and `end_date`, but `symbology.resolve` sends each interval as `s`, `d0` and `d1`. Whether a symbol resolved was still visible (its interval list was non-empty), but not what it resolved to or when.
- `MappedSymbol.EndDate` is documented as the **exclusive** end of the interval, which is what the API sends in `d1` (a contract expiring on 2022-05-20 resolves to an interval ending 2022-05-21).

## [2.0.0] - 2026-10-06

### Fixed
- `ResolveSymbols` / `ResolveSymbolsAsync` resolved only the **last** symbol of a multi-symbol request ([#27](https://github.com/mrut2pac/Databento.CSharpApiClient/issues/27)). Each symbol went out as its own repeated `symbols` form field and `symbology.resolve` keeps only the last one, so every other symbol was silently absent from `result` — indistinguishable from not being listed. The symbols now travel in one comma-joined field, as `batch.submit_job` and the timeseries endpoints already send them.
- `GetStatistics` / `GetStatisticsAsync` (JSON) failed on any response carrying a quantity outside 32 bits — including `INT64_MAX`, which the API sends when a statistic has no quantity — so in practice every futures statistics request threw.
- `GetStatistics` / `GetStatisticsAsync` (DBN) misread every field after `price` on DBN v3 data. The API serves newer data as DBN v3 (e.g. GLBX.MDP3 in 2024), whose 80-byte Statistics record widens `quantity` to 64 bits; the decoder read 32, which shifted `sequence`, `ts_in_delta`, `stat_type`, `channel_id`, `update_action` and `stat_flags` without any error. Some older data (e.g. XNAS.ITCH in 2022) still arrives as v1, so both layouts are now decoded, chosen by record length.
- `GetStatus` / `GetStatusAsync` (JSON) threw on every record: the API sends `action`, `reason` and `trading_event` as numeric codes, not strings.
- `StatisticsRecordDbn.TsRefUtc` decoded DBN's undefined timestamp (`u64::MAX`) as `DateTime.MinValue`; it is now `null`, as in the JSON encoding.
- `GetDefinitions` / `GetDefinitionsAsync` (DBN) misread definitions in both layouts the API serves:
  - DBN v1 (360 bytes; e.g. OPRA.PILLAR, XNAS.ITCH): `StrikePrice` was read from the wrong offset (a 4295 SPXW call decoded as 2050.85), and `InstrumentClass` was always `null`.
  - DBN v3 (520 bytes; e.g. GLBX.MDP3): every field after `max_price_variation` was misread, including `RawSymbol`, `Exchange`, `Asset`, `Cfi`, `SecurityType`, `StrikePrice`, `InstrumentClass` and `Action`.
  - Both layouts are now decoded by record length, with every offset verified against live records; any other length is refused with `InvalidDataException` instead of being misread. An undefined `Expiration` / `Activation` (`u64::MAX`) is now `null`.
- `DefinitionRecordJson.Action` was always `null`: it was mapped to `action`, but the API sends `security_update_action`.

### Changed
- **Breaking (public property types), required by the fixes above — the next release is therefore 2.0.0:**
  - `StatisticsRecordJson.Quantity` and `StatisticsRecordDbn.Quantity`: `int` → `long`. Binary-breaking; source-breaking where `Quantity` is assigned to an `int`.
  - `StatusRecordJson.Action`, `Reason` and `TradingEvent`: `string` → `ushort`, matching `StatusRecordDbn`. These never deserialized from a live response before, so no working caller depended on the string form.
  - The `is_trading` / `is_quoting` / `is_short_sell_restricted` docs now list `"~"` (not available), which the API sends, instead of `"U"`.

## [1.4.0] - 2026-09-17

### Added
- `DatabentoOptions.RequestCompressedResponses` — defaults to `true`, set it to `false` to work around an intermediary that mishandles a content encoding.

### Changed
- Requests now negotiate a compressed response. Both `DatabentoClient` and `DatabentoJsonClient` build their `HttpClient` on a handler with `AutomaticDecompression` enabled, so the client sends `Accept-Encoding` and the runtime transparently decodes whatever `Content-Encoding` the API answers with. Previously neither client sent the header and every response arrived uncompressed.
- Nothing in the response handling. Decompression happens in the transport, below the deserializer, so a response stream reads exactly as it did before and prices, timestamps, symbols and DBN framing are untouched.
- `DownloadBatchFileAsync` is deliberately exempt and sends no `Accept-Encoding`. A batch artifact is already compressed, so negotiating it back gains nothing — and were such a file ever served with a `Content-Encoding` header, the runtime would decode it in flight and hand back bytes matching neither the file name it is saved under nor its published hash. The exemption applies only to the built-in transport; a caller supplying its own `IHttpTransport` owns that decision for every request.

**Impact:** transparent and backward compatible. Market data is highly repetitive, so a timeseries response is substantially smaller on the wire — one session of option CBBO measured 117 KB uncompressed against 8.1 KB gzipped, and the ratio will vary by schema and symbol count. The saving is bandwidth and transfer time only: the decompressed bytes the caller deserializes are identical, so nothing downstream changes and peak memory is unchanged.

This is deliberately transport-level rather than the API's own `compression` query parameter, which frames the payload itself and would require a decoder this package does not carry — zero runtime dependencies is the point of it.

## [1.3.0] - 2026-09-17

### Added
- `Symbol` on every JSON record type returned by `timeseries.get_range` — `BboRecordJson`, `CbboRecordJson`, `Cmbp1RecordJson`, `DefinitionRecordJson`, `ImbalanceRecordJson`, `MboRecordJson`, `Mbp1RecordJson`, `Mbp10RecordJson`, `OhlcvRecordJson`, `StatisticsRecordJson`, `StatusRecordJson`, `TbboRecordJson`, `TcbboRecordJson`, `TradeRecordJson`. Populated from the API's `map_symbols` field; `null` when the request did not ask for it.

### Changed
- A timeseries request covering **more than one symbol** — several symbols, or `ALL_SYMBOLS` — now sends `map_symbols=true`. The response interleaves the requested symbols, so each record has to name its own; previously a caller had to resolve `instrument_id` through a separate `symbology.resolve` call to attribute them.
- A **single-symbol** request is unchanged and deliberately does not send it. The caller already knows the symbol, and `map_symbols` repeats it on every record rather than sending it once per response — roughly 10% payload growth for no information.

**Impact:** additive. Existing single-symbol callers see byte-identical requests and responses. Multi-symbol callers get a slightly larger response carrying the new field; deserialization of a response without it is unaffected, and `Symbol` is simply `null`. The DBN binary path is untouched — DBN carries symbol mappings in its metadata already.

## [1.2.3] - 2026-06-24

### Fixed
- README LICENSE link now uses an absolute GitHub URL so it resolves on the NuGet package page (relative links parked on the package page).

## [1.2.2] - 2026-06-15

### Added
- Symbol package (`.snupkg`) and Source Link for step-into debugging.

### Fixed
- JSON client returned zero records for responses whose numeric fields are string-encoded (`pretty_px=true`, e.g. `"price":"4.000000000"`): such values now read into the numeric DTO properties via `JsonNumberHandling.AllowReadingFromString`.
- A record that fails to deserialize now throws `DatabentoException` instead of being silently dropped, so a parse failure can no longer masquerade as an empty result.

## [1.2.1] - 2026-06-13

### Changed
- README updated to reflect full v1.2.0 schema coverage
- NuGet `PackageReleaseNotes` expanded to the full v1.2.0 Added/Fixed entries

## [1.2.0] - 2026-06-13

### Added
- **`DatabentoJsonClient` — complete Historical API JSON coverage**
  - New timeseries schemas: `mbo`, `mbp-10`, `bbo-1s`, `bbo-1m`, `tbbo`, `tcbbo`, `cmbp-1`, `status`, `imbalance`, `symbol_mapping`
  - New metadata endpoints: `metadata.list_conditions`, `metadata.get_record_count`, `metadata.get_billable_size`, `metadata.get_cost`
  - All new methods have sync + async variants and single-symbol / multi-symbol overloads
- **`DatabentoClient` (DBN binary) — complete schema coverage**
  - New record types: `MboRecordDbn`, `Mbp10RecordDbn`, `TbboRecordDbn`, `TcbboRecordDbn`, `Cmbp1RecordDbn`, `BboRecordDbn`, `StatusRecordDbn`, `ImbalanceRecordDbn`, `StatisticsRecordDbn`, `DefinitionRecordDbn`, `SymbolMappingRecordDbn`
  - Adaptive MBO body layout: handles both DBN v1 (40-byte body, no `channel_id`) and v2 (48-byte body) records transparently
- Unit and integration tests for every new schema and endpoint

### Fixed
- TBBO DBN decoder now correctly accepts rtype `0x01` (`Mbp1`) as sent by the live Databento API; TBBO and MBP-1 share the same binary layout

## [1.1.0] - 2026-06-12

### Added
- `DatabentoErrorCase` typed enum on `DatabentoHttpException` — callers can now branch on `ex.ErrorCase` instead of comparing raw error-case strings
- `DatabentoHttpException.Create(statusCode, body)` factory that parses the Databento JSON error envelope and populates both `StatusCode` and `ErrorCase`

## [1.0.1] - 2026-06-12

### Fixed
- `NanoPriceConverter`: corrected a Write/Read round-trip asymmetry where prices written by the converter could not be correctly recovered on the read path

## [1.0.0] - 2026-06-12

Initial release.

### Added
- `DatabentoJsonClient` — Historical API, JSON encoding
  - Timeseries: `cbbo-1s`, `cbbo-1m`, `ohlcv-1s/1m/1h/1d/eod`, `trades`, `mbp-1`, `statistics`, `definition`
  - Metadata: `list_datasets`, `list_schemas`, `list_publishers`, `list_fields`, `list_unit_prices`, `get_dataset_condition`, `get_dataset_range`
  - Batch: `submit_job`, `list_jobs`, `get_job_details`, `list_files`, `download`
  - Symbology: `resolve`
- `DatabentoClient` — Historical API, DBN binary encoding
  - Schemas: `cbbo-1s`, `cbbo-1m`, `trades`, `mbp-1`
  - Full DBN metadata + framing decoder
- HTTP retry with exponential back-off and jitter
- Zero external dependencies — pure `System.Text.Json` on .NET 8+

[Unreleased]: https://github.com/mrut2pac/Databento.CSharpApiClient/compare/v4.2.2...HEAD
[4.2.2]: https://github.com/mrut2pac/Databento.CSharpApiClient/compare/v4.2.1...v4.2.2
[4.2.1]: https://github.com/mrut2pac/Databento.CSharpApiClient/compare/v4.2.0...v4.2.1
[4.2.0]: https://github.com/mrut2pac/Databento.CSharpApiClient/compare/v4.1.1...v4.2.0
[4.1.1]: https://github.com/mrut2pac/Databento.CSharpApiClient/compare/v4.1.0...v4.1.1
[4.1.0]: https://github.com/mrut2pac/Databento.CSharpApiClient/compare/v4.0.1...v4.1.0
[4.0.1]: https://github.com/mrut2pac/Databento.CSharpApiClient/compare/v4.0.0...v4.0.1
[4.0.0]: https://github.com/mrut2pac/Databento.CSharpApiClient/compare/v3.0.0...v4.0.0
[3.0.0]: https://github.com/mrut2pac/Databento.CSharpApiClient/compare/v2.10.0...v3.0.0
[2.10.0]: https://github.com/mrut2pac/Databento.CSharpApiClient/compare/v2.9.1...v2.10.0
[2.9.1]: https://github.com/mrut2pac/Databento.CSharpApiClient/compare/v2.9.0...v2.9.1
[2.9.0]: https://github.com/mrut2pac/Databento.CSharpApiClient/compare/v2.8.0...v2.9.0
[2.8.0]: https://github.com/mrut2pac/Databento.CSharpApiClient/compare/v2.7.2...v2.8.0
[2.7.2]: https://github.com/mrut2pac/Databento.CSharpApiClient/compare/v2.7.1...v2.7.2
[2.7.1]: https://github.com/mrut2pac/Databento.CSharpApiClient/compare/v2.7.0...v2.7.1
[2.7.0]: https://github.com/mrut2pac/Databento.CSharpApiClient/compare/v2.6.0...v2.7.0
[2.6.0]: https://github.com/mrut2pac/Databento.CSharpApiClient/compare/v2.5.0...v2.6.0
[2.5.0]: https://github.com/mrut2pac/Databento.CSharpApiClient/compare/v2.4.0...v2.5.0
[2.4.0]: https://github.com/mrut2pac/Databento.CSharpApiClient/compare/v2.3.0...v2.4.0
[2.3.0]: https://github.com/mrut2pac/Databento.CSharpApiClient/compare/v2.2.0...v2.3.0
[2.2.0]: https://github.com/mrut2pac/Databento.CSharpApiClient/compare/v2.1.0...v2.2.0
[2.1.0]: https://github.com/mrut2pac/Databento.CSharpApiClient/compare/v2.0.1...v2.1.0
[2.0.1]: https://github.com/mrut2pac/Databento.CSharpApiClient/compare/v2.0.0...v2.0.1
[2.0.0]: https://github.com/mrut2pac/Databento.CSharpApiClient/compare/v1.4.0...v2.0.0
[1.4.0]: https://github.com/mrut2pac/Databento.CSharpApiClient/compare/v1.3.0...v1.4.0
[1.3.0]: https://github.com/mrut2pac/Databento.CSharpApiClient/compare/v1.2.3...v1.3.0
[1.2.3]: https://github.com/mrut2pac/Databento.CSharpApiClient/compare/v1.2.2...v1.2.3
[1.2.2]: https://github.com/mrut2pac/Databento.CSharpApiClient/compare/v1.2.1...v1.2.2
[1.2.1]: https://github.com/mrut2pac/Databento.CSharpApiClient/compare/v1.2.0...v1.2.1
[1.2.0]: https://github.com/mrut2pac/Databento.CSharpApiClient/compare/v1.1.0...v1.2.0
[1.1.0]: https://github.com/mrut2pac/Databento.CSharpApiClient/compare/v1.0.1...v1.1.0
[1.0.1]: https://github.com/mrut2pac/Databento.CSharpApiClient/compare/v1.0.0...v1.0.1
[1.0.0]: https://github.com/mrut2pac/Databento.CSharpApiClient/releases/tag/v1.0.0
