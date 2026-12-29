# Backlog

Parked ideas, not scheduled. Promote into `scope.md` (MVP or Later) when accepted.

- Sunburst visualization as an alternative view (decided against for MVP; treemap only)
- Switchable viz modes (treemap + sunburst)
- Auto-update for the portable exe
- Windows Explorer shell extension ("scan this folder")
- Command-line JSON output mode for scripting (beyond basic CLI)
- Whitespace/hardlink-aware size accounting (NTFS hardlinks can double-count)
- Make the app trim-safe so `PublishTrimmed` can be re-enabled (smaller single-file exe): source-generated `System.Text.Json` (`JsonSerializerContext`) for `ActionLog`, `RuleSetLoader`, `SettingsStore` + COM-interop trim suppressions; failed at publish time in slice 10 (decision 44)
- Coupling to keep in mind (not an idea, a reminder): `MainViewModel.QueueTabIndex = 4` assumes the Treemap tab stays at index 1 in `MainView.axaml` (slice 09 fills the existing placeholder, does not move it). If tab order ever changes, update the constant.
- AppData/Temp as home-screen quick scan targets (rejected in decision 47 — suggestion-engine territory; revisit if owners ask)
- Icon library/font package (rejected in decision 48 — inline vector icons suffice; revisit if the inline set grows unmaintainable)
- README screenshots / release-note images (candidate for slice 28)
- Explorer "show hidden/system files" toggle
- Treemap port to the React UI (Core layout math stays tested and unused until then; decision 58 defers it)
- Auto-open the browser in `--web` mode (decision 51 cutover polish; slice 27 keeps it manual for now)
- Custom titlebar for Ballast.Desktop (chromeless Photino window, HTML/CSS titlebar, min/max/close via WebMessage): blocked — Photino.NET 4.0.16 has no drag-region API (verified 2026-12-29, decision 70), so a frameless window is undraggable without a Win32 WM_NCLBUTTONDOWN hack. Revisit if Photino ships drag support
- Per-rule filters on the Suggestions tab (rejected in decision 73 — too many controls; per-column filters shipped in slice 31)
- More built-in suggestion rules (owner-requested 2026-12-29, decision 71): candidate post-release slice — new rules in the ruleset JSON + tests; UI needs nothing new
- Hide the console window in desktop window mode (owner question 2026-12-31): `Ballast.Desktop` is currently a console-subsystem exe, so Windows shows a console alongside the Photino window. Small change (`<OutputType>WinExe</OutputType>`) removes it for double-click/window mode, but `--web` (prints URL, Ctrl+C to stop) and startup errors lose their console — would need runtime `AllocConsole`/`AttachConsole` for `--web`, browser auto-open, or a tray/stop mechanism; `--smoke-scan` still works by exit code without a console

## QA gate findings — triaged 2026-12-29 (decisions 79–82)

First owner walkthrough findings moved out of the backlog into slices: **33** (J7 confirm-token staleness blocker + G1/G6/H8/F5), **34** (scan progress/cancel/request fairness on fast disks: F2, K4, C3), **35** (resizable columns + middle-ellipsis paths: H7). Owner notes live in `docs/qa-checklist.md` → "Walkthrough log". Still parked:

- Explorer window foreground in `--web` mode (checklist I1) — accepted OS behaviour, decision 81; revisit only if a supported API appears
- ACL-locked descendants of non-protected folders stay selectable/queueable — by design (decision 33 protects roots/ancestors); checklist wording clarified, no code change
- (moved into slice 35, decision 83) Queue delete results + `Undo last batch` placement below the long queue table.

