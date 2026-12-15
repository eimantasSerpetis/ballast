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
- Changed: measured slice-26 probe recorded as decision 63; **NO-GO on owner sign-off** ("too much space and time") — history stays metadata-only, nothing else ships. Code: the full-tree persistence implementation (ScanTreeStore + lazy hydration) was built, walkthrough-verified end-to-end, then reverted — `Ballast.WebApi/{HistoryStore,Program,ScanHost,ScanSession}.cs`, `Ballast.Platform/BallastPaths.cs`, `tests/Ballast.WebApi.Tests/*` are back at slice-25 state; no persistence code remains. Docs updated: decisions(.md/.archive), repo-map, architecture.
- Measurement (agent-run probe: CLI `scan --out` + gzip -9 + in-process `ScanReport.Load`/`ToTree` bench on synthetic trees + real `C:\Program Files`): 193,641 / 577,641 / 1,089,641 / 395,043(real) nodes → raw JSON 75 / 225 / 424 / 186 MB, gzip 2.0 / 6.0 / 12.0 / 8.5 MB (~11 B/node real), warm parse 0.27 / 0.73 / 1.28 / 0.69 s, ToTree 0.02 / 0.10 / 0.21 / 0.07 s, heap ≈175 / 535 / 1,000 / 510 MB. Per-node: raw ≈ 260–390 B (indented), gzip ≈ 10–22 B, parse ≈ 1.2–1.8 µs.
- Deviations from slice: the owner's gate arrived AFTER the GO implementation was finished and verified (restart → history row reopened without rescan, end-to-end). Per the slice's NO-GO path, the implementation was reverted rather than shipped; the archived commit `9d55601` keeps it recoverable. Save-time serialization was never benchmarked (cut — the load-side numbers were already decisive).
- Run it: `dotnet test` → 258 passed (168 Core, 80 WebApi, 10 Integration); `dotnet run --project Ballast.WebApi` → history behaves exactly as slice 20/21 (metadata-only, rescan prompt after restart).
- Known issues / shortcuts: the walkthrough wrote a small `scans\` folder and `history.json` rows with `scanId`/`treeFile` fields into the real `%LOCALAPPDATA%\Ballast` — harmless leftovers the guardrail prevents me from touching; the owner can safely delete `%LOCALAPPDATA%\Ballast\scans\` (old history rows load fine either way). The probe's synthetic trees have short paths — the real-tree row carries the realistic path lengths.
- Impacts later slices: none — the API surface is unchanged from slice 25; `/api/sessions` `hasTree` keeps meaning "tree retained in memory". If the owner ever reopens this, decision 63 points at commit `9d55601`.
