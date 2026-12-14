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
## Done notes (left empty; the coding agent fills this in using the format in AGENTS.md)
- Changed:
- Deviations from slice:
- Run it:
- Known issues / shortcuts:
- Impacts later slices:
