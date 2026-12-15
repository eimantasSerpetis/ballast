# Architecture

## Versions & build
- .NET 10 (LTS), C# latest.
- Projects:
  - `Ballast.Core` — data model, scanner, rules, suggestion engine. No UI deps, no direct OS calls; all filesystem access behind abstractions.
  - `Ballast.Platform` — OS implementations: drive enumeration, recycle-bin/trash move, protected-path denylist, reparse-point detection (Windows, Linux, macOS).
  - `Ballast.Ai` — AI provider abstraction + verification (post-MVP).
  - `Ballast.Cli` — headless CLI over Core (`scan`, `report`, `suggest`, later `bench`); agent-test surface.
  - `Ballast.WebApi` — presentation backend: loopback-only ASP.NET Core minimal API serving the React UI.
  - `web/` — React + TypeScript + Vite UI (the presentation layer since the slice-19 GO pivot, decision 57), served by Ballast.WebApi.
  - `tests/Ballast.Core.Tests` — xUnit, in-memory fake filesystem.
  - `tests/Ballast.WebApi.Tests` — WebApi service-layer tests (incl. the queue-flow coverage ported from the retired App.Tests).
  - `tests/Ballast.IntegrationTests` — opt-in real-drive read-only tests.
- Packaging: paused since slice 25 (the Avalonia app was removed; slices 27/28 rebuild the desktop shell and release workflow).

## Core abstractions (signatures illustrative, not final)
- `IFileSystem` / `IDirectoryEnumerator` (in Core, implemented in Platform): enumerate entries returning name, size, dates, attributes, `IsReparsePoint`. In-memory fake for unit tests.
- `Scanner`: parallel worker pool consuming a directory queue; bounded concurrency ≈ CPU count; never follows reparse points (recorded, flagged); `CancellationToken`; `IProgress<ScanProgress>` (files/s, bytes/s, current dir); partial results: folder sizes aggregate as directories complete.
- `SizeTree`: node model (path, name, logical size, children, flags). Sorted/filtered views are derived on demand, never stored.
- `IPlatformServices` (Platform): `GetDrives()`, `MoveToTrash(paths)`, `GetProtectedPaths()`, `IsProtected(path)`.
- Rules engine: rules as data (JSON), loaded at startup; evaluates SizeTree → `Suggestion(id, ruleId, paths, totalSize, risk, explanation, evidence)`. Details in `suggestion-engine.md`.

## Data flow
`CLI/Web UI → Scanner (via IFileSystem) → SizeTree → RulesEngine → Suggestions → review UI → CleanupQueue → IPlatformServices.MoveToTrash → ActionLog`.

## Testing approach
- **Unit** (CI): in-memory fake FS; edge cases: reparse-point loops, access-denied entries, empty dirs, very deep paths, unicode names, cancellation mid-scan.
- **Integration** (opt-in, NOT CI): real-drive read-only tests; run only when an env var like `BALLAST_TEST_REALPATH=<dir>` is set; never destructive (read/scan only); skip silently otherwise.
- **Speed**: CLI bench harness (e.g. `ballast bench <path>`) reporting files/s and MB/s; run locally by the owner on a real drive; numbers are guidance, no CI threshold gates.
- **Smoke**: coding agents exercise the current slice's "How to run" commands each session.
- Never run destructive operations against real user directories in any test (AGENTS.md rule).

## WebApi design (the presentation backend — React cutover, decisions 51/57/58)
- **Scan sessions**: `ScanSessionStore` keeps all session metadata for the host lifetime but retains only the last 3 completed `SizeNode` trees in memory (oldest evicted — a large scan is tens of MB); one active scan at a time, second start → 409. Scans are addressed by `scanId` everywhere (`/api/scan/{id}/progress`, `/api/scan/{id}/cancel`, `/api/tree/children?scanId=`).
- **Scan history**: `HistoryStore` appends metadata (path, startedUtc, durationMs, status, files, folders, bytes, scanId) to `%LOCALAPPDATA%\Ballast\history.json` at completion and cancel — newest first, cap 100, corrupt-file tolerant.
- **Persisted trees (slice 26, decision 63)**: at completion/cancel, `ScanTreeStore` writes the full tree as a gzip JSON `ScanReport` to `%LOCALAPPDATA%\Ballast\scans\<scanId>.json.gz` (64 MB per-tree cap, none saved above it) and retains the newest 5 via `Retain(history)`. The `/api/sessions` handler registers history rows whose tree file exists as metadata-only sessions (lazy `ResultLoader`); the first tree/stats/… request hydrates the `ScanSession` from disk, so a host restart never orphans a persisted scan and no reopen pays a load unless the user opens it. Evicted in-memory trees fall back to the loader; trees not persisted (oversized/evicted/failed) keep the slice-21 rescan prompt.
- **Explorer**: `GET /api/explorer/list?path=` is one non-recursive enumeration over `IFileSystem` (never the `Scanner`): rows + direct-child quick stats from that same enumeration. Locked (access-denied) child folders are probed exactly one read deep and surfaced as `accessDenied` stub rows — visible, no details; a locked target returns `accessDenied: true` with empty rows. Unknown paths → 404; nothing ever 500s. Enumeration aborts on client disconnect.
- Safety: the API is loopback-only and read-only; destructive endpoints arrive in slices 23–24 behind the session-confirm header transport (Brief §6).

## Known limitations (accepted)
- NTFS hardlinks double-counted (backlog).
- Cloud placeholder (OneDrive) sizes not interpreted (out of MVP).
- Undo limited to what the OS trash supports; permanent deletes (extra confirmation) are logged but not undoable.
