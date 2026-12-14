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
- Changed: `Ballast.WebApi/ResultsService.cs` (new; stats / largest / filter / suggestions over the retained tree, injectable rules + protected paths) + `Dtos.cs` additions (StatsDto, LargestDto/FilterResultDto sharing one `ResultRowDto`, SuggestionsDto group tree) + four endpoints in `Program.cs` with a shared `ServeFinishedTree` guard (404 unknown id / 409 running / 404 evicted); rules from `RuleSetLoader.LoadEmbedded()`, protected paths from `PlatformServices.Instance`. Web: `StatsTab.tsx` (totals row, category bars, top-N selector 25–1000 + files/folders toggle with category dots), `FiltersTab.tsx` (extension chips from stats topExtensions, MB size range, date range → bounded rows), `SuggestionsTab.tsx` (groups, risk badges, why, group totals; nothing selectable yet per decision 12 — no [+] until slice 23), `ResultsView.tsx` (all four tabs live), `api.ts` clients + `categoryColor` mapping to the slice-21 token CSS vars; CSS appended to `index.css`. `FakeFs` gained optional `modifiedUtc` params. Tests: `ResultsServiceTests.cs` (15 tests). `docs/repo-map.md` updated.
- Deviations from slice: (1) stats endpoint also returns `topExtensions` (top 30 by bytes) — the Filters tab needs extension chips and per-extension data is cheap to compute in the same walk; (2) filter accepts `maxSize`/`after`/`before` beyond Core `NodeFilter`'s ext/minSize — applied as extra service-level predicates mirroring NodeFilter semantics (inclusive bounds; unknown modified time never matches a date criterion); parity with Core is test-proven for the shared criteria; (3) largest rows carry matched count/bytes totals over the whole tree (mirrors the CLI largest output's totals) so the acceptance-criteria CLI comparison is directly checkable in the UI.
- Run it: `cd web; npm install; npm run build; cd ..; dotnet run --project Ballast.WebApi` → scan something → Stats/Filters/Suggestions tabs populate. Tests: `dotnet test`. Verified live: stats totals = summary, largest ordering + category dots, `?ext=log&minSize=1000` returns 1 row, suggestions show temp-folders group (safe badge, why, evidence), bad kind → 400, unknown id → 404.
- Known issues / shortcuts: suggestion item lists are unbounded per group (evidence capped at 200 by Core; a pathological rule match count could produce a large response — revisit if a real scan hits it); largest endpoint treats `top<=0` as 1 (clamp) rather than 400; suggestion groups render in rule-file order (not size-sorted) — matches the engine and CLI.
- Impacts later slices: slice 23 can add the [+] button per suggestion item and per-row risk (risk string + `ResultRowDto` already flow to the client); filter rows already carry `path` + risk-free shape for tree/queue reuse; `ResultsService` is constructor-injectable (rules, protected paths) — slice 24's delete flow must keep the protected-path check server-side; nothing else depends on the new DTO shapes being stable.
- Changed:
- Deviations from slice:
- Run it:
- Known issues / shortcuts:
- Impacts later slices:
