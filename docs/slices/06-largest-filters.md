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
- Changed:
- Deviations from slice:
- Run it:
- Known issues / shortcuts:
- Impacts later slices:
