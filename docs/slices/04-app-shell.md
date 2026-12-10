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
- Changed:
- Deviations from slice:
- Run it:
- Known issues / shortcuts:
- Impacts later slices:
