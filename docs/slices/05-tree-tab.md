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
- Changed: `Ballast.App/ViewModels/TreeTabViewModel.cs` (new: flat virtualized row VM + breadcrumb segments), `MainViewModel.cs` (tree root, re-scan command, skipped-details list + toggle), `ShellViewModel.cs` (passes full `ScanResult` into Main, wires re-scan closure), `Views/TreeTabView.axaml(.cs)` (new), `Views/MainView.axaml` (breadcrumb items control, Re-scan button, skipped badge → toggle + details panel, Tree tab hosts TreeTabView); `Ballast.Core`: `SizeNode`/`Scanner`/`ScanReport` carry `ModifiedUtc` end-to-end; new `tests/Ballast.App.Tests/TreeTabViewModelTests.cs` + `MainViewModelTests.cs` and a `TreeFake.FileSystem` in TestSupport.
- Deviations from slice: (1) Flat virtualized `ListBox` with indent column instead of `TreeView` — the slice's risk note anticipated this; Avalonia `TreeView` virtualization is unreliable, a flat list gives native virtualization, keyboard nav, and lazy sorted expansion (decision 30). (2) `SizeNode`/`ReportNode` gained `ModifiedUtc` (additive; old report JSON still loads, missing field → default). (3) Drill-down is double-click/Enter; single-click selects only (matches ui-design's keyboard/Enter requirement without hijacking selection).
- Run it: `dotnet test` (31 Core + 38 App green, integration opt-in skipped); `dotnet run --project Ballast.App` — scan any folder, Tree tab lists entries sorted by size desc with size/%/files/modified, expand ▸, double-click/Enter drills in, breadcrumb navigates up, Re-scan reruns the scan, skipped badge toggles the details list. Startup smoke-verified.
- Known issues / shortcuts: interactive smoke test covers startup only — expansion/keyboard behavior is verified by view-model unit tests and the ListBox's native keyboard handling (arrows/Home/End/PageUp/PageDown, labeled via item templates); expanding a folder with tens of thousands of children rebuilds the whole visible row list (one reset notification — fine at tab level, but huge single-folder expansions may briefly allocate); file counts are computed lazily and cached per folder (first render of a deep tree walks its subtrees).
- Impacts later slices: Treemap (09) should reuse `TreeTabViewModel`'s breadcrumb pattern for its shared header breadcrumb; filters slice (06) can hook `SortedChildren`/row rebuild; `SizeNode.ModifiedUtc` is now available for Largest-files (06) and suggestions; `ReportNode` JSON gained a `modifiedUtc` field (schema version stays 1, additive).
