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
- Changed:
- Deviations from slice:
- Run it:
- Known issues / shortcuts:
- Impacts later slices:
