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
- Changed:
- Deviations from slice:
- Run it:
- Known issues / shortcuts:
- Impacts later slices:
