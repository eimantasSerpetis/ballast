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
- `Scanner`: parallel worker pool consuming a blocking directory queue (idle workers block, no spin); workers run on dedicated long-running threads so the request thread pool stays free; bounded concurrency ≈ CPU count; never follows reparse points (recorded, flagged); `CancellationToken` checked per item; `IProgress<ScanProgress>` (files/s, bytes/s, current dir) is time-throttled (~100 ms via `ScannerOptions.ProgressInterval`, decision 80) plus an always-sent final snapshot; partial results: folder sizes aggregate as directories complete.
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
- **Scan history**: `HistoryStore` appends metadata (path, startedUtc, durationMs, status, files, folders, bytes) to `%LOCALAPPDATA%\Ballast\history.json` at completion and cancel — never trees. Newest first, cap 100, corrupt-file tolerant. Slice 26 measured full-tree persistence (decision 63) and the owner called **NO-GO**: gzip trees would cost 10–22 B/node on disk but reopen needs 1–2 s + ~1 GB heap per million nodes — history stays metadata-only, and a host restart keeps the slice-21 rescan prompt for every history row.
- **Explorer**: `GET /api/explorer/list?path=` is one non-recursive enumeration over `IFileSystem` (never the `Scanner`): rows + direct-child quick stats from that same enumeration. Locked (access-denied) child folders are probed exactly one read deep and surfaced as `accessDenied` stub rows — visible, no details; a locked target returns `accessDenied: true` with empty rows. Unknown paths → 404; nothing ever 500s. Enumeration aborts on client disconnect.
- Safety: the API is loopback-only and read-only; destructive endpoints arrive in slices 23–24 behind the session-confirm header transport (Brief §6).

## Desktop host (slice 27, decision 64)
- **One host, two faces**: `Ballast.Desktop` builds the WebApi app in-process (`Program.BuildApp(uiFiles)`) bound to 127.0.0.1:5155 only — the webview window and the `--web` browser mode both load the same served URL; nothing else changed in the API surface.
- **Webview**: Photino.NET (decision 64, spike-verified single-file on win-x64) opens a native window loading `http://127.0.0.1:5155/`; server runs in the background, window close stops the host.
- **Embedded UI**: `web/dist` is embedded into the exe at build time when present (conditional ItemGroup keeps Node-free builds working) and served from memory via `EmbeddedFileProvider` — never from disk paths next to the binary. When not embedded, the host behaves like a bare WebApi run (API up, "run npm build" note).
- **Modes**: no args → window; `--web` → print URL + serve (browser auto-open parked in backlog); `--smoke-scan <dir>` → headless: boot host, serve UI check (confirm token injected), start a real scan through `/api/scan`, wait for completion, exit 0/nonzero — the release smoke path (slice 28 uses it on the published exe).
- **Publish**: single-file, self-contained, untrimmed win-x64 (decision 8 fallback path); native libs self-extract (`IncludeNativeLibrariesForSelfExtract`); the referenced framework-dependent `Ballast.WebApi` contributes only its managed dll (`ValidateExecutableReferencesMatchSelfContained=false`).

## Known limitations (accepted)
- NTFS hardlinks double-counted (backlog).
- Cloud placeholder (OneDrive) sizes not interpreted (out of MVP).
- Undo limited to what the OS trash supports; permanent deletes (extra confirmation) are logged but not undoable.

## Release pipeline (slice 28, decision 84)
- Tag push `v*` triggers `.github/workflows/release.yml`: a `changelog` job extracts the matching `CHANGELOG.md` section with `scripts/changelog-section.mjs` (fails the run if missing; prerelease tags use the base version section), `windows` builds the web UI + publishes + smoke-tests `Ballast.Desktop.exe` and zips `Ballast_win-x64.zip`, `cross` does compile-only publishes for linux-x64/osx-arm64/osx-x64, and `release` creates the GitHub release with the section as body plus an asset/platform note. Prerelease tags create a **draft** release only.
- Branding (slice 28): chosen mark C3 (detailed plumb weight, flat orange shapes) in `docs/brand/`; `web/public/favicon.svg` is the simplified small mark; `Ballast.Desktop` embeds `ballast-icon.ico` for the exe (`ApplicationIcon`) and window (`SetIconFile` after extracting to temp since Photino takes a path).
