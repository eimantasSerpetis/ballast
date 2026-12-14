# Repo map

Structure index: what is where. Behavior/design explanations live in `docs/architecture.md`, `docs/slices/*`, and code comments — not here. Keep entries to path + one line. Update this map whenever a slice changes structure or key files (see AGENTS.md Definition of done).

## Projects

- `Ballast.Core` — data model, scanner, filters, rules/suggestion engine, settings (no UI/OS deps)
- `Ballast.Platform` — OS implementations: real filesystem, platform services, protected paths
- `Ballast.Ai` — placeholder for AI verification (post-MVP; currently empty)
- `Ballast.Cli` — headless CLI over Core (scan, filters, suggestions)
- `Ballast.App` — Avalonia UI (MVVM, hand-rolled base classes)
- `Ballast.WebApi` — ASP.NET Core minimal API for the React UI (loopback-only); endpoints cover scan sessions, per-scan stats/largest/filter/suggestions, the cleanup queue, and the guarded safe-delete chain (dry-run/delete/delete-all/undo/log)
- `web/` — React + TypeScript + Vite prototype UI (built to `web/dist`, served by Ballast.WebApi)
- `tests/Ballast.Core.Tests` — unit tests for Core (fake filesystem)
- `tests/Ballast.App.Tests` — unit tests for App view models
- `tests/Ballast.IntegrationTests` — real-drive read-only tests gated on `BALLAST_TEST_REALPATH`, plus the destructive-safe trash round trip (`TrashRoundTripTests.cs`, platform-level + executor-level + real-error assertion) gated on `BALLAST_TEST_TRASH` (on in CI)
- `tests/Ballast.WebApi.Tests` — unit tests for the WebApi service layer (fake filesystem)

## Key interfaces & contracts

- `IFileSystem` — declared `Ballast.Core/FileSystem/IFileSystem.cs`; test fake: `tests/Ballast.Core.Tests/FakeFileSystem.cs`; real impl: `Ballast.Platform/RealFileSystem.cs`
- `IPlatformServices` — declared `Ballast.Core/Platform/IPlatformServices.cs`; impl: `Ballast.Platform/PlatformServices.cs`; includes the trash contract (`SupportsTrash`, `GetTrashQuota`, `MoveToTrash`, `RestoreFromTrash`, `PermanentDelete`)
- `IProtectedPathSource` — declared `Ballast.Core/Platform/ProtectedPathCheck.cs`; impl: `Ballast.Platform/PlatformServices.cs`
- `IUiDispatcher` — declared `Ballast.App/ViewModels/ShellViewModel.cs`; impl: `Ballast.App/AvaloniaUiDispatcher.cs`
- `QuickTarget` — record on `IPlatformServices` (`GetQuickTargets()`): known-folder scan chips for the Home screen (decision 47); test fakes: `FakePlatform` (Core.Tests) / `FakePlatformServices` (App.Tests)

## Key files

### Ballast.Core
- `Scanning/Scanner.cs` — parallel directory scanner (post-order size aggregation; reparse points flagged, never followed)
- `Scanning/SizeNode.cs` — tree node model (size, modified time, reparse flag)
- `Scanning/ScanProgress.cs` — progress event model + ETA estimator
- `Reporting/ScanReport.cs` — scan result model (schema v1, JSON-serializable)
- `Filters/FilterParser.cs`, `Filters/NodeFilter.cs`, `Filters/LargestQuery.cs` — shared filter syntax, matching, largest-N query
- `Rules/RuleEngine.cs` — turns rule sets into suggestions; drops protected/ancestor items
- `Rules/RuleSetLoader.cs` — loads JSON rule sets from `Rules/Data/*.json`
- `Rules/GlobMatcher.cs` — glob matching for rule criteria
- `Rules/CleanupRule.cs`, `Rules/Suggestion.cs` — rule + suggestion models
- `Formatting/DisplayFormat.cs` — shared size/elapsed/ETA formatting
- `Settings/AppSettings.cs` — settings model + JSON store (`RecentTargets`: deduped, max 5, newest first; decision 47)
- `Cleanup/CleanupQueue.cs` — `CleanupEntry`/`CleanupTotals` queue model + `CleanupQueueBuilder` (dedupe overlapping rules)
- `Cleanup/TrashQuotaEvaluator.cs` — `TrashVolume.RootOf` + recycle-bin quota pre-check flagging oversized items permanent
- `Cleanup/CleanupExecutor.cs` — safe-delete chain: protected re-check → OS delete → log; gated permanent path; best-effort undo
- `Cleanup/ActionLog.cs` — JSONL action log (`%LOCALAPPDATA%\Ballast\actions.jsonl`), corrupt-line tolerant
- `Visualization/SquarifiedLayout.cs` — pure squarified treemap layout math (proportional areas, no overlaps)
- `Visualization/TreemapRect.cs` — UI-free rectangle type for treemap pixel space
- `Visualization/TreemapBuilder.cs` — builds the drawable tile list (collapse sub-8×8 px tiles into per-parent "other", recursion into large folder tiles)
- `Visualization/TreemapTile.cs` — one drawable tile (real node or "other" aggregate)
- `Visualization/ExtensionCategory.cs` — file-type categories (docs/media/code/archives/executables/other) + classifier

### Ballast.Platform
- `RealFileSystem.cs` — System.IO implementation of `IFileSystem`
- `PlatformServices.cs` — drive enumeration + protected-path source + trash-layer entry points (STA runner)
- `ProtectedPaths.cs` — Windows protected-path list
- `TrashInterop.cs` — `IFileOperation` COM interop: MoveToTrash (bin destination per item), PermanentDelete, `SHQueryRecycleBinW` + BitBucket registry quota
- `RecycleBinFile.cs` — `$I`/`$R` metadata reader + strict restore of one bin item
- `BallastPaths.cs` — app-data paths (`%LOCALAPPDATA%\Ballast`, action log, scan history, cleanup queue)

### Ballast.Cli
- `Program.cs` — CLI entry point (scan, report, largest/filters, suggest, clean --dry-run)
- `ScanProgressDisplay.cs` — progress rendering to console

### Ballast.App
- `Program.cs`, `App.axaml(.cs)`, `MainWindow.axaml(.cs)` — Avalonia bootstrap (`--smoke-scan <dir>` headless arg runs the real scanner and exits; used by the release smoke test). `App.axaml.cs` wires `ShellViewModel` (settings store, quick targets, persisted recents)
- `ViewModels/ShellViewModel.cs` — top-level state machine (target → progress → tabs); owns the shared cleanup queue, `GoHome()`, recent-target recording, drive refresh after each scan
- `ViewModels/TargetViewModel.cs` (+ `TargetChipViewModel`) — Home screen: drive cards, quick-target chips, recents (dedupe/max-5), double-click scan
- `ViewModels/DriveRowViewModel.cs` — drive card row: usage text/fraction, `DriveUsageLevel` thresholds (Ok/Warn/Full), `ShortLabel` for the slim strip
- `ViewModels/MainViewModel.cs` (+ `ScanSummary`) — main window: scan-summary header, sidebar two-click scan flow with queue guard (`ScanConfirmationRequired`/`ResolveScanConfirmation`), tab strip (`SelectedTabContent`), compact-layout state (`IsCompactLayout`/`IsSidebarExpanded`)
- `ViewModels/ProgressViewModel.cs` — scan progress display
- `ViewModels/TreeTabViewModel.cs` — tree tab (flat virtualized list, drill-down)
- `ViewModels/LargestTabViewModel.cs` — largest files tab + filter parsing
- `ViewModels/SuggestionsTabViewModel.cs` — suggestions tab (groups, Add-to-queue hand-off)
- `ViewModels/QueueTabViewModel.cs` — queue tab: entries, ReviewViewModel (dry-run review + permanent gate), deletion/undo flow, open-log
- `ViewModels/CleanupPhase.cs` — queue flow state enum (Ready/Review/Deleting/Done)
- `ViewModels/TreemapTabViewModel.cs` — treemap tab state (current folder, legend, breadcrumb; shares navigation with the Tree tab via the MainViewModel relay)
- `Controls/TreemapControl.cs` — custom-rendered squarified treemap (DrawingContext, hover tooltip, click/Enter zoom, arrows/keyboard nav, right-click menu, visibility virtualization)
- `Controls/TreemapPalette.cs` — single source of truth for treemap colors (tiles, legend, focus outline)
- `Views/MainView.axaml(.cs)` — shell: summary header + breadcrumb (dropdown in compact mode), full/slim sidebar templates, tab strip; `SizeChanged` sets `IsCompactLayout` below 800px width
- `Views/TargetView.axaml`, `Views/ProgressView.axaml` — target selection (cards + chips), progress views
- `Views/TreeTabView.axaml`, `Views/LargestTabView.axaml`, `Views/SuggestionsTabView.axaml`, `Views/QueueTabView.axaml`, `Views/TreemapTabView.axaml` — tab views

### Ballast.WebApi
- `Program.cs` — loopback-only Kestrel on 127.0.0.1:5155; endpoints GET /api/targets (drives + quick targets + recents + history), POST /api/scan → 202 `{scanId}` (409 while running), GET /api/scan/{id}/progress (SSE, events "progress"/"done"), POST /api/scan/{id}/cancel (404 unknown id, 409 not running), GET /api/tree/children?scanId=&path= (404 unknown, 409 while that scan runs), GET /api/explorer/list?path= (404 unknown), GET /api/sessions (finished sessions newest-first, `hasTree` retention flag), GET /api/queue + POST /api/queue/add|remove|clear (slice 23); slice 24 safe delete: POST /api/queue/dry-run (read-only review), POST /api/queue/delete|delete-all|undo behind the session confirm guard (400 without header token + confirmed=true), GET /api/queue/log?tail=; a response middleware injects the confirm token into served HTML (`window.__ballastConfirm`); serves `web/dist` when present and prints the URL; `public partial class Program` anchors the test host
- `ConfirmGuard.cs` — session confirm guard (Brief §6 transport): startup random token, header `X-Ballast-Confirm` + `confirmed=true` payload required, token script injection helper; token never logged
- `QueueCleanupService.cs` — slice-24 safe-delete orchestration over Core `CleanupExecutor`: quota-aware dry-run (totals, per-risk breakdown, permanent-gate flags, missing report), guarded delete batches (trash mode refuses quota-oversized items; permanent mode gated by confirmed), missing = reported result and batch continues, successful entries removed from the queue, one-shot in-memory undo of the last batch, action-log tail
- `Dtos.cs` — hand-written DTOs (decision 51, no codegen)
- `TargetsService.cs` — Home payload: drives with ok/warn/full usage levels, quick targets, persisted recents, scan-history rows
- `ScanSession.cs` — `ScanSession` (id, target, status, startedUtc, duration, files/folders/bytes, result tree ref) + `ScanSessionStore` (thread-safe registry, one active scan, last 3 completed trees retained, oldest evicted)
- `ScanHost.cs` — executes scans into sessions: TryStart→session (409 when busy), Cancel per id, SSE snapshots via `ScanProgressEstimator`, terminal summary, `onFinished` hook (history/recents)
- `HistoryStore.cs` — scan-history metadata (`%LOCALAPPDATA%\Ballast\history.json`, newest first, cap 100, corrupt-tolerant; decision 58)
- `QueueService.cs` — cross-scan cleanup queue (`%LOCALAPPDATA%\Ballast\queue.json`): add (case-insensitive dedupe, no-op on duplicates), remove, clear, list with advisory missing flags (`ListWithFlags` for the delete chain); protected paths rejected with a reason and never queued (Brief §6); risk + source scanId travel with the entry at add time
- `ExplorerService.cs` — arbitrary-path listing over `IFileSystem`: one non-recursive enumeration + direct-child quick stats, locked child folders probed one read deep → `accessDenied` stub rows, reparse rows flagged, aborts on client disconnect
- `TreeService.cs` — lazy one-level children of a session's tree, size-desc + ordinal tie-break, absolute-path lookup against the scan root (decision 52); child rows carry a protected flag
- `ResultsService.cs` — slice-22 results queries over a retained tree: stats (totals + extension-category distribution + top extensions), largest top-N (Core `LargestQuery`, cap 1000), bounded filter rows (Core `NodeFilter` semantics + maxSize/after/before), suggestions (Core `RuleEngine` with host protected paths); result/suggestion rows carry protected flags

### web/
- `src/App.tsx` — cutover shell: sidebar + main view (explorer/results/queue) + bottom bar; one SSE stream for the active scan; history reopen-or-rescan matching against /api/sessions; owns the live queue badge count
- `src/tokens.css` — design tokens (decision 58): threshold/risk/category colors, spacing, type scale, radii; one theme
- `src/Sidebar.tsx` — persistent sidebar: drives with threshold bars, quick targets, recents, history rows, queue entry with live count badge; icon rail below ~720px
- `src/ExplorerView.tsx` — breadcrumb + quick stats + windowed rows (folders first, name-sorted); locked stub rows with expandable note, reparse glyph; stale-fetch abort on navigation
- `src/BottomBar.tsx` — [Scan this folder]↔[Cancel] + inline progress (determinate % for drive roots only — decision 45), counters, skipped badge
- `src/ResultsView.tsx` — post-scan results: summary + working tab strip (Tree / Stats / Filters / Suggestions), tab state client-side
- `src/StatsTab.tsx` — totals row, extension-category bars with category color dots, largest top-N selector (25–1000, files/folders) with per-row [+] / risk badge (slice 23)
- `src/FiltersTab.tsx` — extension chips (from stats topExtensions), size range (MB), modified range (dates) → bounded result rows with per-row [+] / risk badge (slice 23)
- `src/SuggestionsTab.tsx` — suggestions grouped by rule with risk badges, rendered explanation, group totals; per-item checkboxes (unchecked by default, decision 12) + [Add checked] per group queues with the rule's risk (slice 23)
- `src/QueueView.tsx` — queue page: cross-scan entries with path/size/risk badge/source scan/missing badge, per-item [Delete] and [Delete all…] behind the server-dry-run confirmation dialog (risk-summary totals, permanent gate with checkbox, missing report), dry-run review panel, per-item results (recycled/permanent/failed/missing), [Undo last batch], [Open log]; per-item [Remove], [Clear all] (slice 23)
- `src/QueueBits.tsx` — shared queue UI: RiskBadge, ProtectedLock (lock glyph for protected rows), AddToQueueButton (flash feedback + badge refresh), toQueueItem helper (manual rows queue as review risk)
- `src/TreeView.tsx` — lazy expand via /api/tree/children, breadcrumb navigation, simple scroll windowing (re-scoped to a results-tab body); per-row [+] / risk badge (slice 23)
- `src/icons.tsx` — inline SVG icons (no icon package)
- `src/api.ts` — typed fetch helpers + DTO interfaces + formatters (incl. explorer/sessions clients; slice-24 destructive calls send the `X-Ballast-Confirm` header from the injected token + `confirmed=true`)
- `src/index.css` — plain CSS shell layout + component styling (imports tokens.css; no component library)

## Tests

- `tests/Ballast.Core.Tests` → covers Ballast.Core; `FakeFileSystem.cs` is the in-memory FS helper; `CleanupQueueBuilderTests`/`TrashQuotaEvaluatorTests`/`ActionLogTests` (+ `CleanupExecutorTests` in `ActionLogTests.cs`) cover the cleanup chain; `SquarifiedLayoutTests`/`TreemapBuilderTests`/`ExtensionCategoryTests` cover the treemap layout; `TreemapPerfTests` is the 200k-node timing guard
- `tests/Ballast.App.Tests` → covers App view models; `TestSupport.cs` holds shared helpers (`FakePlatformServices` scriptable fake, `ImmediateDispatcher`, `TreeFake`); `QueueTabViewModelTests.cs` covers review/undo/log flow; `TreemapTabViewModelTests.cs` covers treemap zoom/breadcrumb/IsEmpty; `TargetViewModelTests.cs` covers quick targets/recents/double-click scan; `MainViewModelTests.cs` covers the queue guard, tab strip, summary text, compact toggles; `ShellViewModelTests.cs` covers recents recording, drive refresh, queue survival, `GoHome`
- `tests/Ballast.WebApi.Tests` → covers the WebApi service layer (`TargetsServiceTests`, `ScanHostTests`, `TreeServiceTests`, `HistoryStoreTests`, `ExplorerServiceTests`, `ResultsServiceTests`, `QueueServiceTests` with the `FakeFs` in-memory filesystem, plus slice-24 `QueueCleanupServiceTests` — the queue-flow coverage ported from App.Tests (review breakdown, permanent gate, protected re-check, undo, log contract, missing/staleness) on `FakePlatform.cs` — and `ConfirmGuardTests`: hosted guard tests over `Microsoft.AspNetCore.Mvc.Testing` (unguarded/unconfirmed/wrong-token → 400, no-CORS preflight, token embedded in served HTML)): targets assembly incl. history rows, session lifecycle (start/409/cancel/complete/404) + 3-tree retention eviction + finished hook + finished-session listing (newest-first, hasTree), history persistence round trip + 100-cap + corrupt-file tolerance, children sorting + path lookup + per-session scoping + reparse flags, explorer listing + quick stats + access-denied stubs + disconnect abort, results queries (stats totals/distribution, largest ordering + 1000-cap + clamp, filter parity with `NodeFilter` incl. unknown-modified and truncation, suggestions grouping/risk/protected drop), queue add/dedupe + protected rejection + missing flags + remove/clear + persistence round trip + corrupt-tolerant load, safe-delete chain + confirm guard
- `tests/Ballast.IntegrationTests` → real-drive, read-only; skipped unless `BALLAST_TEST_REALPATH` is set; `TrashRoundTripTests.cs` (platform-level round trip, executor-level queue round trip with undo, and a nonexistent-path real-error test — all destructive-safe on self-created temp dirs) is a separate opt-in gated on `BALLAST_TEST_TRASH`

## Build/config files

- `Ballast.slnx` — solution (SDK-style .slnx)
- `Directory.Build.props` — shared TFM (net10.0), nullable, warnings-as-errors
- `Directory.Packages.props` — central NuGet version management
- `global.json` — SDK 10.0.404 pin
- `.gitattributes` — LF line-ending policy
- `.editorconfig` — code style
- `.github/workflows/ci.yml` — CI (web UI build via setup-node, then dotnet build + test)
- `.github/workflows/release.yml` — tag-triggered release: publishes self-contained single-file exes per RID (win-x64 smoke-tested, linux-x64/osx-arm64/osx-x64 compile-only), zips one exe per RID, creates a GitHub release with auto notes
- `Ballast.App/Properties/PublishProfiles/*.pubxml` — per-RID publish profiles (win-x64, linux-x64, osx-arm64, osx-x64); single-file/self-contained settings live in `Ballast.App.csproj`

## Docs index

- `docs/PROJECT_BRIEF.md` — vision, principles, safety rules (§6 non-negotiable)
- `docs/decisions.md` — settled decision policy table (do not relitigate)
- `docs/decisions-archive.md` — full decision reasoning (read only when disputed)
- `docs/architecture.md` — how the system works (behavior/design)
- `docs/suggestion-engine.md` — rule/suggestion engine design
- `docs/ui-design.md` — UI design
- `docs/scope.md` — MVP scope
- `docs/backlog.md` — parked ideas
- `docs/slices/NN-*.md` — one file per implementation slice (work orders + Done notes)
- `docs/harness-switch.md` — Kilo→pi harness switch plan (guardrails spec, implementation notes, trial/cleanup steps)
- `.pi/prompts/plan.md` — pi planner prompt (steady-state planning role)
- `.pi/prompts/slice.md` — pi coder prompt (pointer; rules live in AGENTS.md)
- `.pi/extensions/guardrails.ts` — pi extension: destructive-command gate (outside repo/temp), `%LOCALAPPDATA%\Ballast` + secrets protection, `/plan-mode`
- `scripts/guardrails.test.mjs` — checklist for the guardrails extension (`node scripts/guardrails.test.mjs`)
- `docs/repo-map.md` — this file

## Current state

- Done: slices 00–10, 13–15, 19–24 (24: guarded safe delete — dry-run, per-item + delete-all, undo, log; queue-flow coverage now lives in WebApi.Tests, the precondition for slice 25).
- Next: slice 25 (remove `Ballast.App`), then 26–28. Slice 11 (MFT scan) follows v0.2.0 (slice 28).
- Per-slice delivery details live in the slice files' Done notes — not here. Commands live in `AGENTS.md` — not here.
