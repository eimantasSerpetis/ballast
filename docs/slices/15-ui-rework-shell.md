# Slice 15: UI rework — flow & responsive shell
Effort: medium (layout + state-machine work, all testable in VMs; no destructive logic)

## Goal
Home screen rework (quick targets, recents, drive cards, scan-on-double-click), a discoverable two-click path to scan a different drive from the main window, a scan-summary header, and a responsive layout usable at small window sizes.

## Depends on
Slices 00–10, 13, 14 (current state of main). Runs before slice 11 (decision 50).

## Scope (in)
- `TargetViewModel`/`TargetView`: drive cards (icon, label, used/total, threshold-colored usage bar — green <70%, amber 70–90%, red ≥90%); single click selects; double-click/Enter starts the scan; quick-target chips for known folders (Downloads, Documents, Desktop, user profile root) rendered only when they exist; recent targets (max 5, deduped, persisted via `AppSettings`/`SettingsStore`); every started scan becomes a recent.
- `MainViewModel`/`MainView` sidebar: drives selectable — click selects a drive and reveals a [Scan \<drive\>] action (two-click flow, decision 46); starting it triggers the queue guard: confirmation dialog **only** when the cleanup queue holds pending entries ("Current results will be replaced. Your queue (N items) is kept."); the queue survives.
- Header: line 1 = scan summary (target, total size, file/dir counts, scan duration); line 2 = breadcrumb + [New scan] (returns to Home) + [Re-scan] + skipped badge.
- Responsive (decision 49): window min 560×400; below ~800px width sidebar collapses to a slim strip with a toggle; breadcrumb collapses to a dropdown when it overflows; tab strip scrolls horizontally; header wraps.
- Sidebar drive list refreshes after a scan completes.

## Out of scope
Determinate progress (slice 16), icons/badges/empty-state polish (16), treemap changes (16), MFT (11), new packages, theming.

## Tasks (ordered, concrete)
1. `AppSettings`: add `RecentTargets` (dedupe-on-add, max 5, newest first) + store round trip; unit test.
2. `DriveRowViewModel`: usage-threshold category (Ok/Warn/Full) as an enum/text property; map to colors via XAML style selector — no brushes in VMs.
3. `TargetViewModel`: quick targets (known-folder paths via existing platform services, exist-checked), recents collection + record-scan hook, double-click/Enter scan command; unit tests with fake platform services.
4. `TargetView.axaml`: card layout per `docs/ui-design.md` wireframe.
5. `ShellViewModel`: `GoHome` — return to target page (results discarded, queue kept).
6. `MainViewModel`: selected-drive state, `ScanSelectedDriveCommand`, queue-guard condition (`QueueGuardRequired` + confirm callback), header-summary properties; unit tests (guard fires only with non-empty queue; summary text formatting).
7. `MainView.axaml`: header redesign, sidebar two-click flow, Bounds-driven responsive toggles; `MainWindow.axaml`: MinWidth 560, MinHeight 400.
8. Update `docs/repo-map.md`, fill Done notes, commit `Slice 15: UI rework — flow & responsive shell`, push, watch CI.

## Acceptance criteria (testable)
- Home: double-click or Enter on a drive card starts the scan; single click + [Scan] still works; a quick-target chip scans its folder; missing known folders render no chip.
- Recents persist across app restarts, max 5, newest first, no duplicates.
- Main window: clicking a sidebar drive reveals [Scan X:\]; clicking it starts the scan; with queued items a confirmation appears first and the queue is intact afterwards; without queued items no dialog appears.
- [New scan] returns to Home; the abandoned target appears in recents.
- Window resizes down to 560×400 with no clipped or unreachable controls; below ~800px the sidebar is a slim strip; an overflowing breadcrumb becomes a dropdown; the tab strip scrolls.
- `dotnet build` zero warnings; `dotnet test` green.

## Tests required
`Ballast.App.Tests`: recents persistence, quick-target exist-check, double-click scan, two-click sidebar flow, queue-guard condition, header summary text. No new integration tests.

## How to run / test it (exact commands)
```powershell
dotnet test
dotnet run --project Ballast.App
# walk: scan a quick-target folder → New scan → double-click a drive → shrink the window:
# sidebar collapses, breadcrumb becomes a dropdown, tabs scroll
```

## Risks / notes
- Avalonia has no responsive breakpoints; keep it to simple Bounds-driven visibility toggles, and keep behavioral state in VMs so tests cover it.
- Queue-survives-rescan is decided semantics (decision 46); nothing in this slice may clear the queue.
- Two sidebar data templates (full/slim) — keep them dumb; all state in the VM.

## Done notes
- Changed: `Ballast.Core` — `AppSettings.RecentTargets`/`WithRecentTarget` (dedupe, max 5, newest first), `IPlatformServices.GetQuickTargets` + `QuickTarget` record. `Ballast.Platform` — `PlatformServices.GetQuickTargets` (Downloads/Documents/Desktop/profile root, exist-checked). `Ballast.App` — `TargetViewModel` (+`TargetChipViewModel`, quick targets, recents, `ScanDrive`, persist callback), `DriveRowViewModel` (`DriveUsageLevel` Ok/Warn/Full, bool projections, `ShortLabel`, `UpdateUsage`), `MainViewModel` (queue guard `QueueGuardRequired`/`ScanConfirmationRequired`/`ResolveScanConfirmation`, sidebar two-click flow, `Tabs`/`SelectedTabContent`, `IsCompactLayout`/`IsSidebarExpanded`/`ToggleSidebarCommand`, `ScanSummary.SummaryText` with duration), `ShellViewModel` (shared `QueueTabViewModel`, `GoHome`, recent recording in `StartScan`, `RefreshDrives` after every scan), `MainView.axaml` (summary header, full/slim sidebar templates, compact breadcrumb ComboBox, horizontal tab strip), `MainWindow.axaml` (min 560×400), `App.axaml.cs` (full shell wiring incl. persisted recents save callback).
- Deviations from slice: the compact breadcrumb dropdown uses a ComboBox with an `ItemTemplate` (Avalonia's ComboBox has no `DisplayMemberPath` in 12.2) — visually equivalent to the wireframe; the tab strip is a horizontal `ScrollViewer` + `ListBox` + `ContentControl` instead of a TabControl (keeps tabs scrollable and tab content swappable per `SelectedTabContent`).
- Run it: `dotnet build` (0 warnings) and `dotnet test` — green: 168 Core, 108 App, 10 Integration (6 skipped env-gated). GUI walkthrough (`dotnet run --project Ballast.App`): app launches and stays up with a window; full interactive walk (chip → New scan → double-click drive → shrink window) is owner verification for slice 17.
- Known issues / shortcuts: a MainViewModel's sidebar drive list is a snapshot — rows updated in place by `RefreshDrives`, additions/removals appear in the *next* MainViewModel (rescan) and in the shared Target screen; acceptable since the sidebar is only visible after a scan. `TargetViewModel.AppRecentLimit = 5` mirrors `AppSettings.MaxRecentTargets` with a test asserting they stay in sync.
- Impacts later slices: slice 16 (progress & polish) builds on this shell — determinate progress hooks into `ProgressViewModel`, icon/empty-state polish touches `TargetView`/`MainView`; the shared queue instance (`shell.Queue`) is the single queue lifetime, nothing may clear it (decision 46).
