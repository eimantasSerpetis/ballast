# Slice 02: Core scanner + CLI
Effort: high (concurrency, reparse-point semantics — risky logic)

## Goal
A parallel, cancellable, read-only scanner producing a size tree, exposed via `ballast scan <path>`, with the filesystem fully behind an abstraction.

## Depends on
Slice 01.

## Scope (in)
- In `Ballast.Core`: `IFileSystem`/`IDirectoryEnumerator` abstraction (entries: name, size, dates, attributes, `IsReparsePoint`); `Scanner` (parallel worker pool over a directory queue, bounded concurrency default = CPU count, `--workers N` override; reparse points recorded but never followed; access-denied and IO errors collected, scan continues); `SizeTree` model with post-order size aggregation
- In `Ballast.Platform`: `RealFileSystem` implementation for Windows (correct reparse-point/junction/attribute detection; `EnumerationOptions` for skip-reparse + suppressed errors)
- In `tests/Ballast.Core.Tests`: `InMemoryFakeFileSystem`; tests for: junction/symlink loops (no hang, no double count), access-denied entries (collected, counted, scan continues), empty dirs, deep nesting (path length), unicode names, cancellation mid-scan (stops promptly, partial tree consistent)
- In `Ballast.Cli`: `scan <path>` command → prints the size tree as text (name, size, % of parent), plus totals and skipped-entry count

## Out of scope
Live progress display (03), report persistence (03), UI (04), largest-files views (06), rules (07).

## Tasks (ordered, concrete)
1. `IFileSystem` + entry model in Core
2. Fake filesystem in tests with reparse/access-denied knobs
3. Scanner worker pool with cancellation + error collection
4. `RealFileSystem` (Windows) with junction/attr semantics; verify against fake-FS behavior parity tests
5. SizeTree aggregation
6. CLI `scan` command with plain output
7. Tests per above list; fill Done notes

## Acceptance criteria (testable)
- `ballast scan <small fixture folder>` totals match a manually computed expectation (owner creates a temp folder with known files)
- Scanning a drive containing junction loops (e.g. `C:\` user profile area) completes without hanging and without double-counting
- Ctrl+C / cancel token stops the scan within ~1s
- All unit tests green; scanner contains no `System.IO` calls (abstraction-only, verified by grep)

## Tests required
All fake-FS tests listed in Scope. This slice defines the parity contract later slices rely on.

## How to run / test it (exact commands)
```powershell
dotnet test
dotnet run --project Ballast.Cli -- scan %TEMP%   # read-only; tree + totals + skipped count
```

## Risks / notes
- Reparse-point semantics are the trap: default junctions (`C:\Documents and Settings`), OneDrive attribute bits, `AppData` symlinks. Encode every observed quirk as a fake-FS test case.
- Worker starvation/oversubscription: keep the directory queue lock-cheap; measure in 03.
- HDDs: high parallelism can thrash seeks; `--workers` exists now, tuned in 03.

## Done notes
- Changed: `Ballast.Core/FileSystem/IFileSystem.cs` (contract: `IFileSystem`, `FileEntryInfo` with `IsReparsePoint`/dates/attributes, `DirectoryReadResult`/`Status`); `Ballast.Core/Scanning/SizeNode.cs` + `Scanner.cs` (bounded worker pool over a `ConcurrentQueue`, post-order completion propagation via per-node pending-child counters + atomic accumulation into parents, error collection, cancellation); `Ballast.Platform/RealFileSystem.cs` (Windows: `EnumerationOptions` with `AttributesToSkip=0` + `IgnoreInaccessible=false`, hidden/system included, exception→status mapping, file-path→NotADirectory pre-check); `Ballast.Cli/Program.cs` (`scan <path> [--workers N] [--depth N] [--all]`, human-readable sizes, % of parent, totals + reparse/skipped counts, error list capped at 20, Ctrl+C cancels then prints partial results); `tests/Ballast.Core.Tests/FakeFileSystem.cs` + `ScannerTests.cs` (17 tests); `tests/Ballast.IntegrationTests/RealFileSystemFixtureTests.cs` (self-created temp-dir fixtures incl. a mklink `/J` self-loop junction) + `RealDriveScanTests.cs` (opt-in read-only) + Platform project reference in IntegrationTests.
- Deviations from slice: (1) `IDirectoryEnumerator` folded into `IFileSystem.ReadDirectory(path)` — one read-one-directory contract is all the scanner needs; same abstraction, fewer types. (2) CLI gained `--depth N` (default 3) and `--all` because printing the full tree of `%TEMP%` (30k entries) is unusable; presentation-only, the full tree is always in memory. (3) Reparse dirs are counted in both `Directories` and `ReparsePoints` stats (independent counters). (4) Reparse dirs nested under other reparse dirs are never observed (the outer one is not followed), which shapes some test expectations.
- Run it: `dotnet build` (0 warnings, 0 errors); `dotnet test` (22 passed, 2 opt-in real-drive tests skipped); `dotnet run --project Ballast.Cli -- scan %TEMP%`; also verified read-only `dotnet run --project Ballast.Cli -- scan C:\Users\<user>\AppData\Local` — 300,853 files / 155.8 GB in ~5 s, 72 reparse points (incl. the classic `Application Data` / `Temporary Internet Files` loop junctions) recorded and not followed, 17 access-denied entries collected, scan completed. Pushed `d850fdb`; CI run 48607219999 green on windows-latest (1m5s; Node 20 deprecation annotation on checkout/setup-dotnet actions only, non-blocking).
- Known issues / shortcuts: NTFS hardlinks double-count (accepted, backlog); after cancellation, ancestors of unfinished nodes keep partial totals, flagged `IsComplete=false` and `[incomplete]` in CLI output; `Scanner.Scan` is synchronous (blocks until done) — caller must background it for UI; `--workers 0` = CPU count, clamped to ≥1; fake-FS reparse dirs can carry children (mirroring real junctions) precisely so tests catch scanners that wrongly follow them.
- Impacts later slices: `IFileSystem` is the parity contract — extend it there for file streams/attributes later slices need; `Scanner`/`SizeNode` API: `SizeNode.Parent`, `IsComplete`, `HasErrors`, `IsReparsePoint`, `TotalSize`/`FileSize` are the fields tree/treemap/suggestion slices should rely on. Slice 03 adds `IProgress<ScanProgress>` to `Scanner.Scan` (signature will grow an optional parameter, so existing calls stay valid); bench harness in 03 should reuse `ScannerOptions.WorkerCount`. Error path strings are the raw paths as returned by the FS layer.
