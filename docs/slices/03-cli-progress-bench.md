# Slice 03: CLI progress, report, bench
Effort: low

## Goal
Honest scan progress in the console, a persisted scan report, and a bench harness measuring real-world scan speed.

## Depends on
Slice 02.

## Scope (in)
- Live progress line during `scan`: files count, bytes, elapsed, files/s, current directory; rough ETA only once throughput stabilizes (no fake percentage — decision 18)
- Graceful Ctrl+C: cancel, print partial totals + skipped count
- `ballast scan <path> --out report.json`: persists the size tree (schema-versioned JSON)
- `ballast bench <path> [--workers N]`: runs a scan (results discarded) and prints files/s, MB/s, elapsed for the chosen worker count; default run compares 1 / 4 / CPU-count workers
- ETA/throughput computation as a pure, unit-tested Core type

## Out of scope
UI progress (04), any visualization, CI performance gates (local guidance only).

## Tasks (ordered, concrete)
1. Throughput/ETA calculator type + tests
2. Progress rendering in CLI (throttled updates, single-line rewrite)
3. JSON report serialization + load-back test
4. `bench` command
5. Owner runs bench on a real drive; record numbers in Done notes
6. Done notes

## Acceptance criteria (testable)
- Progress line updates at least twice a second without flicker; ETA absent during the first seconds, then shown
- Ctrl+C prints a clean partial summary, no stack trace
- `report.json` round-trips: a load command/unit test reproduces identical totals
- `bench` prints a worker-count comparison table

## Tests required
ETA/throughput unit tests; report round-trip test. Bench is manual/owner-run.

## How to run / test it (exact commands)
```powershell
dotnet test
dotnet run --project Ballast.Cli -- scan C:\Users\<you>\Downloads
dotnet run --project Ballast.Cli -- scan C:\ --out baseline.json   # read-only
dotnet run --project Ballast.Cli -- bench D:\ --workers 8
```

## Risks / notes
- Expect HDD numbers to prefer fewer workers; record the default tuning decision in `decisions.md` if the default changes.

## Done notes
- Changed: `Ballast.Core/Scanning/ScanProgress.cs` (`ScanProgress` record, `ScanSample`/`ThroughputEstimate`, `ScanProgressEstimator`: sliding-window rates + rough ETA); `Ballast.Core/Scanning/Scanner.cs` (optional `IProgress<ScanProgress>` param, bytes + pending-dirs counters, report after each dir + one final snapshot with `CurrentDirectory: null`); `Ballast.Core/Reporting/ScanReport.cs` (schema-v1 JSON via Stream, flat `ReportNode` list with `ParentIndex`, `ToTree()` rebuild); `Ballast.Cli/ScanProgressDisplay.cs` (250 ms single-line `\r` renderer) + `Ballast.Cli/Program.cs` (`scan --out report.json`, cancelled summary with elapsed + skipped count, `bench` command with worker-comparison table); tests `ScanProgressEstimatorTests` (5), `ScanReportTests` (2), `ScannerProgressTests` (2).
- Deviations from slice: (1) ETA heuristic: a directory-queue scan cannot know totals, so the rough ETA is a branching-process extrapolation (remaining ≈ pending × s/(1−s), s = avg subdirs per enumerated dir over a 6 s window); shown only after 2 s warmup with a stable two-half throughput check, suppressed when s ≥ 0.95 (runaway tree) or estimate > 1 day — decision 28. (2) Progress line order per owner feedback: files, size, elapsed, ETA, files/s, skipped, current dir (ETA sits next to elapsed, not after the rate). (3) No CLI load command for reports — round-trip is a Core unit test (`ScanReport.Load`), load-back UI arrives with later slices.
- Run it: `dotnet test` (27 Core + 4 Integration green); `dotnet run --project Ballast.Cli -- scan C:\ --out baseline.json` (read-only); `dotnet run --project Ballast.Cli -- bench D:\ --workers 8`. Owner real-drive run: 2,926,871 files / 407,115 dirs / 490 reparse points / 554 errors / 2.0 TB in 49.26 s ≈ 59.4k files/s (metadata-only, no content reads).
- Known issues / shortcuts: ETA is explicitly rough (always labeled "~"); stability is measured on files/s only; console rendering of `ScanProgressDisplay` is not unit-tested (CLI exe not referenced by test projects); reparse dirs are included in `DirectoriesDiscovered`, slightly inflating the ETA branching factor (rare in practice); bench does one run per worker count (OS cache warms later runs — noted in bench output).
- Impacts later slices: slice 04's UI progress screen should reuse `ScanProgress` + `ScanProgressEstimator` directly (estimator is UI-agnostic: feed it samples of (files, bytes, discovered, pending, errors, elapsed)); `Scanner.Scan` signature is now `(fileSystem, rootPath, options, progress, cancellationToken)`; `ScanReport`/`ReportNode`(`ParentIndex`) is the persistence contract for saved scans; bench numbers prefer high worker counts on SSD (NVMe) — HDD tuning decision deferred until an HDD bench is run.
