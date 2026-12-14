# Slice 22: Results tabs — Stats, Filters, Suggestions (read side)
Effort: medium (queries over existing Core logic — LargestQuery, NodeFilter, RuleEngine — surfaced as endpoints + tabs)
## Goal
Fill the results view: Stats (totals, extension distribution, user-selectable top-N lists), Filters (extension/size/age queries), Suggestions (rule engine output with risk badges). All server-side over the retained tree; no queue wiring yet.
## Depends on
Slice 21.
## Scope (in)
- Endpoints (thin DTOs):
  - `GET /api/scan/{id}/stats` — totals + extension-category distribution (counts + bytes).
  - `GET /api/scan/{id}/largest?kind=file|folder&top=N` — top-N selector values 25/50/100/250/500/1000, hard cap 1000; uses Core `LargestQuery`.
  - `GET /api/scan/{id}/filter?ext=&minSize=&maxSize=&after=&before=` — uses Core `NodeFilter` semantics (consistent with the CLI filter syntax); returns bounded result rows.
  - `GET /api/scan/{id}/suggestions` — `RuleEngine` output per scan (rule, why, risk, size); protected/ancestor items already dropped by the engine.
- UI tabs:
  - Stats: totals row, extension distribution bars, top-N lists (selector) with category color dots.
  - Filters: extension multi-select (checkbox chips), size range, modified range → result rows.
  - Suggestions: grouped by rule; risk badges (safe/review/risky); per-item "why"; group totals; everything unchecked by default (decision 12).
  - Each queueable row shows its risk level (the [+] add-to-queue button arrives with slice 23 — render nothing yet).
- Tests in `tests/Ballast.WebApi.Tests` (fake filesystem): stats correctness, top-N cap + ordering, filter semantics parity with Core filter tests, suggestions assembly (grouping, risk levels).
## Out of scope
Add-to-queue (23), delete (24), treemap, AI verification, Ballast.App changes.
## Tasks (ordered, concrete)
1. Endpoints (largest → stats → filter → suggestions) with service-layer tests.
2. Stats tab UI (selector + lists + extension bars).
3. Filters tab UI (controls + rows).
4. Suggestions tab UI.
5. Walkthrough, repo-map/Done notes, CI.
## Acceptance criteria (testable)
- After a scan: Stats shows totals matching the scan summary; top-N selector changes list length; largest file list matches `dotnet run --project Ballast.Cli` largest output for the same fixture/scan.
- Filters: extension + size + date combos return correct subsets (fake-FS tests prove parity with `NodeFilter`).
- Suggestions tab shows grouped, risk-badged suggestions for a fixture tree; protected paths never appear.
- All queries stay server-side (grep: no endpoint returns a full tree dump).
## Tests required
Listed in scope; reuse Core's filter/largest tests as the semantic oracle.
## How to run / test it (exact commands, what the owner should see)
```powershell
cd web; npm install; npm run build; cd ..
dotnet run --project Ballast.WebApi   # scan something → Stats / Filters / Suggestions tabs populate
dotnet test
```
## Risks / notes
- Keep filter URL params simple and explicit; don't reimplement the CLI filter parser on the client.
- Suggestion sizes come from the scan tree — do not touch the filesystem to re-stat.
## Done notes (left empty; the coding agent fills this in using the format in AGENTS.md)
- Changed:
- Deviations from slice:
- Run it:
- Known issues / shortcuts:
- Impacts later slices:
