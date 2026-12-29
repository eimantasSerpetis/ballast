# Repo map

Structure index: what is where. Behavior/design explanations live in `docs/architecture.md`, `docs/slices/*`, and code comments — not here. Keep entries to path + one line. Update this map whenever a slice changes structure or key files (see AGENTS.md Definition of done).

## Projects

- `Ballast.Core` — data model, scanner, filters, rules/suggestion engine, settings (no UI/OS deps)
- `Ballast.Platform` — OS implementations: real filesystem, platform services, protected paths
- `Ballast.Ai` — placeholder for AI verification (post-MVP; currently empty)
- `Ballast.Cli` — headless CLI over Core (scan, filters, suggestions)
- `Ballast.WebApi` — ASP.NET Core minimal API + React UI backend (loopback-only); endpoints cover scan sessions, per-scan stats/largest/filter/suggestions, the cleanup queue, and the guarded safe-delete chain (dry-run/delete/delete-all/undo/log)
- `Ballast.Desktop` — desktop host (slice 27): runs WebApi in-process on loopback, Photino webview window by default, `--web` browser mode, `--smoke-scan <dir>` headless; single-file self-contained win-x64 publish; window/exe icon (slice 28)
- `web/` — React + TypeScript + Vite UI (built to `web/dist`, served by Ballast.WebApi); `web/public/` holds the Ballast favicon assets
- `tests/Ballast.Core.Tests` — unit tests for Core (fake filesystem)
- `tests/Ballast.IntegrationTests` — real-drive read-only tests gated on `BALLAST_TEST_REALPATH`, plus the destructive-safe trash round trip (`TrashRoundTripTests.cs`, platform-level + executor-level + real-error assertion) gated on `BALLAST_TEST_TRASH` (on in CI)
- `tests/Ballast.WebApi.Tests` — unit tests for the WebApi service layer, incl. the queue-flow coverage ported from the retired App.Tests (slice 24/25)
- `tests/Ballast.Desktop.Tests` — host bootstrap tests for Ballast.Desktop (arg parsing, embedded-asset resolution)

## Key interfaces & contracts

- `IFileSystem` — declared `Ballast.Core/FileSystem/IFileSystem.cs`; test fake: `tests/Ballast.Core.Tests/FakeFileSystem.cs`; real impl: `Ballast.Platform/RealFileSystem.cs`
- `IPlatformServices` — declared `Ballast.Core/Platform/IPlatformServices.cs`; impl: `Ballast.Platform/PlatformServices.cs`; includes the trash contract (`SupportsTrash`, `GetTrashQuota`, `MoveToTrash`, `RestoreFromTrash`, `PermanentDelete`) and the OS reveal hook (`RevealInShell`, slice 32)
- `IProtectedPathSource` — declared `Ballast.Core/Platform/ProtectedPathCheck.cs`; impl: `Ballast.Platform/PlatformServices.cs`
- `QuickTarget` — record on `IPlatformServices` (`GetQuickTargets()`): known-folder scan chips for the Home screen (decision 47); test fake: `FakePlatform` (Core.Tests)

## Key files

### Ballast.Core
- `Scanning/Scanner.cs` — parallel directory scanner (`ScannerOptions`: workers, progress interval; blocking worker queue + dedicated threads; post-order size aggregation; reparse points flagged, never followed)
- `Scanning/SizeNode.cs` — tree node model (size, modified time, reparse flag)
- `Scanning/ScanProgress.cs` — progress event model + ETA estimator
- `Reporting/ScanReport.cs` — scan result model (schema v1, JSON-serializable)
- `Filters/FilterParser.cs`, `Filters/NodeFilter.cs`, `Filters/LargestQuery.cs` — shared filter syntax, matching, largest-N query
- `Rules/RuleEngine.cs` — turns rule sets into suggestions; drops protected/ancestor items
- `Rules/SuggestionGrouper.cs` — slice 31 pure grouping over file-rule matches: folder rows from the scan root, `(scan root)` bucket, level expansion, both size-filter scopes, flat files view, highest-risk merge, paging, files-under-folder resolution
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
- `Program.cs` — CLI entry point (scan, report, largest/filters, suggest, clean --dry-run, reveal)
- `ScanProgressDisplay.cs` — progress rendering to console

### Ballast.WebApi
- `Program.cs` — `BuildApp(uiFiles)` builds the loopback-only Kestrel app on 127.0.0.1:5155 (slice 27: extracted from top-level statements so Ballast.Desktop hosts it in-process with its own asset provider); top-level entry runs it; endpoints GET /api/targets (drives + quick targets + recents + history), POST /api/scan → 202 `{scanId}` (409 while running), GET /api/scan/{id}/progress (SSE, events "progress"/"done"), POST /api/scan/{id}/cancel (404 unknown id, 409 not running), GET /api/tree/children?scanId=&path= (404 unknown, 409 while that scan runs), GET /api/explorer/list?path= (404 unknown), GET /api/sessions (finished sessions newest-first, `hasTree` retention flag), GET /api/queue + POST /api/queue/add|remove|clear (slice 23); slice 24 safe delete: POST /api/queue/dry-run (read-only review), POST /api/queue/delete|delete-all|undo behind the session confirm guard (400 without header token + confirmed=true), GET /api/queue/log?tail=; slice 33 injected HTML leaves with `Cache-Control: no-store` (no ETag/Last-Modified); slice 31 suggestions: GET /api/scan/{id}/suggestions (summaries only), GET /api/scan/{id}/suggestions/{ruleId}/rows (grouped rows/paging/filters), POST /api/queue/add-suggestion (folder group → matched files only); slice 32: POST /api/shell/reveal (JSON-only body, no confirm header); a response middleware injects the confirm token into served HTML only (`window.__ballastConfirm`) and leaves `/api` routes — including SSE — unbuffered; result endpoints snapshot the retained tree per request; serves `web/dist` when present and prints the URL; `public partial class Program` anchors the test host
- `ConfirmGuard.cs` — session confirm guard (Brief §6 transport): startup random token, header `X-Ballast-Confirm` + `confirmed=true` payload required, token script injection helper; token never logged
- `ShellService.cs` — slice 32 "Show in File Explorer" validation + reveal call over `IPlatformServices`/`IFileSystem` (absolute/exists checks; relative → 400, missing → 404, OS refused → 502)
- `QueueCleanupService.cs` — slice-24 safe-delete orchestration over Core `CleanupExecutor`: quota-aware dry-run (totals, per-risk breakdown, permanent-gate flags, missing report), guarded delete batches (trash mode refuses quota-oversized items; permanent mode gated by confirmed), missing = reported result and batch continues, successful entries removed from the queue, one-shot in-memory undo of the last batch, action-log tail
- `Dtos.cs` — hand-written DTOs (decision 51, no codegen)
- `TargetsService.cs` — Home payload: drives with ok/warn/full usage levels, quick targets, persisted recents, scan-history rows
- `ScanSession.cs` — `ScanSession` (id, target, status, startedUtc, duration, files/folders/bytes/errors, result tree ref) + `ScanSessionStore` (thread-safe registry, one active scan, last 3 completed trees retained, oldest evicted); slice 26: full-tree persistence measured NO-GO — in-memory retention is the only tree reuse, history stays metadata-only
- `ScanHost.cs` — executes scans into sessions: TryStart→session (409 when busy), Cancel per id, SSE snapshots via `ScanProgressEstimator`, terminal summary, `onFinished` hook (history/recents)
- `HistoryStore.cs` — scan-history metadata (`%LOCALAPPDATA%\Ballast\history.json`, newest first, cap 100, corrupt-tolerant; decision 58; slice 26 measured full-tree persistence NO-GO — decision 63)
- `QueueService.cs` — cross-scan cleanup queue (`%LOCALAPPDATA%\Ballast\queue.json`): add (case-insensitive dedupe, no-op on duplicates), remove, clear, list with advisory missing flags (`ListWithFlags` for the delete chain); protected paths rejected with a reason and never queued (Brief §6); risk + source scanId travel with the entry at add time; corrupt/partial JSON rows are dropped instead of poisoning the queue
- `ExplorerService.cs` — arbitrary-path listing over `IFileSystem`: one non-recursive enumeration + direct-child quick stats, locked child folders probed one read deep → `accessDenied` stub rows, reparse rows flagged, aborts on client disconnect
- `TreeService.cs` — lazy one-level children of a session's tree, size-desc + ordinal tie-break, absolute-path lookup against the scan root (decision 52); child rows carry a protected flag
- `ResultsService.cs` — slice-22 results queries over a retained tree: stats (totals + extension-category distribution + top extensions), largest top-N (Core `LargestQuery`, cap 1000), bounded filter rows (Core `NodeFilter` semantics + maxSize/after/before); slice 31 suggestion summaries (no item arrays), grouped rows (Core `SuggestionGrouper`, paging, filters, folder-subtree pass-through) and add-suggestion file resolution; result/suggestion rows carry protected flags

### Ballast.Desktop
- `Program.cs` — `Entry.Main`: parses args (DesktopOptions), dispatches window / `--web` / `--smoke-scan`; window mode runs the server in the background and a Photino window on the main thread (MinSize 560×400)
- `DesktopOptions.cs` — arg parsing (default window, `--web`, `--smoke-scan <dir>`, usage errors)
- `UiAssets.cs` — resolves the embedded React bundle (`EmbeddedFileProvider` over `web/dist` resources) or null when not embedded
- `WindowIcon.cs` — slice 28: extracts the embedded `ballast-icon.ico` to temp for Photino `SetIconFile`
- `SmokeScan.cs` — headless smoke: boots the host, verifies the served UI + confirm token, scans a directory through the API, exits 0 on completion

### web/
- `src/App.tsx` — cutover shell: sidebar + main view (explorer/results/queue) + bottom bar; one SSE stream for the active scan; history reopen-or-rescan matching against /api/sessions; owns the live queue badge count
- `src/tokens.css` — design tokens (decisions 58/66): light + dark palettes (surfaces, elevation, threshold/risk/category colors), spacing, type scale, radii, motion; no theme API
- `src/Sidebar.tsx` — persistent sidebar: brand mark + title, drives with threshold bars, quick targets, recents, history rows, sidebar-footer theme toggle (localStorage, no-flash inline script in `index.html`) + queue entry with live count badge; icon rail below ~720px
- `src/ExplorerView.tsx` — breadcrumb + quick stats + windowed rows (folders first, name-sorted); locked stub rows with expandable note, reparse glyph; stale-fetch abort on navigation
- `src/BottomBar.tsx` — [Scan this folder]↔[Cancel] + inline progress (determinate % for drive roots only — decision 45; visible accent fill since slice 35), counters, skipped badge
- `src/ResultsView.tsx` — post-scan results: summary + working tab strip (Tree / Stats / Filters / Suggestions), tab state client-side
- `src/StatsTab.tsx` — totals row, extension-category bars with category color dots, windowed largest top-N selector (25–1000, files/folders) with resizable columns + path cells and per-row [+] / risk badge (slices 23, 31, 35)
- `src/FiltersTab.tsx` — extension chips (from stats topExtensions), size range (MB), modified range (dates) → windowed bounded result rows with resizable columns + path cells and per-row [+] / risk badge (slices 23, 31, 35)
- `src/SuggestionsTab.tsx` — slice 31 rework: three risk columns (side by side ≥1100px, stacked below); per-rule cards with folder grouping (10 + "… show more" paging), flat files view, per-column Folders/Files view + size filter (Matched files / Folder total scope), per-row checkboxes and [Add checked] over the folder-group route (unchecked by default, decision 12; lock on protected rows); windowed lists; slice 35 resizable grid columns + path cells
- `src/useWindowedRows.ts` — shared scroll-windowing hook (fixed or variable row heights) used by Tree, Explorer, Stats, Filters, Suggestions and Queue lists (decision 75)
- `src/useResizableColumns.tsx` — slice 35 shared resizable-column hook (CSS-grid track string, pointer drag/keyboard/double-click reset, per-table `localStorage` persistence; hidden/defaults below 800px)
- `src/PathCell.tsx` — slice 35 middle-ellipsis path cell (directory part truncates with leading ellipsis, name never shortened; `splitPath` helper)
- `src/QueueView.tsx` — queue page: windowed cross-scan entries with resizable columns + middle-ellipsis path/size/risk badge/source scan/missing badge, per-item [Delete] and [Delete all…] behind the server-dry-run confirmation dialog (prominent item count, risk-summary totals, permanent gate with checkbox, missing report), dry-run review panel, deletion/undo results above the table (counts collapsed, failures listed, [Undo last batch] + restart hint, slice 35), [Open log]; per-item [Remove], [Clear all] (slices 23, 30, 31, 35)
- `src/QueueBits.tsx` — shared queue UI: RiskBadge, ProtectedLock (lock glyph for protected rows), AddToQueueButton (flash feedback + badge refresh), toQueueItem helper (manual rows queue as review risk)
- `src/TreeView.tsx` — lazy expand via /api/tree/children, breadcrumb navigation, scroll windowing (re-scoped to a results-tab body), resizable grid columns + path cells (slice 35); per-row [+] / risk badge (slice 23)
- `src/icons.tsx` — inline SVG icons (no icon package)
- `src/ContextMenu.tsx` — slice 32 shared row context menu (right-click / Menu key / Shift+F10 / row ⋯), reveal + copy-path items, keyboard navigable
- `src/Toast.tsx` — slice 32 inline toast host for reveal/copy feedback
- `src/api.ts` — typed fetch helpers + DTO interfaces + formatters (incl. explorer/sessions clients; slice-24 destructive calls send the `X-Ballast-Confirm` header from the injected token + `confirmed=true`; slice 33 on `400 confirmation required` re-fetches `/` with no-store, refreshes `window.__ballastConfirm` and retries the same confirmed payload once)
- `src/index.css` — plain CSS shell layout + component styling (imports tokens.css; no component library); modernized states/transitions + narrow-window (560×400) rules (slice 29)
- `index.html` — Vite entry; favicon links (svg + ico + apple-touch-icon); inline pre-paint theme script reads `localStorage['ballast-theme']`

## Tests

- `tests/Ballast.Core.Tests` → covers Ballast.Core; `FakeFileSystem.cs` is the in-memory FS helper; `CleanupQueueBuilderTests`/`TrashQuotaEvaluatorTests`/`ActionLogTests` (+ `CleanupExecutorTests` in `ActionLogTests.cs`) cover the cleanup chain; `SquarifiedLayoutTests`/`TreemapBuilderTests`/`ExtensionCategoryTests` cover the treemap layout; `TreemapPerfTests` is the 200k-node timing guard; `SuggestionGrouperTests` covers slice-31 grouping (`(scan root)` bucket, both filter scopes, paging, files view + highest-risk merge, files-under-folder); `ScannerTests`/`ActionLogTests` include slice-30 long/quirk/reserved-name and JSON-null-line edges
- `tests/Ballast.WebApi.Tests` → covers the WebApi service layer (`TargetsServiceTests`, `ScanHostTests`, `TreeServiceTests`, `HistoryStoreTests`, `ExplorerServiceTests`, `ResultsServiceTests`, `QueueServiceTests` with the `FakeFs` in-memory filesystem, plus slice-24 `QueueCleanupServiceTests` — the queue-flow coverage ported from the retired App.Tests (review breakdown, permanent gate, protected re-check, undo, log contract, missing/staleness) on `FakePlatform.cs` — and `ConfirmGuardTests`: hosted guard tests over `Microsoft.AspNetCore.Mvc.Testing` (unguarded/unconfirmed/wrong-token → 400, no-CORS preflight, token embedded in served HTML), `ShellApiTests`: slice-32 hosted reveal route (204/404/400/502, text/plain + form rejected 415, no CORS, fake platform records the call, no confirm header needed), slice-30 `HostedBallast` rig + `EndToEndFlowTests` (hosted scan→results→suggestions→queue→dry-run→trash→undo→permanent→log), `ScanLifecycleHostedTests` (cancel/rescan, 409, SSE disconnect streaming, retention eviction under queries), `PathEdgeCaseTests` (unicode/long/quirk/reserved paths + explorer edge API), `ConfirmGuardRegressionTests` (all destructive routes matrix), `ServedUiGuardTests` (slice 33 served-page token authorizes a guarded delete, HTML is no-store without ETag/Last-Modified, old-boot token 400, API routes not no-store)): targets assembly incl. history rows, session lifecycle (start/409/cancel/complete/404) + 3-tree retention eviction + finished hook + finished-session listing (newest-first, hasTree), history persistence round trip + 100-cap + corrupt-file tolerance, children sorting + path lookup + per-session scoping + reparse flags, explorer listing + quick stats + access-denied stubs + disconnect abort, results queries (stats totals/distribution, largest ordering + 1000-cap + clamp, filter parity with `NodeFilter` incl. unknown-modified and truncation, suggestions grouping/risk/protected drop), slice-31 `SuggestionApiTests` (summary payload has no item arrays, grouped rows/paging/filter scopes, folder-subtree pass-through, add-suggestion files-only/risk/filter, dedupe + protected re-check, 404/400s), queue add/dedupe + protected rejection + missing flags + remove/clear + persistence round trip + corrupt-tolerant load, safe-delete chain + confirm guard + undo-after-restart
- `tests/Ballast.IntegrationTests` → real-drive, read-only; skipped unless `BALLAST_TEST_REALPATH` is set; `TrashRoundTripTests.cs` (platform-level round trip, executor-level queue round trip with undo, and a nonexistent-path real-error test — all destructive-safe on self-created temp dirs) is a separate opt-in gated on `BALLAST_TEST_TRASH`

## Build/config files

- `Ballast.slnx` — solution (SDK-style .slnx)
- `Directory.Build.props` — shared TFM (net10.0), nullable, warnings-as-errors
- `Directory.Packages.props` — central NuGet version management
- `global.json` — SDK 10.0.404 pin
- `.gitattributes` — LF line-ending policy
- `.editorconfig` — code style
- `.github/workflows/ci.yml` — CI (web UI build via setup-node, then dotnet build + test, then desktop publish + published-exe smoke scan)
- `.github/workflows/release.yml` — slice 28 release workflow: validates + extracts the `CHANGELOG.md` section for the tag (fails when missing), builds the web UI, publishes + smoke-tests win-x64 (`Ballast_win-x64.zip`), compile-only publishes linux-x64/osx-arm64/osx-x64 zips, creates the GitHub release with that section as body (prerelease tags → draft only)

## Docs index

- `docs/PROJECT_BRIEF.md` — vision, principles, safety rules (§6 non-negotiable)
- `docs/decisions.md` — settled decision policy table (do not relitigate)
- `docs/decisions-archive.md` — full decision reasoning (read only when disputed)
- `docs/architecture.md` — how the system works (behavior/design)
- `docs/suggestion-engine.md` — rule/suggestion engine design
- `docs/ui-design.md` — UI design
- `docs/scope.md` — MVP scope
- `docs/qa-checklist.md` — numbered release-gate manual QA checklist (owner walkthrough: build/publish, hosts, sidebar, explorer, scan, results, suggestions, context menu, queue/delete/undo, history, errors, responsive, themes, safety invariants) + "Walkthrough log" (owner notes triaged to slices; items tagged `Re-walk after slice NN`)
- `docs/slices/33-qa-fix-round.md`, `34-scan-responsiveness.md`, `35-queue-path-columns.md` — pre-release fix slices from the first QA walkthrough (decisions 79–82)
- `docs/backlog.md` — parked ideas
- `docs/brand/` — slice 28 logo assets: `ballast-logo.svg` (hero), `ballast-mark.svg` (small), `ballast-logo-256.png`, `ballast-icon.ico`, draft contact sheets (`logo-drafts*.svg`)
- `CHANGELOG.md` — user-facing release notes (one section per release; release body source)
- `docs/slices/NN-*.md` — one file per implementation slice (work orders + Done notes)
- `docs/harness-switch.md` — Kilo→pi harness switch plan (guardrails spec, implementation notes, trial/cleanup steps)
- `.pi/prompts/plan.md` — pi planner prompt (steady-state planning role)
- `.pi/prompts/slice.md` — pi coder prompt (pointer; rules live in AGENTS.md)
- `.pi/extensions/guardrails.ts` — pi extension: destructive-command gate (outside repo/temp), `%LOCALAPPDATA%\Ballast` + secrets protection, `/plan-mode`
- `scripts/changelog-section.mjs` — extracts a `CHANGELOG.md` release section by tag (prerelease falls back to base version; exit 1 when missing); check: `node scripts/changelog-section.test.mjs`
- `scripts/guardrails.test.mjs` — checklist for the guardrails extension (`node scripts/guardrails.test.mjs`)
- `Ballast.Desktop.csproj` — Sdk.Web host; conditional `web/dist` embedding (Node-free builds stay clean); PublishSingleFile + SelfContained(RID-gated) + IncludeNativeLibrariesForSelfExtract
- `docs/repo-map.md` — this file

## Current state

- Done: slices 00–10, 13–15, 19–35, 28 (v0.2.0 release slice: logo/brand, README, CHANGELOG, tag-triggered release workflow; QA gate checklist signed off on `4d1ffcf`, O4 skipped).
- Next: slice 11 (MFT fast scan, resliced React-era) is parked as the first post-release candidate; remaining near-term candidates in `docs/scope.md` / `docs/backlog.md`.
- Per-slice delivery details live in the slice files' Done notes — not here. Commands live in `AGENTS.md` — not here.
