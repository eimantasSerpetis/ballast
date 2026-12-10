# Slice 06: Largest files/folders + filters
Effort: low

## Goal
"Largest" tab: top-100 files and top-50 folders tables, plus basic filters (extension, size ≥, age ≥) usable across views.

## Depends on
Slice 05 (tab container), Slice 02 (tree).

## Scope (in)
- Largest tab: top-100 files table, top-50 folders table (path, size, modified); click-to-locate in Tree tab
- Filter model in Core: extension, min size, min age (last write); composable, pure, unit-tested
- Filter chips in the UI (Largest tab + applied read-only indicator on Tree tab if trivial)
- CLI: `ballast report baseline.json --top 100 --filter size>=100MB` style flags on the report command (read from `report.json`)

## Out of scope
Treemap, suggestions, age/type analytics beyond the three filters, saved filter presets.

## Tasks (ordered, concrete)
1. Filter model + query over SizeTree in Core + tests
2. Largest-tab view models + tables
3. Filter chips UI
4. CLI report flags
5. Done notes

## Acceptance criteria (testable)
- Top-N lists match CLI-derived expectations on the owner's drive
- Filters visibly narrow both tables; combined filters AND correctly
- Filtered totals (count + bytes) update in the UI
- CLI report with filters prints identical totals to the UI

## Tests required
Core: filter logic (extension case-insensitivity, boundary sizes/ages, empty results). View models: top-N ordering.

## How to run / test it (exact commands)
```powershell
dotnet test
dotnet run --project Ballast.App        # scan, open Largest tab, filter ext=mp4, size>=500MB
dotnet run --project Ballast.Cli -- report baseline.json --top 20 --filter size>=1GB
```

## Risks / notes
- Keep filters read-only views over the cached tree; never re-scan for filtering.

## Done notes
- Changed: `Ballast.Core/Filters/` (new: `NodeFilter` composable record, `LargestQuery` top-N + totals, `FilterParser` for `size>=`/`ext=`/`age>=` expressions); `Ballast.Core.csproj` gained `InternalsVisibleTo("Ballast.Core.Tests")`; `Ballast.App`: `LargestTabViewModel.cs` (new: rows, filter fields + chips, filtered totals, locate callback, injectable as-of clock), `MainViewModel.cs` (Largest wired with click-to-locate → switches tab + `Tree.NavigateInto`, `SelectedTabIndex` int property with notification, Tree-tab filter indicator tracking Largest's chips), `Views/LargestTabView.axaml(.cs)` (new: filter bar + chips, totals line, side-by-side Top 100 files / Top 50 folders tables, double-click/Enter locate), `Views/MainView.axaml` (Largest tab hosts LargestTabView, TabControl bound to SelectedTabIndex, Tree tab shows indicator); `Ballast.Cli/Program.cs` (new `report` command: `--top N`, repeated `--filter`); tests: `NodeFilterTests` + `FilterParserTests` (Core), `LargestTabViewModelTests` + new `MainViewModelTests` cases.
- Deviations from slice: (1) `SelectedTab` string (unused) replaced by `SelectedTabIndex` int with change notification so click-to-locate can switch tabs — required by "click-to-locate in Tree tab". (2) Locate = double-click or Enter on a selected row (single click keeps selection semantics, matching slice 05's decision); a file row locates its parent folder, a folder row drills into the folder. (3) Filter UI is three fields (ext / size ≥ / age ≥) + Apply + removable chips rather than free-form chip input; the shared Core parser (`FilterParser`) is used by both App and CLI so both accept identical syntax. (4) `FilterTotals` count all matching entries tree-wide (not just visible top rows), so CLI and UI totals are directly comparable (acceptance criterion). (5) Age filter compares against a caller-supplied "as of" instant (`Func<DateTimeOffset>` injectable in the VM, `UtcNow` in CLI) keeping the filter deterministic and unit-testable.
- Run it: `dotnet test` (58 Core + 51 App + 4+2 integration green, 0 warnings); `dotnet run --project Ballast.App` — scan, open Largest tab, type e.g. ext=mp4 / 500MB / 30d, Apply, chips appear, tables + totals narrow, double-click/Enter locates in Tree tab (indicator appears on Tree tab); `dotnet run --project Ballast.Cli -- report baseline.json --top 20 --filter size>=1GB --filter ext=mp4`. CLI report smoke-verified on a temp tree (scan --out report.json → report with size/ext/invalid filters).
- Known issues / shortcuts: tables' locate affordance is double-click/Enter only (no per-row button); "1 folders" singular/plural not special-cased; Largest tab rows rebuild fully on each Apply (top 150 rows max — fine); Tree tab indicator is text-only (filters do not actually narrow the Tree list — out of scope per slice); CLI `report` prints both files and folders tables with `--top` applied to each; age filter at CLI uses run-time UtcNow so age-filtered totals can drift seconds between a CLI and UI run (size/ext totals are time-independent and always identical).
- Impacts later slices: suggestions (07) can reuse `NodeFilter`/`LargestQuery` for candidate collection and `FilterParser` for any CLI filter flags; treemap (09) can reuse `SelectedTabIndex` for its tab wiring; `SizeNode` internals now visible to Core tests (new `InternalsVisibleTo`), so future Core slices can build synthetic trees directly; filter syntax (`size>=`, `ext=`, `age>=`) is now a user-facing contract — changes need a decisions entry.
