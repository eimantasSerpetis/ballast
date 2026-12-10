# Slice 05: Tree tab
Effort: medium

## Goal
The main window's Tree tab shows the scanned size tree: virtualized, sorted by size, with breadcrumb drill-down.

## Depends on
Slice 04.

## Scope (in)
- Virtualized tree/list sorted by size desc; columns: name, size, % of parent, file count, modified
- Expand/collapse drill-down with lazy child sorting; breadcrumb shows current folder path
- Skipped-items badge with expandable details list
- Header re-scan button; state preserved across tab switches
- Keyboard navigation (arrows, Enter, Home/End)

## Out of scope
Treemap (09), filters (06), any suggestion content.

## Tasks (ordered, concrete)
1. Tree view model over `SizeTree` with virtualized data source
2. Row template + sorting + %-of-parent computation
3. Breadcrumb + re-scan + skipped badge
4. Keyboard support
5. Performance check on a large scan; Done notes

## Acceptance criteria (testable)
- Scrolling stays smooth on a scan with ≥200k files (no UI freeze)
- Sizes and % match `ballast scan` CLI output for the same path
- Breadcrumb and expansion state survive tab switches
- Full keyboard operability of the list

## Tests required
View-model unit tests: sorting stability, %-of-parent math, virtualization page logic.

## How to run / test it (exact commands)
```powershell
dotnet test
dotnet run --project Ballast.App
# scan C:\ (or a large folder), open Tree tab, scroll, expand, use keyboard
```

## Risks / notes
- Avalonia `TreeView` virtualization limits; if inadequate, use a flat virtualized `ItemsControl` with indent levels — decide in-slice, record in Done notes.

## Done notes
- Changed:
- Deviations from slice:
- Run it:
- Known issues / shortcuts:
- Impacts later slices:
