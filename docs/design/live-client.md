# Live API client (`DatabentoLiveClient`) — design

Status: approved, 2026-12-21. Issue: [#14](https://github.com/mrut2pac/Databento.CSharpApiClient/issues/14). Follow-ups that reuse this client: #81 (equities), #82 (OPRA).

## Intent

Add a client for Databento's Live API (real-time data over the Live Subscription Gateway) while the account holds a CME (GLBX.MDP3) live license, so the
client can be built and verified against the real gateway now. The client will be onboarded to MDS, but the CME live subscription will not be kept
unless futures are actively traded, so everything that needs the real gateway (the live tests, and the open protocol questions below) must be settled
while the license is active. The goal is a correct, complete client that follows the official C++ client (`databento-cpp`, `LiveBlocking`) closely, so
behavior matches what Databento's own clients do, and that MDS can run long-lived, which is why automatic reconnection is in scope.

## Goals

- One `DatabentoLiveClient` per gateway session: connect (TCP), CRAM-authenticate, subscribe any number of times (several schemas and symbol sets on one
  connection), start, then read a single mixed stream of typed DBN records.
- Heartbeats: consumed internally by default, delivered to the caller when configured.
- Reconnection: automatic reconnect-and-resubscribe when configured, as many callers will want; otherwise errors surface to the caller, who can call
  `ReconnectAsync` + `ResubscribeAsync` themselves (the C++ model).
- Records carry `Symbol`, filled from the stream's symbol-mapping records, as historical DBN records carry it from metadata.
- CME: raw-symbol and parent-symbol subscriptions; the trades, tbbo, mbp-1 and mbo schemas; the mbo snapshot on subscribe. The license does not
  cover mbo, so mbo is built and unit-tested but not verified live.
- Unit tests over a fake duplex stream; a live round-trip test against GLBX.MDP3.
- Once the license lapses, the live tests skip, so whatever the live runs establish about the protocol (the session-start line, record types, the
  stype bytes, the control-message replies) is written into unit tests as invented fixtures of the same shape, so the client stays covered without the
  gateway.

## Non-goals

- A callback/background-thread client (`LiveThreaded`). In C#, `await foreach` over an `IAsyncEnumerable` already frees the caller's thread; a caller wanting
  a background loop wraps it in `Task.Run`.
- A channel fan-out to several concurrent consumers.
- `ts_out=1` (gateway send timestamps appended to records). Left out; can be added later.
- JSON or CSV live encodings. DBN only.
- Equities and OPRA specifics (#81, #82), beyond what falls out of a generic client.

## Anti-goals

- Silently dropping or misattributing records. In particular, a record whose schema cannot be determined must not be decoded as the wrong type (see the
  tbbo/mbp-1 ambiguity below).
- Hiding a data gap: an automatic reconnect loses the records sent while disconnected, and the caller must be able to know it happened.
- Adding a NuGet dependency beyond `ZstdSharp.Port` on .NET 8 (below).

## Constraints

- .NET 8 and .NET 11, `System.Text.Json`-only, no NuGet dependencies but `ZstdSharp.Port` on .NET 8; zero warnings; XML docs on every public member; repo conventions in `CLAUDE.md`
  (explicit types, Allman, 200-char lines, `DateTimeOffset` for API parameters).
- Never commit real market data: unit-test fixtures are invented records; the live test keeps nothing.
- Code PR and version bump are separate PRs; this work adds a CHANGELOG `[Unreleased]` entry only.

## Approaches considered

- **A. Pull model, after C++ `LiveBlocking` (chosen).** The caller drives: `ConnectAsync` → `SubscribeAsync`… → `StartAsync` → `await foreach` over
  `ReadAllAsync()`. Errors surface at the call site; back-pressure is natural (a slow reader reads slowly and the gateway's slow-reader warning reaches the
  caller). Closest to the official C++ core client and the smallest to build. Heartbeat delivery and auto-reconnect are options on it.
- **B. Callbacks, after C++ `LiveThreaded`.** The library runs the loop on its own thread and calls back. Rejected: in C# it adds threading and error routing
  for no gain over `await foreach`; its one real advantage (restart on error) is provided by A's auto-reconnect option instead.
- **C. Background reader fanning out to typed channels.** Rejected for now: a slow consumer either buffers without bound or stalls the others, hiding the
  gateway's slow-reader semantics. Could be layered over A later.

A is chosen, with heartbeat delivery and auto-reconnect configurable.

## Protocol (from the issue's live verification and the C++ client)

- Host `{dataset lower-cased, '.'→'-'}.lsg.databento.com`, port 13000, plain TCP, no TLS. Both overridable.
- Control messages are `\n`-terminated lines of `|`-joined `key=value` pairs.
- Handshake: gateway sends `lsg_version=<v>` (logged/kept, not checked), then a line starting `cram=`; the challenge is the text after the first `=`. Client
  sends `auth=<sha256hex("{challenge}|{api_key}")>-<last 5 chars of key>|dataset=<DS>|encoding=dbn|ts_out=0|compression=<none|zstd>|client=<user agent>`, then
  `|heartbeat_interval_s=<n>` if set, then `|slow_reader_behavior=<warn|skip>` if set. Gateway answers `success=1|session_id=<id>` or
  `success=0|error=<msg>`. A missing `success` key is an error. Connect timeout 10 s; one 30 s deadline across the whole handshake (C++ values).
- Subscribe: `schema=<s>|stype_in=<t>[|start=<unix ns>]|id=<n>|symbols=<csv>|snapshot=<0|1>|is_last=<0|1>`, symbols chunked at 500 per line, `is_last=1`
  only on the last chunk. Empty symbol list is an `ArgumentException`. Snapshot and `start` are mutually exclusive in the API (C++ offers no start with
  snapshot).
- Session start: `start_session\n` (C++). The gateway also accepts the Python client's `start_session=0\n` (verified live 2026-12-21).
- After start the gateway sends a DBN metadata header (the version is in the stream, not negotiated; expect v3 for GLBX.MDP3, but v1–v3 are read), then
  records, interleaving data records with symbol-mapping (0x16), system (0x17) and error (0x15) records.
- Heartbeat timeout: if nothing at all is read for `heartbeat interval + 5 s` (default interval 30 s, so 35 s), the session is considered dead.

## Zstandard

Zstd comes in for the live client and the historical one, as its own `feat:` PR that lands before the live client, which then uses it.

- **Targets:** the library targets `net8.0` and `net11.0`. On .NET 11 it uses the built-in `System.IO.Compression.ZstandardStream` (shipped in
  .NET 11; checked on runtime 11.0.1: a round trip compiles and runs with no preview or experimental warning), so it has no NuGet dependency there. On .NET 8
  it uses `ZstdSharp.Port`, a pure C# port of zstd (MIT, no native binaries), referenced for `net8.0` only. One internal `Zstd.CreateDecompressor(Stream)`
  hides the difference.
- **Dependency wording:** reworded in the README, the package description and `CLAUDE.md`: no NuGet dependencies on .NET 11, one managed package
  (`ZstdSharp.Port`) on .NET 8. The "Keep NuGet dependencies to the minimum" rule in `CLAUDE.md` names it as the one there is.
- **Live:** `DatabentoLiveOptions.Compression` (`None` default / `Zstd`), sent as `compression=` in the auth request. With zstd the gateway
  compresses everything after the handshake, the DBN metadata and records; the client wraps the socket's read side in the decompressor after the auth
  reply. To verify live while the license lasts: that the stream after `start_session` is one zstd frame stream, and that heartbeats and the silence
  timeout still behave (a decompressor may hold back bytes).
- **Historical:**
  - `DbnReader` reads zstd-compressed DBN (`.dbn.zst`, such as batch files) itself: it recognizes the zstd frame magic (`28 B5 2F FD`) and decompresses;
    plain DBN reads as before. `DbnReader`'s docs stop telling callers to bring their own zstd library; writing `.dbn.zst` and reading zstd JSON still need one.
  - Timeseries requests can ask the API for `compression=zstd` (`DatabentoHistoricalOptions.Compression`, `None` default, keeping today's gzip
    negotiation) for DBN and JSON responses. Whether to make zstd the default is decided by measuring size and time against gzip on a live request; it
    changes the wire, so the release that ships it runs the live tests.
- **CI and tests:** CI installs the .NET 8 and 11 SDKs and builds and tests both targets; the unit-test projects multi-target `net8.0;net11.0`, so
  every decoding test runs over both zstd implementations. Fixtures for zstd are invented DBN, compressed in the test.

## Public API

```csharp
public sealed class DatabentoLiveClient : IDisposable, IAsyncDisposable
{
    public DatabentoLiveClient(DatabentoLiveOptions options);

    public string Dataset { get; }          // after ConnectAsync
    public string SessionId { get; }        // after authentication
    public DbnMetadata Metadata { get; }    // after StartAsync

    public Task ConnectAsync(string dataset, CancellationToken cancellationToken = default);
    // start: null = live only; a time = replay from it (by ts_event, inclusive); ReplayWindowStart = everything the gateway still holds (sends start=0)
    public static readonly DateTimeOffset ReplayWindowStart;   // DateTimeOffset.UnixEpoch, sent as 0
    public Task<int> SubscribeAsync(string schema, string stypeIn, IReadOnlyList<string> symbols, DateTimeOffset? start = null, CancellationToken cancellationToken = default);
    public Task<int> SubscribeWithSnapshotAsync(string schema, string stypeIn, IReadOnlyList<string> symbols, CancellationToken cancellationToken = default);
    public Task UnsubscribeAsync(string schema, string stypeIn, IReadOnlyList<string> symbols, CancellationToken cancellationToken = default);
    public IReadOnlyList<LiveSubscriptionInfo> ActiveSubscriptions { get; }
    public Task<DbnMetadata> StartAsync(CancellationToken cancellationToken = default);
    public IAsyncEnumerable<IRecord> ReadAllAsync(CancellationToken cancellationToken = default);

    public Task ReconnectAsync(CancellationToken cancellationToken = default);   // new session, same dataset; does not resubscribe
    public Task<bool> ResubscribeAsync(CancellationToken cancellationToken = default); // resends the subscriptions in order; start per ReconnectReplay; whether the gap is replayed

    public event EventHandler<LiveReconnectedEventArgs> Reconnected; // raised after an automatic reconnect
}
```

Schema and stype strings use the existing `Schema` / `SymbolTypes` constants. Sync wrappers: the client is async by nature; the repo convention of a sync
counterpart for every `Async` method applies to request/response calls, and the live client offers sync `Connect`, `Subscribe`, `Start` wrappers but no
sync `ReadAll` (a `ToBlockingEnumerable()` is one line for a caller).

Typed helpers on the mixed stream are not needed: callers pattern-match (`if (record is TbboRecordDbn t)`).

### `DatabentoLiveOptions` (new; the live client's only options)

- `ApiKey` (required) and `UserAgent` (sent as `client=`), as `DatabentoHistoricalOptions` has them.

- `GatewayHost` (null = derived from dataset), `GatewayPort` (13000).
- `HeartbeatInterval` (`TimeSpan?`, null = gateway default 30 s; sent as `heartbeat_interval_s`; validated 5–1800 s).
- `DeliverHeartbeats` (`bool`, default `false`): when false, heartbeat system records are consumed internally; other system records are always delivered.
- `SlowReaderBehavior` (`Warn` / `Skip`), sent only when set; unset, the gateway skips (Databento's docs), for mbp-1, mbp-10, cmbp-1, bbo and cbbo only.
- `AutoReconnect` (`bool`, default `false`, mirroring C++, which restarts only when asked), `MaxReconnectAttempts` (default 60, below),
  `ReconnectBaseDelay` / `MaxReconnectDelay` (exponential backoff, defaults 1 s / 30 s, as `DatabentoHistoricalOptions` retry delays).
- `ReconnectSnapshot` (`Resend` default / `None`): whether a reconnect asks again for the snapshot of a subscription made with one (below). Applies to
  automatic reconnects and to `ResubscribeAsync`.
- `ReconnectReplay` (`None` default / `FromLastRecord`): whether a reconnect replays the gap (below). Applies to automatic reconnects and to
  `ResubscribeAsync`.
- `ConnectTimeout` (10 s), `AuthenticationTimeout` (30 s).

Prerequisite: a separate `refactor!:` PR renames `DatabentoOptions` to `DatabentoHistoricalOptions` outright before this
work, with no obsolete alias: 4.0.0 is breaking anyway, and the codebase stays clean. The live client does not take historical options.

### New record types (`DataModel/Dbn`, all `IRecord`)

- `SymbolMappingRecordDbn`: `STypeIn`, `STypeInSymbol`, `STypeOut`, `STypeOutSymbol`, `StartUtc`, `EndUtc`. v2/v3 layout 176 bytes (stype bytes + 71-char
  symbols); v1 layout 80 bytes (22-char symbols, no stype bytes).
- `SystemRecordDbn`: `Message`, `Code` (`LiveSystemCode?`: Heartbeat 0, SubscriptionAck 1, SlowReaderWarning 2, ReplayCompleted 3, EndOfInterval 4,
  UnsubscribeAck 5; null for 255/unset and for v1), `IsHeartbeat` (code, or a `"Heartbeat"` message prefix when the code is unset). v2/v3 320 bytes, v1 80.
- `ErrorRecordDbn`: `Message`, `Code` (`LiveErrorCode?`: AuthFailed 1, ApiKeyDeactivated 2, ConnectionLimitExceeded 3, SymbolResolutionFailed 4,
  InvalidSubscription 5, InternalError 6, SkippedRecordsAfterSlowReading 7, ReplayDataAgedOut 8), `IsLast`. v2/v3 320 bytes, v1 80.

The version of the layout to read comes from the stream's metadata version (record length is checked against it).

These three have no record interface beyond `IRecord` and no JSON counterpart in live, so they get no `ToJsonRecord()`; any reflection check over DBN
records (`DbnToJsonExtensionsTests`) lists them as exceptions.

## Reading the mixed stream

A new internal live decoder (alongside `DbnDecoder`, sharing its buffer approach) reads the metadata header, then dispatches each record by rtype to the
existing `*RecordDbn.Read` span readers:

| rtype | record |
|---|---|
| 0x00 | `TradeRecordDbn` |
| 0x01 | `Mbp1RecordDbn` or `TbboRecordDbn` — by subscribed schema (below) |
| 0x0A | `Mbp10RecordDbn` |
| 0xA0 | `MboRecordDbn` |
| 0x12 / 0x13 / 0x14 / 0x18 | status / definition / imbalance / statistics |
| 0x20–0x24 | `OhlcvRecordDbn` |
| 0xB1, 0xC0–0xC4 | CMBP-1, CBBO, TCBBO, BBO |
| 0x15 / 0x16 / 0x17 | error / symbol mapping / system |

**tbbo vs mbp-1.** Both send rtype 0x01 in the same layout. The client knows which of the two schemas the session subscribed: with only one, 0x01 decodes
as that one. Subscribing to both tbbo and mbp-1 in one session throws `InvalidOperationException` at `SubscribeAsync`. Verified live 2026-12-21: with
both subscribed for ESH7 every record came as 0x01, and the trades of both schemas arrived with the same (ts_recv, sequence), so they cannot be told
apart; the gateway sends DBN v3 and refuses an auth `version` or `dbn_version` parameter ("Unknown auth param"), so there is no asking for v4. DBN v4
gives TBBO its own rtype, 0xC5 (`RType.Tbbo`); should the gateway start sending v4 streams, 0xC5 decodes as tbbo and the restriction is lifted for them.

An unknown rtype throws `InvalidDataException` (stream integrity is lost otherwise only if the length byte is wrong; skipping by length is possible, but an
unknown type in a stream we subscribed ourselves signals a decoder gap that should be loud).

### Symbols

A live symbol map, `instrument_id → symbol`, updated by every symbol-mapping record, keyed on `hd.instrument_id`. **The value is the contract's raw
symbol (`stype_out_symbol`), as C++ `PitSymbolMap` stores it** For a parent subscription `ES.FUT` the gateway sends one
mapping per contract (`stype_in_symbol = ES.FUT`, `stype_out_symbol = ESZ6`), so each record's `Symbol` names its own contract; the input symbol stays
available on the delivered `SymbolMappingRecordDbn`. This departs from `IRecord.Symbol`'s current doc ("in the request's input symbology"): that doc and
the `*RecordDbn.Symbol` docs gain a sentence that records from `DatabentoLiveClient` carry the instrument's raw symbol, and the CHANGELOG says so.

Symbol-mapping records are always delivered (C++ delivers them).

## Errors and reconnects

- Handshake failure (`success=0`, missing CRAM, connection closed) → `DatabentoLiveException` with the gateway's message.
  A refusal for a missing license gets `Reason = LicenseRequired`, so callers such as MDS and the live tests can tell it from other refusals; it is
  never retried by auto-reconnect. The gateway signals it two ways, both verified live 2026-12-21, and both by text only. The text chooses nothing but the `Reason`: with another, the login is
  refused as `AuthenticationFailed` and the schema's error record is delivered before a `ConnectionClosed`, neither of them retried:
  - at login, for a dataset without a live license: `success=0|error=A live data license is required to access XNAS.ITCH.`;
  - after `start_session`, for a schema the license does not cover: an error record, code 255 (unset), `is_last=1`, `"Not authorized for mbo schema"`,
    after which the gateway closes the connection. The client raises it from `ReadAllAsync` as `LicenseRequired` rather than delivering it and then
    failing on the close.
- Heartbeat timeout, connection reset, EOF → `DatabentoLiveException` (`Reason = HeartbeatTimeout | ConnectionClosed`) from `ReadAllAsync`, unless
  auto-reconnect handles it.
- What the client does goes by codes, times and what it has sent itself, not by the texts of system and error records, which are no part of DBN and may change at any time. The exceptions are the
  license above, and a heartbeat without a code (DBN v1), which DBN itself defines by its text. The texts quoted in this document are what the gateway sent on the day, for people to recognize.
- Error records (0x15) are delivered as records. Fatal codes (AuthFailed, ApiKeyDeactivated, ConnectionLimitExceeded, InvalidSubscription, InternalError, ReplayDataAgedOut) are not
  retried by auto-reconnect: after delivering the record, the following disconnect is raised, not reconnected. The gateway closes the connection after
  a fatal error record (verified: InvalidSubscription for a bad start time or an unsupported snapshot). SymbolResolutionFailed is not fatal: verified
  live, `"Failed to resolve symbol: ZZZZ9"` (code 4) comes alongside the subscription's ack and the good symbols keep streaming.
- A symbol the gateway cannot parse is another matter. Verified live 2026-12-23, before and after the start: `"Parent format should be ROOT.[FUT|OPT|SPOT]: NQH7"` (also for `nq.fut`) and `"Continuous
  format should be ROOT.[c|n|v].RANKING: NQ"`, both also code 4, and `"Failed to parse instrument_id from abc"` (code 5), each without an acknowledgement and followed by a closed connection, though a
  good symbol was sent with it or streaming already. Auto-reconnect took code 4 as harmless and sent the symbol again, session after session. So `SubscribeAsync` checks the format before sending.
  Should the gateway's formats change, a session closed right after a code 4 error, with a subscription request not acknowledged, is reconnected once, since it may be a drop at that moment; when the
  next one ends the same way, the reading ends with the gateway's text. Well-formed symbols that do not resolve (`ZZZZ.FUT`, `NQ.c.99`, instrument ID 1, raw `NQ.FUT`) bring the error record too, but
  the request is acknowledged and the session goes on. Verified live 2026-12-25: the acknowledgement comes before the error for a symbol subscribed before the start, and after it for one subscribed
  later. So the client compares the requests it sent with the acknowledgements it read, and a drop right after such an error is retried like any other.
- A fatal handshake result during a reconnect attempt (auth failed, API key deactivated, connection limit) stops retrying at once and is thrown; it does not
  use up the remaining attempts.
- Snapshots after a reconnect are the caller's choice: with `ReconnectSnapshot = Resend` (default), resubscribing (manual or automatic)
  sends `snapshot=1` again for subscriptions made with `SubscribeWithSnapshotAsync`, so an MBO book can be rebuilt after the gap, and
  `LiveReconnectedEventArgs.IsSnapshotResent` tells the caller to reset its book before the snapshot records that follow; with `None`, they are
  resubscribed live only and the caller rebuilds the book its own way.
  Snapshots are for mbo only: the gateway refuses `snapshot=1` for tbbo ("Snapshot subscription is not supported for schema tbbo", code 5, then
  closes), so `SubscribeWithSnapshotAsync` throws `ArgumentException` for any other schema before sending. *(Not verifiable live: this license does not
  cover mbo; the snapshot's own shape stays unverified, see Known risks.)*
- `SubscribeAsync` after `StartAsync` is allowed (verified live: a trades subscription sent after `start_session` was acked and streamed); it is not thread-safe with respect
  to other control calls, but may run while `ReadAllAsync` is being enumerated, since writes and reads use separate directions of the socket.
 
- Auto-reconnect: on a retryable failure, reconnect with backoff up to `MaxReconnectAttempts`, resubscribe, start, read the new metadata, then raise
  `Reconnected` and continue the same `ReadAllAsync` enumeration. When attempts run out, the last failure is thrown.

### Reconnecting (#89)

**Structure.** Three ways were considered:

- Reset the client's session fields in place: the least code moved, but one forgotten field leaves a session that is half old.
- An internal `LiveSession` that a reconnect replaces (chosen, 2026-12-22): it holds what belongs to one connection (the streams, the decoder with its symbol map, the silence watchdog, the closed
  and reading flags). The client keeps what outlives a connection: options, the subscriptions, the replay state and the send lock.
- A wrapper creating a new client each time: does not fit, since the reconnect calls and the continuing enumeration are on the client itself.

The symbol map goes with the session: the gateway sends a new session's mappings again.

**Behavior.**

- Automatic reconnects happen inside `ReadAllAsync`, on the caller's enumeration; there is no background thread. A failed `ConnectAsync` or `StartAsync` is thrown, not retried.
- Retried: `HeartbeatTimeout`, `ConnectionClosed` without a fatal error record before it, and in an attempt also a connect or handshake timeout and `GatewayError`. Not retried: `LicenseRequired`,
  `AuthenticationFailed`, a close after a fatal error record, unreadable data (`InvalidDataException`), cancellation and `Dispose`.
- The wait before an attempt is never under 1 s, as Databento asks: its gateways close connections that come too fast. Jitter is added on top of the backoff.
- `MaxReconnectAttempts` defaults to 60, about half an hour at the 30 s maximum delay: the CME gateways restart every Saturday at 02:15 CT, and Databento advises waiting 15 minutes.
- The attempt count and the backoff start over once a new session has lasted longer than `MaxReconnectDelay`, the silence before a `HeartbeatTimeout` not counted, so a gateway that accepts and
  drops at once, or says nothing, still runs out of attempts.
- The client keeps each subscription once all its lines are sent, and resends them in that order. One whose sending failed is not kept: its caller got the exception.
- Subscribing a symbol again in the same schema and symbology throws `InvalidOperationException` before sending, with or without a start: an older start belongs on the first subscription. The
  gateway would take it (below), but a duplicate brings nothing the first subscription could not have asked for, so it is most likely a mistake, and skipping it silently would lose its start. Only
  the same symbol is caught, not an overlap such as `ES.FUT` with `ESH7`, of which the gateway sends each record once.
- Verified live 2026-12-23 (bbo-1s), what the gateway does with duplicates, sent past the client's check: it acknowledges each, before and after the start, and sends each quote once; one unsubscribe
  request ends them all. With starts it replays from the oldest, whichever came first (none then 3 minutes back, 1 minute then 3), each quote once, and says once that the replay finished. A
  contract subscribed first with a start and then without one began about 100 s before that start, all three times it was tried; in the other order, or subscribed once, at the start.
- `SubscribeAsync` with a `start` after `StartAsync` throws `InvalidOperationException` before sending, since the gateway ends the session over it. Verified live
  2026-12-23 (bbo-1s), sent past the client's check for a symbol already subscribed and for a new one: no acknowledgement but `"Can't set subscription start time after starting session"` (code 5,
  `is_last=1`), then the connection was closed. Databento's docs say only that such a subscription is "not eligible for intraday replay".
- A reconnect holds the send lock, so a `SubscribeAsync` on another thread waits and goes to the new session. One made before the reader has noticed the drop throws, since the caller may be the
  reader itself, whose next read is what reconnects.
- `Reconnected` is raised from within the read (possibly on a thread-pool thread), before the new session's first record: `FailedAt`, `ResumedAt`, `AttemptCount`, `IsGapReplayed`, `IsSnapshotResent`.
- By hand: `ReconnectAsync`, `ResubscribeAsync`, `StartAsync`, then a new `ReadAllAsync`. `Reconnected` is not raised; `ResubscribeAsync` returns what `IsGapReplayed` would say.
  `ReconnectAsync` during an enumeration throws `InvalidOperationException`, and so does `ResubscribeAsync` after `StartAsync`. When the gateway refuses the replay of a reconnect made by
  hand, its error record is delivered and the next `ResubscribeAsync` asks for none.

### Replaying the gap (`ReconnectReplay`)

Intent: fill the gap of a short outage (a network blip, a brief power or internet loss), so a long-running consumer such as MDS sees no
hole. Long outages are not the target; the gateway's replay window is about 24 hours, far more than needed. Verified live 2026-12-21: a start 23 h
back replayed; 30 h back was refused with `"Invalid start time. Must be 2026-12-20T10:40:00Z or later, or 0"` (code 5, InvalidSubscription, not
ReplayDataAgedOut), and the gateway closed the connection; `start=0` asks for the whole window. The gateway filters replay on ts_event, inclusively, replays, then sends a system
record code 3, `"Finished trades replay"`, and continues live. Replayed records are byte-identical to the originals of the same gateway.

- `None` (default, C++ behavior): resubscribing drops start times; records sent while disconnected are lost, and `IsGapReplayed` is false.
- `FromLastRecord`: each subscription made without a snapshot is resent with a start, tracked **per schema**. One start for all would lose records: a 10:00 one-minute bar arrives at 10:01, so after
  a drop at 10:00:59, replaying from the last trade would skip it. For the same reason heartbeats do not advance a start.
  - The gateway filters a replay by ts_event, but quote bars (bbo-1s, bbo-1m, cbbo-1s, cbbo-1m) by ts_recv: their ts_event is the last trade's, hours old for a quiet contract. The start follows
    the time the gateway filters by.
  - The start is one second before the newest such time delivered for the schema. Within an instrument records come in strict order; between instruments ts_event does not (up to 0.22 s apart in a
    day of CME tbbo).
  - One earlier than 23 h ago is moved to 23 h ago when nothing before that is missing: a definition or a daily bar can be that old, since the client was connected until the failure. When a
    replay reaching further back was cut short, the start stays, and the gateway refuses it if it no longer holds the records, so the loss is reported.
  - A schema that has delivered nothing starts from its subscription's own start, or else from 5 s before it was subscribed (the local clock may be fast), which is also the earliest start once
    nothing older is missing; for bars, from the beginning of the bar then in progress.
  - A subscription whose replay has not finished when the connection drops again keeps that replay's start, since one instrument may be ahead of another. The gateway sends one
    `ReplayCompleted` per schema, whatever the number of subscriptions, and names the schema only in its text (`"Finished <schema> replay"`). So the client counts them, and takes the replays of all
    schemas as finished once it has had as many as there are schemas replaying. Until then a schema that is done already goes on leaving out read records, and starts over if the connection drops,
    which costs time but loses nothing, as an instrument's times do not step back.
  - Verified live 2026-12-25: one for each schema with a start, also with two subscriptions of it (raw and continuous, raw and parent) from different starts, and with only a symbol that does not
    resolve; none for a schema subscribed without a start, nor for one unsubscribed before the session started, which the client therefore does not count, also when the schema's other
    subscription, without a start, stays or is made after it. The errors for an unlicensed schema and for a symbol the gateway cannot parse were the last record before the close, whatever else was
    subscribed with them.
- Duplicates are dropped, not flagged. The client keeps, per schema, publisher and instrument, the time the gateway filters by (above) of the last record delivered, and how
  many records had it, since several can share one. From a reconnect until the schema's replay finishes, it skips an instrument's records before that position, and as many at it as were
  delivered. No record bytes are kept, and with `None` nothing is. Symbol-mapping and system records are always delivered.
- The gap is reported lost (`IsGapReplayed` false) when the outage itself, counted from the last record or heartbeat read, is longer than 23 h, and the subscriptions are then resent without a start.
  Should the gateway still refuse a start (InvalidSubscription, before the replay finished), or give up a reconnect's replay because its data aged out (ReplayDataAgedOut), the client reconnects once
  more without any, without using up an attempt; that error record is not delivered. An InvalidSubscription over something else cannot be told apart, so it costs one such reconnect: it comes again on
  the new session, which replays nothing, and ends the reading. After an unsubscribe on the same session the error may be about that; it is delivered, and if the session ends, the next one asks for
  the replay again. The refusal can come after `Reconnected` was raised, which is then raised again with `IsGapReplayed` false.
- Subscriptions made with a snapshot (MBO) are not replayed: they get a new snapshot, or none, as `ReconnectSnapshot` says, and do not count in `IsGapReplayed`.
- The position is not kept by ts_recv: each gateway stamps its own, and ts_in_delta with it, so a record replayed by another gateway may carry another one (verified live 2026-12-22, two sessions
  side by side; quote bars, whose ts_recv is the bar's end, were identical). Within an instrument ts_event never stepped back in 5.4 million cached records (CME tbbo, OPRA tcbbo and statistics).
- Databento's recovery article describes the same scheme (last position and count per schema and instrument, bbo and cbbo by ts_recv), but starts from the lowest position of any instrument. That would
  replay hours for one quiet contract, so the client starts from the newest, less one second.
- Known limits: when every symbol of a schema is unsubscribed while its replay runs, no `ReplayCompleted` may come for it, so the other schemas' replays are not known to have finished either until the
  next session. A drop then starts them over, and one after more than 23 h may be refused, which is reported as a lost gap. A snapshot subscription that is answered with a `ReplayCompleted`, which
  this license cannot show, would make the count one too high.
- Known limits, too: a record of one instrument whose time is more than a second behind the schema's newest is missed if it was due during the outage; so is a bar that began over 23 h ago. When two
  subscriptions of a schema overlap through different symbols (`ES.FUT` and `ESH7`) and the later one's replay from an older start is cut by a drop, the rest of that older part is skipped.
- Verified live 2026-12-22 (ESH7, NQH7 and quiet ES and NQ contracts, a replay of 4 minutes): bbo-1s replayed by ts_recv, with ts_event up to 4.5 hours before the start; an ohlcv-1m start inside a
  minute left that minute's bar out; two trades subscriptions got one `"Finished trades replay"`; each instrument's records came in ts_recv order, 1,249 trades sharing it with the one before.
- Verified live 2026-12-22 (trades, tbbo and bbo-1s of ESH7 and NQH7): the connection was cut mid-stream and came back after 18 s, beside a second session that stayed up. Every record was read
  once and in the same order as on that session, the 263 ESH7 and 240 NQH7 trades of the outage among them, ts_recv and ts_in_delta aside.

### Unsubscribing (#99)

- Request: `unsubscribe|schema=<s>|stype_in=<t>|symbols=<csv>|is_last=<0|1>`, 500 symbols a line, under the send lock. It has no ID, and the acknowledgement is a system record, `UnsubscribeAck`.
- The client keeps one list, of what is subscribed now, rather than the subscriptions and the unsubscriptions to send again in order, as the C++ client does: the list does not grow with a caller
  that subscribes and unsubscribes all day, and it is what `ActiveSubscriptions` gives. Symbols leave it once the request was sent whole.
- The gateway takes a raw or continuous subscription off by raw symbol or instrument ID, and a parent only as a parent. So the client keeps the last mapping of each symbol subscribed by
  name, across reconnects, and a symbol to remove ends every subscription that has it or resolved to it. Before its mapping was read, only the symbol as it was subscribed is known: a continuous
  subscription then stays on the list, though the gateway may have removed its instrument with a raw one. One symbol of an `ALL_SYMBOLS` subscription cannot be removed.
- A symbol the client is not subscribed to throws `InvalidOperationException` before sending, as a duplicate subscription does. A subscription not yet sent on the session, after `ReconnectAsync`,
  only leaves the list.
- tbbo and mbp-1 exclude each other for as long as the session lasts, also after one is unsubscribed: records of it may still be on their way, and could not be told apart.
- A symbol the gateway cannot remove comes back in an error record, and the session goes on (texts and codes below). One of them has `InvalidSubscription`, which otherwise ends a session, so once a
  session has unsubscribed that code is not taken as fatal, and a drop after it reconnects. One that was fatal comes back on the next session, which has unsubscribed nothing, and ends it.
- With a raw symbol and its parent both subscribed, removing one brings an error record that names the raw symbol, and its records go on through the other; removing the other then ends them. The
  client's list, from which each removal takes its own subscription, agrees with that in either order.
- With `FromLastRecord`, a symbol unsubscribed and subscribed again has a hole in what was read. Should a caller, after `ReconnectAsync`, subscribe with a start of its own in a schema it has
  unsubscribed from, `ResubscribeAsync` leaves out no replayed record of that schema: some are read twice, none is lost.
- Verified live 2026-12-23 (bbo-1s, with tbbo beside it), each removal by the quotes that stopped after the acknowledgement, `"Unsubscribe request for bbo-1s data processed"`:
  - Removed: a raw symbol by its instrument ID, a continuous one by the raw symbol it resolved to, a parent as a parent, and by `ALL_SYMBOLS` sent as `raw_symbol` the raw and parent subscriptions
    of the schema, the other schemas going on. Unsubscribing raw `ESH7` ended an `ES.c.0` subscription with it. A symbol removed could be subscribed again.
  - Refused with `SymbolResolutionFailed` (code 4) before the acknowledgement, the quotes going on: `"Cannot unsubscribe, no active subscription for: CLH7"`;
    `"Cannot unsubscribe, the following symbol is used by an active subscription: NQH7"`, for a contract under a subscribed parent, also when it was subscribed raw as well, and for `ES.FUT` while
    `ESH7` was subscribed raw; `"Failed to resolve symbol: ZZZZ9"`.
  - Refused with `InvalidSubscription` (code 5) and no acknowledgement, the session going on: `"No active subscription for bbo-1s schema"`, when nothing was left in the schema.
  - With `NQH7` and `NQ.FUT` both subscribed: `NQH7` removed, everything went on, then `NQ.FUT` removed, all of it stopped. The other way round, removing `NQ.FUT` stopped every contract but `NQH7`,
    and removing `NQH7` then stopped that. The first removal brought the "used by an active subscription" error for `NQH7` either way, the second none.
  - One symbol of an `ALL_SYMBOLS` subscription, sent past the client's check: `"Cannot unsubscribe, no active subscription for: ESH7"`, then the acknowledgement, and `ESH7` went on.
  - Before the start, an unsubscribe is acknowledged and holds. With everything unsubscribed, or nothing ever subscribed, the session stays open on heartbeats and takes a new subscription.
  - A symbol that never resolved can be unsubscribed: the error record comes again, then the acknowledgement, also when it was the schema's only one.
  - During a replay (tbbo, 24 hours), a symbol's records stop at the acknowledgement and the other's replay goes on to `ReplayCompleted`. With no symbol of the schema left, none came in 10 s.
  - 1001 symbols, three requests, bring one acknowledgement, both to subscribe and to unsubscribe. A subscription by instrument ID is removed by its raw symbol.
  - A connection cut after an unsubscribe: the reconnect subscribed only the symbol left, replayed the gap, and gave no trade twice.

### Closing

- Cancellation of `ReadAllAsync` or `Dispose` closes the socket; a disposed client cannot be restarted (C++ `Stop`).

## Testing

- Unit: an internal connection factory (`Func<host, port, cancellationToken, Task<Stream>>`) lets tests supply a fake duplex stream. Cover greeting parse, CRAM response
  (known challenge/key → known hash), auth line contents and options, auth failure, subscribe framing incl. 500-symbol chunking and `is_last`, snapshot
  frame, `start_session`, metadata then mixed records dispatched by rtype, symbol mapping → `Symbol`, heartbeat consumed vs delivered, heartbeat timeout
  (short interval), error record delivery, tbbo+mbp-1 rejection, auto-reconnect with resubscribe and the `Reconnected` event, cancellation closes the
  stream. v1 and v3 layouts of the three new record types. Invented data only.
- Live (`[SkippableFact]`, `DatabentoLiveClientTests`): GLBX.MDP3, one ES contract (resolve the front contract at run time), tbbo for a few seconds,
  asserting metadata, at least one symbol mapping and a decoded record with a symbol (outside trading hours a heartbeat or mapping may be all that arrives;
  the test asserts what the session guarantees). Also: parent `ES.FUT` mapping, a replay from a recent start across the
  `ReplayCompleted` record, and an mbo subscription, which ends inconclusive while the license lacks mbo.
  A live test that hits a missing license (`Reason = LicenseRequired`, at connect or later) ends inconclusive, not failed: it skips with the
  gateway's message, through a `SkipIfNoLiveLicense` helper in `IntegrationTestBase` beside the existing `SkipIfNoLicense` for HTTP 403s. xUnit has
  no separate inconclusive outcome, so as with the HTTP tests a skip is how it shows. So once the subscription lapses the live tests skip, as they
  do without an API key.

## Verified live (2026-12-21, GLBX.MDP3, ESH7, probe app outside the repo)

- Greeting `lsg_version=0.9.4` (0.9.5 on another gateway); `cram=` + 32-char challenge; auth reply `success=1|session_id=<id>`.
- Metadata after `start_session`: DBN v3, 120 bytes, schema null (0xFFFF), stype_in null (255), stype_out instrument_id (0), start = session start, no
  symbol mappings in it.
- Symbol-mapping records: 176 bytes (v3 layout). Raw subscription: `stype_in 1 "ESH7"` → `stype_out 1 "ESH7"`. Parent subscription `ES.FUT`: one
  record per contract (41), `stype_in 4 "ES.FUT"` → `stype_out 1 "ESU1"`, `"ESZ9"`, ...; end = u64::MAX. So stype bytes are DBN's (raw 1, parent 4,
  matching the fixed `DbnSType`), and `stype_out_symbol` is always the contract's raw symbol, as the `Symbol` decision needs.
- Every subscription is acked by a system record, code 1, `"Subscription request <id> for <schema> data succeeded"`.
- Heartbeats come only when nothing else is sent: none in 20 s of flowing data, and exactly every 5 s on a quiet contract with
  `heartbeat_interval_s=5`. The silence timeout (interval + 5 s) therefore holds.
- Record sizes: trades 48, mbp-1/tbbo 80, system and error 320, mapping 176.
- The other schemas the Standard plan covers stream live as the mixed decoder expects: definition (0x13, 520 bytes, the v3 layout), statistics (0x18, 80),
  status (0x12, 40), ohlcv-1s (0x20, 56), bbo-1s (0xC3, 80), cbbo-1s (0xC0, 80) and cmbp-1 (0xB1, 80). Definitions, statistics and status are sent
  mostly at the start of the day, so a `start=0` replay is what brings them to a late subscriber. ohlcv-1m and ohlcv-1d were acked and sent nothing in
  a few seconds, as expected.
- Subsampled schemas (ohlcv-1s, bbo-1s, cbbo-1s) are followed every interval by a system record, code 4, `"End of interval for <schema>"`. These are
  delivered like any non-heartbeat system record.
- A replay sends the subscription's symbol-mapping record twice (once on subscribing, once as the replay starts); the symbol map takes the latest.
- ohlcv-eod is refused for GLBX.MDP3 (`"ohlcv-eod schema not supported for this dataset"`, code 5, then closed).

## Known risks (not verifiable with this license)

- mbo and mbp-10: not covered by the Standard plan, which has them historical only (error records `"Not authorized for mbo schema"`,
  `"Not authorized for mbp-10 schema"`), so the snapshot's shape (snapshot flag, last-record flag, a `ReplayCompleted` or
  other system record after it) and MBO in general are built from DBN's documentation and the C++ client, and unit-tested only.
- Not exercised: slow-reader warnings and skips, `ts_out`, a refused replay after a reconnect, a gateway restart.

- Done in #83: `DbnSType` now has DBN's values, which the live mapping records confirm; `SymbolMappingRecordDbn` exposes it.

## Left to implementation

File layout within the library (partial files for the live client, following the repo's split), internal class names, buffer sizes, logging (none — the
library has no logger; system/error records reach the caller as records), exact exception messages.
