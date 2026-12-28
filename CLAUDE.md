# CLAUDE.md — Databento.CSharpApiClient

Guidelines for working on this repository with Claude Code or any AI coding assistant.

---

## Repo overview

C# HTTP client for the [Databento Historical API](https://databento.com/docs/api-reference-historical), targeting .NET 8 and .NET 11.
No NuGet dependencies on .NET 11. On .NET 8 there is one, `ZstdSharp.Port` (a pure C# port of zstd), since .NET 8 has no built-in Zstandard decoder; .NET 11 uses `System.IO.Compression.ZstandardStream`.

```
src/
  Databento.CSharpApiClient/        ← the library (packaged to NuGet)
tests/
  Databento.CSharpApiClient.UnitTests/          ← deterministic, no network
  Databento.CSharpApiClient.IntegrationTests/   ← live API, skipped without DATABENTO_API_KEY
.github/workflows/ci.yml            ← CI: build, unit tests and a pack check on every push/PR to main and release/**
.github/workflows/publish.yml       ← publish to NuGet.org and create the GitHub Release on a v* tag
```

---

## Contribution model — PRs only, no direct commits

**No one pushes directly to `main`.** Every change — including maintainers — goes through a Pull Request that must be reviewed and approved before merging. Branch protection enforces this.

When working with Claude Code:
- Create a feature branch off `main` (`git checkout -b feat/my-change`), or off `release/X.Y` for a fix to a released version (see "Patching a released version"), whose PRs go into that branch the same way
- Make changes, build, test locally
- Push the branch and open a PR on GitHub
- Address review comments, then merge via the GitHub UI

---

## Building

```bash
dotnet build Databento.CSharpApiClient.slnx   # Debug by default
dotnet build Databento.CSharpApiClient.slnx -c Release
```

Zero warnings required — `GenerateDocumentationFile=true` is enabled and `CS1591` is not suppressed. Every public API surface needs an XML `<summary>` doc comment.

---

## Tests

```bash
# Unit tests only (fast, no network, always run)
dotnet test Databento.CSharpApiClient.slnx --filter "FullyQualifiedName!~IntegrationTests"

# Integration tests (requires a live Databento API key)
export DATABENTO_API_KEY=db-...
dotnet test tests/Databento.CSharpApiClient.IntegrationTests
```

Integration tests use `[SkippableFact]` from `Xunit.SkippableFact`. Without the env var they skip cleanly with an explanatory message — they never fail due to a missing key. CI runs all tests; integration tests are skipped there unless a `DATABENTO_API_KEY` secret is configured.

---

## Market data

- **Never commit or share real market data.** Databento's terms forbid redistributing the data it sells, and this repo is public. No record Databento (or any vendor) delivered goes into the repo, a PR, an issue or a test as it came: not DBN, JSON, CSV or Parquet files, and not responses pasted into tests. Integration tests read live data at run time and keep none of it.
- **Fixtures are invented.** Write records by hand, or keep a real record's layout and replace every price, size, count, sequence, statistic and timestamp (`ts_event`, `ts_recv` and the rest) with invented values before it is committed; a fixture file gets a `README.md` beside it saying it only mimics the schema and is not exchange data. Symbols, instrument ids, record types and metadata are format, not data, and may stay.

---

## Coding conventions

- **Keep NuGet dependencies to the minimum.** If you're tempted to add a NuGet package, think twice: every one is a dependency of every caller. The one there is is `ZstdSharp.Port`, referenced for `net8.0` only, behind the internal `Zstd` class, which uses the built-in `ZstandardStream` on .NET 11.
- **`DateTimeOffset` for all API parameters**, not `DateTime`. Converts to `yyyy-MM-ddTHH:mm:ssZ` before sending.
- **DBN's own values come from DBN's source.** An enum or constant that mirrors DBN (record types, symbol types, schemas, actions, flags, statistic types and the rest) takes its names and values from `rust/dbn/src/enums.rs` and `flags.rs` in [databento/dbn](https://github.com/databento/dbn), never from memory, and `DbnEnumValuesTests` lists them; values from the HTTP API come from its docs or the official clients.
- **`System.Text.Json` only** — no Newtonsoft, no other JSON lib.
- **`[JsonPropertyName("snake_case")]`** on every deserialized property — Databento sends snake_case; don't rely on case-insensitive matching alone.
- **Synchronous wrappers** (`GetCbbo1s`, `GetTrades`, …) call the `Async` counterpart via `.GetAwaiter().GetResult()`. Add both for every new endpoint.
- **XML doc on every public member** — required by `GenerateDocumentationFile=true`. No CS1591 warnings allowed.
- **`<summary>` tags on lines of their own**, in every XML doc comment, private members and tests included, however short the text: never `/// <summary>Text.</summary>`. Other tags, such as `<param>`, may stay on one line.
- Allman brace style, 4-space indent.
- **Line length:** a line of code or comment is at most 200 characters, and no shorter limit applies: a doc comment fills each line to about 200, its sentences sharing lines, and wraps at a sentence end or clause near the end of the line rather than inside parentheses or after an article. A longer call or signature breaks after its `(` with one argument per line, and a longer LINQ chain puts each call on its own line starting with `.`, each indented one level (`.editorconfig` sets `max_line_length = 200` for editors' guides; the build does not check it).
- No `var` — explicit types only.
- Prefix `++i` / `--i` wherever the value isn't used, loop iterators included; postfix only where the old value is needed (`Id = this.nextId++`).
- **US English spelling** in code, comments, XML docs and exception messages: `serialize`, `initialize`, `recognize`, `behavior`, `canceled`, `license` (the noun too), `analyze`, never `serialise`, `initialise`, `recognise`, `behaviour`, `cancelled`, `licence` or `analyse`. A line a change touches is put in US English even if the British spelling was there before it. Before committing, check the added lines with `git diff origin/main...HEAD | grep '^+' | grep -inE '(ali|iali|gani|ogni|imi|omi|eri|oli|ari)s(e|es|ed|ing|ation|ations)\b|behaviour|colour|favour|honour|neighbour|cancell(ed|ing)\b|licence|analys(e|ed|es|ing)\b|centre|catalogue|judgement'` and fix every hit; `cancellation` is US English too, so the pattern leaves it alone.

## Naming

A name says what the thing holds or does, specifically enough that a reader never has to look at its initializer or type to know. These rules apply to every name: public or private, members, parameters, locals, and tests. They are the caching package's rules ([Databento.CSharpApiClient.Caching](https://github.com/mrut2pac/Databento.CSharpApiClient.Caching)); a change to one here is made there too.

- **No shortened names:** `cancellationToken`, never `ct`; `metadataReader`, never `r`; `currentSession`, never `current`. DBN's and the API's own words stay as they are (`stypeIn`, `prettyPx`, `SymbolCStrLen`).
- **Bytes say which bytes:** `metadataBytes`, `prefixBytes`, `headerBytes`, never `buffer`, `data` or `bytes` alone. An override keeps its base member's parameter names.
- **Streams end in `Stream` and say what they carry:** `dbnStream`, `jsonStream`, `connectionStream`, `plainDbnStream`, never `stream`, `data` or `inner` alone.
- **Counts, lengths and offsets are numbers, and say of what:** `symbolCount`, `recordLength`, `bytesRead`. A plural noun alone (`symbols`, `conditions`) is a collection, never an `int`.
- **Booleans read as a fact or an option:** `isDisposed`, `hasWideQuantity`, `requireHeader`, `leaveOpen`, never `disposed` or `v1` alone.
- **A function handed in is named for what it does:** `openConnection`, `createRequest`, `getUtcNow`, never `connect` for a stream factory, `utcNow`, or a `Func` ending. One that tells of something that happened starts with `on`.
- **Methods say what they produce or do,** with the verb first. Never `Run`, `Process`, `Handle`, `Do`, `Is` or `Create` alone.
- **One name, one meaning, within a type and within a method:** no two members, overloads, parameters or locals share a name for different things.
- **No member hides a framework type:** no property named `Directory`, `Path`, `File` or `Stream`.
- **Constants say what they limit or hold:** `FrameMagic`, `LongestCheckInterval`, never `MaxSize` or `BufferSize` alone.
- **Units in the name when the type does not carry them:** `unixNanoseconds`, `cappedMilliseconds`, `ticksSinceEpoch`. A `TimeSpan` or `DateTime` carries its own unit.
- **Not findings:** `i`, `j` and `k` as loop indices, `ex` in a `catch`, `disposing` in `Dispose(bool)`, a lambda parameter in a one-line LINQ call whose meaning is plain, and the names of an interface or base member that an override must keep.
- **A public name that breaks a rule** is renamed by adding the new name and keeping the old one as an `[Obsolete]` forwarder until the next major version. A parameter cannot be forwarded, so a public one is renamed only in a major version, with a **Breaking** entry in the CHANGELOG.

---

## Adding a new endpoint

1. Add the sync+async methods to the appropriate client (`DatabentoHistoricalJsonClient` or `DatabentoHistoricalClient`). Each client is split into partial files by kind: a timeseries `Get*Async` and its sync wrapper go in `*.Timeseries.cs`, its `Stream*Async`/`Stream*` pair in `*.Streaming.cs`, metadata and symbology endpoints in `DatabentoHistoricalJsonClient.Metadata.cs`, batch endpoints in `DatabentoHistoricalJsonClient.Batch.cs`, and private helpers in `*.Core.cs`. The main file holds only the fields, constructor and `Dispose`. When the schema's records have a record interface (`ICbboRecord`, ...), also add its async call for several symbols to `IDatabentoTimeseriesClient`, with a default implementation that throws `NotSupportedException` so outside implementations keep compiling, implement it explicitly in each client's `*.TimeseriesClient.cs`, and add its one-symbol and sync forms to `DatabentoTimeseriesClientExtensions`; `TimeseriesClientInterfaceTests` fails until all are there. A call for a schema whose records get a new record interface is a new interface member too, and its DBN record gets a `ToJsonRecord()` in `DbnToJsonExtensions`, which the live `EncodingAgreementTests` require of every DBN record with a record interface, unless the DBN record holds less than the JSON encoding sends (status and definition records are the exceptions, named there).
2. Add/update the data model class under `DataModel/` with `[JsonPropertyName]` attributes and XML docs.
3. Add a unit test in `UnitTests/` (mock transport via `IHttpTransport`).
4. Add an integration test in `IntegrationTests/` inheriting `IntegrationTestBase`, using `[SkippableFact]` + `SkipIfNoApiKey()`.
5. Build clean, run unit tests, open a PR.

---

## Releasing to NuGet.org

**Code changes and version bumps are separate PRs.** This is a public repo, so its history should show each release as its own step.

- **Feature or fix PRs** change code and tests, and add their entry under CHANGELOG `[Unreleased]`. They never touch `<Version>` or `<PackageReleaseNotes>`.
- **The version bump is a separate `chore:` PR**, opened once every feature PR of the release is merged. It holds only the version, the release notes and the CHANGELOG cut (step 2 below), plus the live-run record (step 1).
- When it isn't clear which kind of PR a change belongs in, ask the maintainer before opening it.

1. Decide whether the live integration tests must run before this release, and which. Diff from the last `v*` tag to the tip of the preparation branch, which is the commit that will be tagged. A run is needed when anything touches the wire: request building, response parsing or decoding, models, retries or transport. A run is also needed when the last live run of a flow predates such a change to it. Unit tests alone are not enough for such changes, because the fixtures share the decoder's assumptions about the format. When a run is needed:
   - Run only the flow that changed. A change only to the DBN path (DBN decoding, `DbnReader`, `DbnWriter`, the DBN models) runs `DatabentoHistoricalClientTests` (`--filter "FullyQualifiedName~.DatabentoHistoricalClientTests"`); a change only to the JSON path runs `DatabentoHistoricalJsonClientTests`. Run the whole suite when shared code changed (transport, retries, request building, shared models), or when a flow's last live run predates a change to it.
   - Price the run with `metadata.get_cost`, which is free; the whole suite cost about $1 as of 2.9.0, and either flow's tests cost a part of that.
   - Run it on the preparation branch's tip, and don't tag until it is green.
   - Record the outcome in the preparation PR's Testing section: which tests ran, the passed and skipped counts, or "not needed" and why. That record is how the next release knows when each flow last ran live.
2. Bump `<Version>` in `src/Databento.CSharpApiClient/Databento.CSharpApiClient.csproj`, add the version's `<PackageReleaseNotes>` entry, and cut CHANGELOG `[Unreleased]` into a dated section with its compare link. Each entry of the release notes is one line in the csproj, however long: NuGet's page shows every line break as it is.
3. Commit the version bump on a branch and merge via PR.
4. After merge, on `main`:
   ```bash
   git tag v1.2.3
   git push origin v1.2.3
   ```
5. The `publish` job in `publish.yml` fires automatically (triggered by the `v*` tag), builds Release, packs, and pushes to NuGet.org through NuGet Trusted Publishing, so no API key is stored: nuget.org holds a Trusted Publishing policy for this repository and `publish.yml`. It then creates the GitHub Release for the tag, with the version's CHANGELOG section as its notes.
6. The package appears on nuget.org within a few minutes.

> **`--skip-duplicate` is set** — pushing a tag for a version that already exists on NuGet.org is a no-op, not an error.

**A package links its own tag.** Its release notes and its README, the package's NuGet page, link the CHANGELOG and the LICENSE at `blob/v<version>/`, not `blob/main/`, which moves on after the release: the csproj names the tag in `<PackageReleaseNotes>`, and pack writes the README with its `blob/main/` links rewritten, leaving the repository's README as it is. CI packs the package and fails if it still links main. A manual `publish` run must be started on the tag `v<version>` as its ref ("Use workflow from"), with its `version` input set to that version without the `v`; nothing checks the two agree. On `main` it would build main's code under that version and link a tag that may not exist. A manual run also creates no GitHub Release.

**Tags are the releases.** A `v*` tag is never deleted or moved (a repository ruleset blocks it): the packages link it, and a patch starts from it. No branch is kept for a released version.

**Patching a released version** that main has moved past, such as 2.9 once 2.10 is out:
1. Branch `release/X.Y` from the version's latest tag only when a fix is needed, and push it: `git switch -c release/2.9 v2.9.1`, `git push -u origin release/2.9`. Its changes go in by PR, as on `main`; branch protection covers `main` only, so this is by convention. CI runs on `release/**` once the branch has this repository's current `ci.yml`: a line released before packages linked their tag (2.10 and earlier) gets that change cherry-picked as the branch's first PR, which brings the CI trigger and keeps the patch from linking main.
2. Fix it there in a PR against `release/X.Y`. Then release it as steps 1 to 6 above say, with `release/X.Y` in place of `main`: the live-run decision from the diff to the line's last tag, a `chore:` bump PR with its `<PackageReleaseNotes>` entry and CHANGELOG section, and the tag (`v2.9.2`) on the branch's merged commit; the `publish` job publishes it.
3. Bring the fix to main if main has the bug too, and add the patch's CHANGELOG section to main's CHANGELOG, so main's history lists every release.
4. Delete the branch: the tag keeps the patch, and the next fix of the line starts from it.

---

## Repository secrets (GitHub → Settings → Secrets and variables → Actions)

| Secret | Purpose |
|--------|---------|
| `DATABENTO_API_KEY` | Optional. If set, integration tests run in CI instead of being skipped. |

No secret is needed to publish: `publish.yml` signs in to NuGet.org through Trusted Publishing.
