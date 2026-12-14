# Architecture

## Versions & build
- .NET 10 (LTS), C# latest; Avalonia 12.2 (Fluent 2 theme), dark/light.
- Projects:
  - `Ballast.Core` — data model, scanner, rules, suggestion engine. No UI deps, no direct OS calls; all filesystem access behind abstractions.
  - `Ballast.Platform` — OS implementations: drive enumeration, recycle-bin/trash move, protected-path denylist, reparse-point detection (Windows, Linux, macOS).
  - `Ballast.Ai` — AI provider abstraction + verification (post-MVP).
  - `Ballast.Cli` — headless CLI over Core (`scan`, `report`, `suggest`, later `bench`); agent-test surface.
  - `Ballast.App` — Avalonia UI.
  - `Ballast.WebApi` — loopback-only ASP.NET Core minimal API for the React prototype (read-only, decision 51).
  - `web/` — React + TypeScript + Vite prototype UI, served by Ballast.WebApi.
  - `tests/Ballast.Core.Tests` — xUnit, in-memory fake filesystem.
  - `tests/Ballast.App.Tests` — App view-model unit tests.
  - `tests/Ballast.WebApi.Tests` — WebApi service-layer tests.
  - `tests/Ballast.IntegrationTests` — opt-in real-drive read-only tests.
- Packaging: self-contained single-file per RID, win-x64 first; trimming decided by smoke test at the packaging slice.

## Core abstractions (signatures illustrative, not final)
- `IFileSystem` / `IDirectoryEnumerator` (in Core, implemented in Platform): enumerate entries returning name, size, dates, attributes, `IsReparsePoint`. In-memory fake for unit tests.
- `Scanner`: parallel worker pool consuming a directory queue; bounded concurrency ≈ CPU count; never follows reparse points (recorded, flagged); `CancellationToken`; `IProgress<ScanProgress>` (files/s, bytes/s, current dir); partial results: folder sizes aggregate as directories complete.
- `SizeTree`: node model (path, name, logical size, children, flags). Sorted/filtered views are derived on demand, never stored.
- `IPlatformServices` (Platform): `GetDrives()`, `MoveToTrash(paths)`, `GetProtectedPaths()`, `IsProtected(path)`.
- Rules engine: rules as data (JSON), loaded at startup; evaluates SizeTree → `Suggestion(id, ruleId, paths, totalSize, risk, explanation, evidence)`. Details in `suggestion-engine.md`.

## Data flow
`CLI/App → Scanner (via IFileSystem) → SizeTree → RulesEngine → Suggestions → review UI → CleanupQueue → IPlatformServices.MoveToTrash → ActionLog`.

## Testing approach
- **Unit** (CI): in-memory fake FS; edge cases: reparse-point loops, access-denied entries, empty dirs, very deep paths, unicode names, cancellation mid-scan.
- **Integration** (opt-in, NOT CI): real-drive read-only tests; run only when an env var like `BALLAST_TEST_REALPATH=<dir>` is set; never destructive (read/scan only); skip silently otherwise.
- **Speed**: CLI bench harness (e.g. `ballast bench <path>`) reporting files/s and MB/s; run locally by the owner on a real drive; numbers are guidance, no CI threshold gates.
- **Smoke**: coding agents exercise the current slice's "How to run" CLI/App commands each session.
- Never run destructive operations against real user directories in any test (AGENTS.md rule).

## UI responsiveness
- Scan runs on background workers; UI consumes `IProgress`; no blocking of the UI thread; cancel always honored promptly.

## Known limitations (accepted)
- NTFS hardlinks double-counted (backlog).
- Cloud placeholder (OneDrive) sizes not interpreted (out of MVP).
- Undo limited to what the OS trash supports; permanent deletes (extra confirmation) are logged but not undoable.
