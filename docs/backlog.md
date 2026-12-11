# Backlog

Parked ideas, not scheduled. Promote into `scope.md` (MVP or Later) when accepted.

- Sunburst visualization as an alternative view (decided against for MVP; treemap only)
- Switchable viz modes (treemap + sunburst)
- Auto-update for the portable exe
- Windows Explorer shell extension ("scan this folder")
- Command-line JSON output mode for scripting (beyond basic CLI)
- Whitespace/hardlink-aware size accounting (NTFS hardlinks can double-count)
- Coupling to keep in mind (not an idea, a reminder): `MainViewModel.QueueTabIndex = 4` assumes the Treemap tab stays at index 1 in `MainView.axaml` (slice 09 fills the existing placeholder, does not move it). If tab order ever changes, update the constant.
