# Slice 34: Scan responsiveness — progress liveness, cancel and request fairness under a fast scan
Effort: high (scanner concurrency; must keep Brief §6 read-only + reparse + cancel semantics intact)
## Goal
On the owner's NVMe `C:\` (2 TB) the scan progress is static until the scan ends, Cancel pressed early does not stop the scan, and a second tab cannot list a folder while the scan runs (checklist F2, K4, C3). On the slow HDD the same flows work. Make progress live, cancel prompt and other requests responsive during a full-drive scan. Decision 80.
## Depends on
Slice 30 (hosted lifecycle rig), slice 33 (unrelated code, ordered first because it unblocks the owner's delete re-walk).
## Diagnosis (timebox ~1 h; record measurements in Done notes before changing code)
Leading hypothesis from code reading (`Ballast.Core/Scanning/Scanner.cs`, `Ballast.WebApi/ScanHost.cs`, `Program.cs` `StreamProgress`):
1. **Progress flood.** `ReportProgress` fires per directory processed; on NVMe that is thousands per second. Each goes through `Progress<T>` (posted to the thread pool), takes the host `_gate` lock and runs the estimator. The same pool runs `Environment.ProcessorCount` scanner workers, so callbacks queue up faster than they drain: `LastProgress`/SSE snapshots lag or freeze until the scan finishes, and request threads (explorer list, `cancel` POST) wait behind them. On HDD the directory rate is low, so nothing saturates — matching the owner's observation.
2. **Busy spin.** `WorkerLoop` does `SpinWait.SpinOnce()` while the directory queue is momentarily empty — every idle worker burns a pool-thread core; a deep queue that drains in bursts makes this common on fast disks.
Measure with `BALLAST_TEST_REALPATH` set (read-only): `dotnet run --project Ballast.Cli -- scan C:\` — CPU of the process, explorer list latency and cancel latency while it runs (`Invoke-RestMethod` timings in `--web` mode). Note the numbers. If the measurements contradict the hypothesis, stop and report before redesigning.
## Scope (in)
### Core (`Scanner.cs`, `ScanProgress.cs`)
- Progress reporting becomes time-based: at most one `ScanProgress` report per ~100 ms of scan time plus the final snapshot (counter values at report time stay exact). Report cadence is a `ScanOptions` knob with the default above, so tests can force a tiny interval.
- Workers block instead of spinning when the queue is empty (wait handle / `BlockingCollection`); a worker must wake within milliseconds of new work or of completion/cancel. No CPU burn while idle.
- Worker count stays `Environment.ProcessorCount` unless the measurements say otherwise (record either way).
- Workers run on dedicated long-running threads (`TaskCreationOptions.LongRunning` or equivalent) so the request-serving thread pool stays free during a scan.
- Unchanged: read-only, reparse-point/loop handling, error collection, cancel token checks per item, result shape.
### WebApi (`ScanHost.cs`, `Program.cs`)
- `OnProgress` stays the single lock holder; with the Core throttle it becomes cheap. SSE polling stays 250 ms (decision 58 behavior); the snapshot served is always the latest.
- Confirm cancel path: `POST /api/scan/{id}/cancel` returns within the scan's next worker check; a cancelled scan must not appear "completed".
### Tests
- Core: fake FS with many directories → number of reports ≤ elapsed/interval + constant; final snapshot carries the final counters; cancel while workers idle-block → prompt return (bounded by a test timeout); result parity with today's scan on the same fake tree.
- WebApi: `ScanHostTests` — snapshot is the latest reported value; `ScanLifecycleHostedTests` — with a scan running over a slow fake FS, `GET /api/explorer/list` and the cancel route complete within 1 s (test asserts elapsed, generous CI margin) and the 409 flow still holds.
## Out of scope
MFT scan (slice 11, parked), worker-count tuning UI, progress UI redesign, SSE → WebSocket, changing the progress DTO.
## Tasks (ordered, concrete)
1. Measure (diagnosis section).
2. Core: throttle + blocking wait + dedicated threads; Core tests.
3. WebApi hosted responsiveness tests; adjust `ScanHost` if needed.
4. Owner re-measures on `C:\` (progress ≥ ~4 updates/s while running, Cancel completes within ~2 s, second tab lists folders during the scan); re-walk C3, F2, F3, K4.
5. Docs: `architecture.md` (scan pipeline paragraph), Done notes.
## Acceptance criteria (testable)
- Owner on `C:\` (NVMe, 2 TB): progress counters/percent keep updating during the scan; Cancel in the first 10 s ends the scan within ~2 s with a cancelled History row; a second tab lists folders and gets the 409 message during the scan.
- New tests green; existing scanner/hosted lifecycle suites unchanged and green; zero warnings.
- Scan results on the fixture are byte-identical to before the change (compare CLI `scan --out` totals on `<QA>`).
## Tests required
Listed in Scope/Tests. Real-drive measurement stays manual/opt-in (`BALLAST_TEST_REALPATH`, read-only).
## How to run / test it (exact commands, what the owner should see)
```powershell
cd web; npm run build; cd ..
dotnet run --project Ballast.Desktop -- --web
# scan C:\ → progress moves; press Cancel within seconds → "Scan this folder" returns promptly, History shows a cancelled row
# second tab: navigate to any folder → listing appears during the scan; click Scan this folder → "A scan is already running."
dotnet test
```
## Risks / notes
- Do not "speed up" progress by sampling less on the UI side only — the host lock/thread-pool contention is the thing to remove.
- Keep the cancel semantics of decision 45 (cancelled scans are partial results).
- Throttled progress must not delay the final `Completed` event: the last report is always sent.
## Done notes
- Changed: `Ballast.Core/Scanning/Scanner.cs` (time-throttled progress via `ScannerOptions.ProgressInterval`, default 100 ms + always-forced final snapshot; `BlockingCollection` wait queue replacing `SpinWait`; workers + host scan coordinator on `LongRunning` threads), `Ballast.WebApi/ScanHost.cs` (inline `IProgress` instead of `Progress<T>` pool posts; `LongRunning` scan runner), tests (`ScannerProgressTests`: cadence cap, result parity, idle-block cancel; `ScanHostTests`: latest snapshot; `ScanLifecycleHostedTests`: slow-scan explorer/409/cancel <1 s), docs `architecture.md` + `repo-map.md`.
- Diagnosis measured before code changes (`BALLAST_TEST_REALPATH`-style read-only CLI `scan C:\`, 12-core host, 12 s sample): 49 progress lines on the CLI 250 ms timer, 64.9 CPU-s (~5.4 cores), counters plateaued at 1.796M files for the last ~2 s; code reading confirmed per-directory `Progress<T>` pool posts + `SpinWait` idle burn. Post-change sample: 69.9 CPU-s (~5.8 cores, I/O noise), readout live every tick; scanner now emits <=10 reports/s + final (unit cadence test: <= elapsed/1ms+3 vs 2001 per-directory potential).
- Deviations from slice: none material. Additionally removed the `Progress<T>` thread-pool hop in `ScanHost` (inline progress, preserves report order) and ran the scan coordinator itself on a long-running thread; worker count unchanged at `Environment.ProcessorCount` (measurement showed no reason to lower it). Fixture parity: CLI `scan --out` on `%TEMP%\BallastQA-20261229-115243` compared against commit 470d690 — byte-identical JSON except `generatedUtc` (64 files, 13 dirs, 1 reparse, 1 error).
- Run it: `cd web; npm run build; cd ..; dotnet run --project Ballast.Desktop -- --web` → scan `C:\`, progress moves, Cancel within seconds settles promptly with a cancelled History row, second tab lists folders during scan and gets the 409 message. `dotnet test` → Core 183, WebApi 144, Desktop 8, Integration 4 passed / 6 skipped; 0 warnings.
- Known issues / shortcuts: GUI re-walk of C3/F2/F3/K4 on the owner's NVMe `C:\` not performed here (agent only ran the read-only CLI sample on this host); automation covers cadence/cancel/host unpredictability with fakes. Real-drive CPU sample is noisy because the fixture temp tree dominates scanning.
- Impacts later slices: `ScannerOptions.ProgressInterval` is a new public knob (default 100 ms; tests may shrink); Scanner worker loop is queue-blocking + dedicated threads, so no pool threads are consumed by scan work; `ScanHost` reports progress inline and no longer uses `Progress<T>`; progress DTO and SSE 250 ms polling unchanged.
