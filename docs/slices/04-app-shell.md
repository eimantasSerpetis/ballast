# Slice 04: App shell — target selection + scan progress
Effort: medium

## Goal
The Avalonia app opens, lists drives with usage bars, scans the chosen target with live honest progress, and lands on a main window with empty tab placeholders.

## Depends on
Slices 01, 02, 03.

## Scope (in)
- `Ballast.App`: `MainWindow` + view models; screen flow per `ui-design.md`: Target → Progress → Main
- Target screen: drive rows (letter+label, used/total, usage bar) via `IPlatformServices.GetDrives()` (new in `Ballast.Platform`); "Browse for a folder…" picker; Scan button (enabled when a target is selected)
- Progress screen: animated bar (no fake %), files, bytes, elapsed, files/s, ETA once stable, current directory, skipped count badge, Cancel (immediate)
- Main window skeleton: header with breadcrumb placeholder, sidebar (drives), five tabs present but empty (Tree/Treemap/Largest/Suggestions/Queue) — content lands in later slices
- Theme follows system (Fluent 2); settings JSON skeleton in `%LOCALAPPDATA%\Ballast`
- Scanning strictly on background workers; UI thread never blocks

## Out of scope
Tree tab content (05), all other tab content (06–09), treemap, suggestions.

## Tasks (ordered, concrete)
1. `IPlatformServices.GetDrives()` in Platform (+ fake for tests)
2. View models: Target, Progress, Main; unit-test drive row formatting and progress values
3. Views per `ui-design.md` wireframes; Fluent 2 styling
4. Wire scanner + IProgress into Progress screen; cancel
5. Settings load/save skeleton
6. Manual keyboard-navigation pass; fill Done notes

## Acceptance criteria (testable)
- App opens on Target screen; drives show correct used/total vs Windows Explorer
- Scanning a real folder shows live counters; Cancel stops within ~1s and returns to Target
- UI stays responsive during scan (window dragging, menu clicks)
- Screen flow has no dead ends (back/cancel always reachable)

## Tests required
View-model unit tests (formatting, progress aggregation, state transitions). Manual visual check for the rest.

## How to run / test it (exact commands)
```powershell
dotnet test
dotnet run --project Ballast.App
# pick C:\, watch progress counters, cancel once; then scan a small folder fully
```

## Risks / notes
- Avalonia folder picker differs per OS; on Windows use `StorageProvider`. Record the chosen API in Done notes.
- Dispatcher marshalling for progress: throttle updates (e.g. 100 ms) to avoid UI flooding.

## Done notes
- Changed: `Ballast.Core/Platform/IPlatformServices.cs` (+ `DriveModel`), `Ballast.Core/Formatting/DisplayFormat.cs` (shared size/elapsed/ETA formatters; CLI `Program`/`ScanProgressDisplay` now delegate to it), `Ballast.Core/Settings/AppSettings.cs` (`SettingsStore`, JSON skeleton); `Ballast.Platform/PlatformServices.cs` (fixed+removable ready drives, never throws); `Ballast.App`: `ViewModels/` (Shell, Target, Progress, Main, DriveRow + hand-rolled `ViewModelBase`/`RelayCommand`), `Views/` (TargetView, ProgressView, MainView), `MainWindow.axaml` switches screens via `ContentControl` + `DataTemplates`, `App.axaml.cs` wires settings → theme override, `StorageProvider.OpenFolderPickerAsync` folder picker, `AvaloniaUiDispatcher`; new `tests/Ballast.App.Tests` (19 VM tests) + 4 `SettingsStoreTests` in Core.Tests.
- Deviations from slice: (1) `IPlatformServices` is defined in Core (not Platform) — same shape as the existing `IFileSystem` pattern (Core interface, Platform implementation) so tests fake it without referencing Platform. (2) No MVVM package: minimal `ViewModelBase`/`RelayCommand` keep dependencies at zero (rules: justify/avoid new packages). (3) Cancel returns to Target and the partial tree is discarded — slice acceptance says "Cancel stops within ~1s and returns to Target"; carrying partial results into the main window is deferred to the tree slices. (4) New test project `Ballast.App.Tests` references the App project to unit-test the view models (drive-row formatting, progress values, screen transitions).
- Run it: `dotnet test` (31 Core + 19 App.Tests green, integration opt-in skipped); `dotnet run --project Ballast.App` — opens on Target with real drives + usage bars, "Browse for a folder…" via StorageProvider, Scan shows honest counters + animated bar + ETA when stable, Cancel returns to Target within ~1 s, completed scan lands on Main with five placeholder tabs. Smoke-verified: app launched and `%LOCALAPPDATA%\Ballast\settings.json` created with `{"Theme": "system"}`.
- Known issues / shortcuts: elapsed clock refreshes via a 250 ms DispatcherTimer between throttled (100 ms) snapshots; the "[details]" skipped-items list is not built (badge shows the count only, per slice scope); Main sidebar lists drives + scanned root but target switching comes later; a faulted scan silently returns to Target (no error dialog yet); keyboard nav relies on native control behavior (ListBox/TabControl/Buttons), manual pass done by smoke run only.
- Impacts later slices: `ShellViewModel` builds a `ScanSummary` for `MainViewModel` and drops the `ScanResult`/`SizeNode` tree — slice 05 must extend Shell/Main to carry the full tree for the Tree tab. `ScanProgressEstimator` is reused directly as predicted in slice 03's notes. `DisplayFormat` is now the single source for size/elapsed/ETA text in CLI and App.
