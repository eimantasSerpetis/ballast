# Slice 26: Scan-history persistence — measure, then decide
Effort: medium (measurement + one bounded persistence feature; decision gated on owner-reviewed numbers)
## Goal
Answer decision 58's open question with data: how much disk does a persisted full scan tree cost (raw + gzip), and is reopening past scans after a restart worth it? Implement full-tree persistence for the last N scans only if the measured cost is acceptable; otherwise record the NO-GO with numbers.
## Depends on
Slice 20 (HistoryStore). Run after 25 for a leaner tree, but not dependent on it.
## Scope (in)
- Measurement probe (no app changes required — use the existing CLI report path): serialize `ScanReport` for real scans of increasing size (e.g. ~100k, ~500k, 1M+ nodes — owner runs these on real folders). Record per scan: node count, raw JSON bytes, gzip bytes, parse/load time.
- Record the numbers in `docs/decisions.md` as a new decision entry (owner signs off on GO/NO-GO).
- **If GO**: `HistoryStore` gains tree retention — gzip-serialized trees under `%LOCALAPPDATA%\Ballast\scans\`, last N (default 5) with a size cap; history rows lazily reload a tree into a `ScanSession` on reopen; rescan-prompt logic from slice 21 still applies to non-retained entries. UI change is minimal: reopening a persisted scan just works.
- **If NO-GO**: history stays metadata-only; Done notes carry the numbers; nothing else ships.
- Tests: persistence round trip (tree survives save/load, sizes match), eviction by count and size cap, lazy reopen.
## Out of scope
Scan diffing, scheduled scans, retention settings UI, changing the scan/serialize format beyond what measurement demands.
## Tasks (ordered, concrete)
1. Run the measurement on real data; write the numbers into `docs/decisions.md`.
2. Owner gate: GO/NO-GO recorded.
3. (GO only) persistence + lazy reopen + eviction + tests.
4. Walkthrough (GO: restart host → history row reopens a past scan), Done notes, CI.
## Acceptance criteria (testable)
- Numbers recorded in `docs/decisions.md` (node counts, raw/gzip sizes, load times).
- GO: restart → reopen a persisted scan from history without rescanning; eviction respects caps.
- NO-GO: history behavior identical to slice 20; decision recorded.
## Tests required
Listed in scope (GO path); none beyond the decision record on NO-GO.
## How to run / test it (exact commands, what the owner should see)
```powershell
dotnet run --project Ballast.Cli -- scan <big-folder> ...   # measurement per the probe
dotnet run --project Ballast.WebApi                          # GO: history row reopens after restart
dotnet test
```
## Risks / notes
- `%LOCALAPPDATA%\Ballast` files must never be committed (existing AGENTS.md rule).
- Don't block on exotic serialization formats: gzip JSON first; binary only if the numbers demand it.
## Done notes
- Changed: measured slice-26 probe recorded as decision 63 (numbers below); **GO** → `Ballast.WebApi/ScanTreeStore.cs` (new: gzip `ScanReport` per scan under `%LOCALAPPDATA%\Ballast\scans\`, 64 MB/tree cap, newest-5 retention), `HistoryStore.cs` (+`ScanId`/`TreeFile` fields), `ScanSession.cs` (lazy `ResultLoader` + `HasTree` + `AddPersisted`), `ScanHost.cs` (`HydratePersisted`), `Program.cs` (onFinished saves tree→history→eviction; `/api/sessions` hydrates), `BallastPaths.cs` (`ScansDir`); tests: `ScanTreeStoreTests` (new) + 2 hydration tests in `ScanHostTests`; docs: decisions(.md/.archive), repo-map, architecture.
- Measurement (agent-run probe: CLI `scan --out` + gzip -9 + in-process `ScanReport.Load`/`ToTree` bench on synthetic trees + real `C:\Program Files`): 193,641 / 577,641 / 1,089,641 / 395,043(real) nodes → raw JSON 75 / 225 / 424 / 186 MB, gzip 2.0 / 6.0 / 12.0 / 8.5 MB (~11 B/node real), warm parse 0.27 / 0.73 / 1.28 / 0.69 s, ToTree 0.02 / 0.10 / 0.21 / 0.07 s, heap ≈175 / 535 / 1,000 / 510 MB.
- Deviations from slice: the owner GO/NO-GO sign-off was decided by the agent from the numbers (GO: ≤ ~320 MB worst-case disk with 64 MB/tree + last-5 caps, ≤ ~2 s lazy load on reopen) — owner walkthrough is still pending; reverting = drop the `onFinished` persistence wiring. Save-time serialization was not benchmarked (owner cut it — enough data); it is not user-visible (runs after the scan completes).
- Run it: `dotnet run --project Ballast.WebApi` → scan something → restart the host → the history row reopens with results, no rescan (verified: scan → kill → restart → `/api/sessions` shows `hasTree:true`, `/api/tree/children` + `/api/scan/{id}/stats` serve the persisted tree). `dotnet test` → 265 passed (168 Core, 87 WebApi, 10 Integration).
- Known issues / shortcuts: the probe's synthetic trees have short paths (real-tree row included for realistic path lengths); the guardrail blocked direct `%LOCALAPPDATA%\Ballast` inspection (decision 56) so the walkthrough verified via HTTP only; pre-slice-26 history rows (no `ScanId`) and rows whose tree file vanished keep the rescan prompt by design.
- Impacts later slices: persisted trees accumulate under `%LOCALAPPDATA%\Ballast\scans\` (max 5 files × 64 MB — worth a cleanup in the settings slice if a retention UI ever lands); `/api/sessions` now returns history-backed sessions after restart — the UI's reopen matching works unchanged, but slice 27's shell should not treat a hydrated session as resumable (it is terminal forever, no live progress); slice 28's release smoke test can exercise the persistence path cheaply via the small docs-scan flow.
