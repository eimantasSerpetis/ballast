# Changelog

Notable, user-facing changes to Ballast. New releases are added at the top.

> **Platform note:** Linux and macOS builds are for testing only and have not been tested by the maintainer.

## v0.2.0

Ballast 0.2.0 is the first release with the new desktop app and web interface.

### Added

- **New desktop app** for Windows, shipping as one self-contained `Ballast.Desktop.exe` — no installer, no administrator rights and no separate .NET installation needed.
- **Browser mode** (`--web`): the same app can be opened in your browser from a loopback-only local address.
- **Custom explorer** with breadcrumbs, quick folder stats and clear markers for protected and unreadable folders.
- **Live scan progress** with real progress for whole drives, counters and current folder, plus prompt cancel and the option to keep browsing while a scan runs.
- **Results tabs**: a size tree, largest files and folders, and a filters tab for extension, size and modified-date queries.
- **Cleanup suggestions** with Safe / Review / Risky columns. Suggestions group repeated matches into folder rows, can be filtered by size and view mode, and explain why each item was suggested.
- **Cross-scan cleanup queue** that keeps entries between scans, shows total size and risk levels, and supports both per-item and delete-all.
- **Safe deletion with undo**: dry-run review before deleting, move to Recycle Bin as the default, permanent delete behind an explicit extra confirmation, an action log of everything deleted, and one-click undo of the last batch where the Recycle Bin supports it.
- **Light and dark themes**, following your system by default with a manual toggle that is remembered.
- **"Show in File Explorer"** in row context menus, plus copy-path.
- **Resizable table columns** and path shortening that keeps file names readable.
- **Scan history** with recent scans and reopening of results from the current session.

### Changed

- Replaced the previous desktop interface with the new desktop app and web interface.
- Scan history is metadata-only: a scan from an earlier session can be started again, but its full results are not stored on disk.
- The desktop window has a minimum size so the layout stays usable, and tables adapt on narrow windows.

### Fixed

- Scan progress and cancel now keep up on fast drives; the window stays responsive and a second tab is not blocked while a scan runs.
- Deleting from the queue no longer fails with a confirmation error after the app has been open for a while or in a reused browser session.
- The drive-scan progress bar now shows its fill clearly.
- Various layout fixes: suggestion grouping and overlap issues, queue row spacing and column behaviour, disabled controls and narrow-window layouts.

> **Platform note:** Linux and macOS builds are for testing only and have not been tested by the maintainer.
