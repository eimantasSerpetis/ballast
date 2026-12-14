# Decisions

Policy table — one line per decision. Reasoning, alternatives and full history live in `docs/decisions-archive.md`; read it only when a decision is disputed or the line below is unclear. Do not relitigate settled decisions; append new decisions at the bottom.

Note: two 2026-12-10 decisions were originally misnumbered as duplicate 24/25; they are now 53/54.

| # | Date | Decision |
|---|------|----------|
| 1 | 2026-12-10 | Public release, free, open source (MIT) |
| 2 | 2026-12-10 | Windows 10+ primary; Linux/macOS compile + best-effort only (no owner testing) |
| 3 | 2026-12-10 | MVP = full core loop (scan → size tree → largest → suggestions → review/delete queue → undo); treemap + basic filters are the last MVP items |
| 4 | 2026-12-10 | Treemap only (WinDirStat-style) |
| 5 | 2026-12-10 | External drives supported in MVP; network drives and cloud-synced placeholder folders (OneDrive etc.) out of MVP |
| 6 | 2026-12-10 | .NET 10 (LTS) + Avalonia 12.2 |
| 7 | 2026-12-10 | Scanner: parallel worker pool over directory batches, bounded concurrency (~CPU count); reparse points recorded, never followed. NTFS MFT fast scan IS scheduled as a later slice (owner amendment) |
| 8 | 2026-12-10 | Packaging: self-contained single-file per RID; trimming only if a launch smoke test passes (fallback: untrimmed — exercised, see 44) |
| 9 | 2026-12-10 | Testing: xUnit + in-memory fake FS in Core; opt-in real-drive read-only integration tests (env-gated, never destructive); CLI bench harness for scan speed (local guidance numbers, not CI gates) |
| 10 | 2026-12-10 | CI: GitHub Actions; build + test on windows-latest every push; publish win-x64 single-file artifact on tag |
| 11 | 2026-12-10 | Rules: JSON files shipped as embedded resources, one per category, schema-versioned; custom user rules post-MVP |
| 12 | 2026-12-10 | Cleanup queue: ALL suggestions unchecked by default; "Select all safe" checks only risk=safe items; risky items show inline warnings |
| 13 | 2026-12-10 | App data (action log JSONL, settings JSON) in `%LOCALAPPDATA%\Ballast` |
| 14 | 2026-12-10 | Undo in MVP, limited and honest: best-effort per-entry trash restore; Recycle-Bin-quota pre-check flags oversized items as "permanent delete" requiring separate confirmation; permanent log entries shown as non-restorable |
| 15 | 2026-12-10 | UI: single main window — target-selection screen → scan-progress screen → tabs (Tree / Treemap / Largest / Suggestions / Queue) |
| 16 | 2026-12-10 | Treemap: click zooms into folder, breadcrumb back-up, hover tooltip, right-click menu |
| 17 | 2026-12-10 | Theme: Fluent 2, follows system, user override in settings |
| 18 | 2026-12-10 | Scan progress: honest counters + rough "~" ETA, no fake percentage (determinate % for full-volume scans added by 45) |
| 19 | 2026-12-10 | MVP a11y: standard Fluent (keyboard nav, labeled controls, theme contrast); tree tab is the text-equivalent of the treemap; no exhaustive audit |
| 20 | 2026-12-10 | Slice 0: repo bootstrap & agent tooling before the skeleton slice |
| 21 | 2026-12-10 | Slice order: value before polish, risky slices isolated and staffed with high effort (UI-rework reordering superseded by 50) |
| 22 | 2026-12-10 | Planner authors the coder-agent config directly (it is a markdown config doc, not code) |
| 23 | 2026-12-10 | Coder agent pinned to `openrouter/GLM-5.3-Flash`; destructive commands allowed inside the repo (git-recoverable), forbidden outside it except self-created temp test dirs |
| 24 | 2026-12-10 | Commit + push at the end of every slice (message `Slice NN: <name>`, direct to `origin/main`) |
| 25 | 2026-12-10 | Coder watches the CI run after pushing; on failure: fix, push, max 2 attempts then report; slice not done while CI is red |
| 26 | 2026-12-10 | Line endings: `.gitattributes` `* text=auto eol=lf`; repo text is LF |
| 27 | 2026-12-10 | Scanner aggregates sizes via post-order completion propagation; reparse points become zero-size flagged nodes; CLI `scan` prints a depth-limited tree (`--depth`, default 3, `--all`) |
| 28 | 2026-12-10 | Scan ETA = rough branching-process extrapolation, "~"-labeled, suppressed when meaningless (s ≥ 0.95 or estimate > 1 day) |
| 29 | 2026-12-10 | App shell: `IPlatformServices`/`DriveModel` defined in Core; hand-rolled MVVM base classes (no toolkit package); shared `DisplayFormat` in Core |
| 30 | 2026-12-10 | Tree tab = flat virtualized `ListBox` with indent column (not Avalonia `TreeView`); lazy size-desc child sorting; drill-down + breadcrumb |
| 31 | 2026-12-10 | One shared `FilterParser` syntax (`size>=100MB`, `ext=mp4`, `age>=30d`) for CLI + App; age vs injectable as-of instant; Largest-tab locate = double-click/Enter |
| 32 | 2026-12-11 | Rule schema v1 adds `target` (files\|folders) and `excludeExtensions` (prevents rule double-counting); explanation templates substitute `{count}`/`{size}` |
| 33 | 2026-12-11 | Protected = protected roots + path-segment ancestors only (descendants NOT auto-protected); `IProtectedPathSource` in Core; RuleEngine drops protected items at generation time, not overridable |
| 34 | 2026-12-11 | `docs/repo-map.md` = hand-maintained structure index; agents orient via it (no glob/walk); kept current via the AGENTS.md Definition-of-done step; no generator script |
| 35 | 2026-12-11 | Trash-quota approximation: per-volume BitBucket registry `MaxCapacity` (10%-of-volume fallback) + `SHQueryRecycleBinW` usage; when undeterminable, quota is `null` and items stay in the normal trash section — never silently permanent |
| 36 | 2026-12-11 | Restore parses the bin's `$I`/`$R` metadata directly with strict validation — anything not fully parseable is refused, never guessed; no silent overwrite on collisions |
| 37 | 2026-12-11 | Trash moves via `IFileOperation` COM interop on a dedicated STA thread; per-item bin destinations; permanent delete gated by an explicit confirm boolean — a failed trash move never falls back to permanent |
| 38 | 2026-12-11 | Action log also records restores (`method: "restore"`) and every blocked/failed attempt; `IsRestorable` = success + trash + non-empty destination |
| 39 | 2026-12-11 | CLI `ballast clean <report.json>` is `--dry-run` only; a real (non-dry-run) CLI delete is refused with an explanatory message |
| 40 | 2026-12-11 | `CleanupQueueBuilder.Build` materializes its input once (lazy re-enumeration caused silent queue loss); Suggestions → queue hand-off fires before unchecking; a throwing handler keeps the selection and shows the error |
| 41 | 2026-12-11 | Slice-08 delete failures were three hallucinated COM GUIDs in `TrashInterop.cs`; fixed in slice 14 with SDK-verified GUIDs, real HRESULT capture, success-severity (not zero) check |
| 42 | 2026-12-11 | Slice 14 also fixed the never-exercised restore layer (`$`-prefix handling, v2 null terminator, `$R` directory entries); the CI-gated real trash round trip is the guard that keeps it honest |
| 43 | 2026-12-11 | Treemap navigation shares the Tree tab's breadcrumb via a `MainViewModel` relay — one navigation state, idempotent sync |
| 44 | 2026-12-11 | Trimming stays off (publish-time trim-analysis errors); ships untrimmed self-contained single-file exes; release smoke test via hidden `--smoke-scan <dir>` arg |
| 45 | 2026-12-11 | Full-volume scans show a real determinate % (bytes ÷ volume used-space, capped at 99 until done) — supersedes the "no percentage" half of 18; folder scans stay indeterminate |
| 46 | 2026-12-11 | New scan from the main window = two-click sidebar flow; queue survives every rescan/re-target; confirmation dialog only when the queue holds pending entries |
| 47 | 2026-12-11 | Home quick targets: known folders (Downloads/Documents/Desktop/profile, rendered only if they exist) + up to 5 persisted recent scan targets |
| 48 | 2026-12-11 | Visual: keep Fluent 2 + system theme; color spent on data (usage thresholds green/amber/red, risk badges, category colors); inline vector PathIcons, no icon package |
| 49 | 2026-12-11 | Responsive shell: 560×400 min; below ~800px width → slim sidebar strip, breadcrumb dropdown, scrollable tab strip, wrapping header |
| 50 | 2026-12-11 | Slice order: UI rework 15 (flow/responsive) → 16 (visual polish) → 17 (owner verification gate) → 18 (release v0.2.0) → then 11 (MFT) |
| 51 | 2026-12-13 | UI pivot evaluation: React+TS may replace the presentation layer only, over a loopback read-only `Ballast.WebApi` — the .NET engine and tested safety chain stay; slice 19 = timeboxed prototype that decides GO (re-slice React cutover, webview shell + permanent browser mode) / NO-GO (frozen Avalonia slices 16–18); prototype efficiency rules: thin hand-written DTOs, no codegen, no component/state libraries |
| 52 | 2026-12-13 | WebApi tree endpoint serves children by absolute path (case-insensitive root strip); recents persist across host restarts via the shared SettingsStore |
| 53 | 2026-12-10 | Tooling baseline: dotnet SDK 10.0.404, git 2.47.1, gh 2.106.1; Avalonia 12.2 templates default to net11.0, so every csproj must set net10.0 explicitly (originally misnumbered as a second 24) |
| 54 | 2026-12-10 | Solution file is `Ballast.slnx`; Avalonia app uses the 12.2 template shape (Fluent2 theme, `AvaloniaUI.DiagnosticsSupport`) (originally misnumbered as a second 25) |
| 55 | 2026-12-14 | Docs restructure for token leanness (extends 34): `decisions.md` compacted to a one-line policy table with full reasoning moved to `decisions-archive.md` (not read by default); duplicate decision numbers fixed as 53/54; `PROJECT_BRIEF.md` cut to vision + principles + §6 safety rules (§6 verbatim, section number preserved); `repo-map.md` is a pure structure index (Commands removed — single source is AGENTS.md; Current-state narrative cut to two lines); AGENTS.md project layout replaced by a repo-map pointer + gains the web-prototype commands. Cuts per-session agent orientation ~45%. Safety rules untouched |
| 56 | 2026-12-14 | Harness switch Kilo Code → pi (plan in `docs/harness-switch.md`): roles collapse to AGENTS.md (rulebook) + `.pi/prompts/slice.md` (coder) + `.pi/prompts/plan.md` (planner); enforcement via a guardrails extension (pi has no permission system — destructive-command gate outside repo/temp, `%LOCALAPPDATA%\Ballast` write protection); MCP servers and `ballast-dev`/`microsoft-*` skills dropped (lean start); `.kilo/` deleted only after one slice lands green in pi. Ballast-dev skill was 100% redundant with AGENTS.md |
| 57 | 2026-12-14 | UI pivot verdict: **GO** (owner, after the slice-19 browser walkthrough). React cutover slices 20–28 replace the frozen Avalonia slices 16–18 (cancelled, tombstoned in place); `Ballast.App` is removed in slice 25 **after** delete/queue-flow coverage is ported to WebApi service tests (slice 24); decision 50's ordering intent preserved — MFT (slice 11) still follows the v0.2.0 release, which is now the React release (slice 28) | NO-GO path (build frozen 16–18) | Slice 19 evidence: owner-reported better look/feel and easy implementation; ~2.5–3h and ~0.8–1.0M tokens for the full Home→scan→tree loop vs. Avalonia slices 04/05/15 agent friction |
| 58 | 2026-12-14 | Cutover UI direction (owner-driven; supersedes decision 46's two-click drive flow): persistent sidebar (drives with threshold bars, quick targets, recents, scan history, queue entry with badge) + custom simplified explorer as main view (breadcrumb, non-recursive quick stats, locked/reparse rows) + bottom bar ([Scan this folder]↔[Cancel] + inline progress; browsing stays enabled while scanning; one active scan, 409). Results tabs: Tree / Stats (top-N selector, server-side, cap 1000) / Filters / Suggestions. Cross-scan deletion queue via sidebar with **both** per-item delete and delete-all behind a risk-summary confirmation (owner choice); queue dedupes by path and re-verifies existence at delete time; risk level + protected flag on every queueable row (Brief §6). Destructive API requests require a session confirm header (loopback-only, no CORS — Brief §6 transport). Plain-CSS fluent-style tokens, one theme now (dark mode cheap later). Treemap + AI deferred. Scan history persists metadata to disk now; full-tree persistence gated on measured size (slice 26) | Component/UI libraries; Avalonia UI; unmeasured full-tree persistence | Owner's explicit workflow; tested engine + safety chain reused unchanged under a thin API |
| 59 | 2026-12-14 | Harness switch final (extends 56): pi trial passed — slices 20 and 21 landed green in pi incl. CI — so `.kilo/` is deleted (step 4 of `docs/harness-switch.md`) and pi is the only supported harness |
| 60 | 2026-12-15 | Slice-23 queue risk: manually picked rows (Stats top-N, Filters results, Tree) queue as **review** risk — there is no rule behind them, so no safe/risky label is honest; suggestion items carry their rule's risk (decision 12's safe-only auto-select therefore only applies to suggestions). Protected flag is computed server-side on every queueable row (rows in stats/largest/filter/suggestions/tree all carry `isProtected`); the queue service also re-rejects protected paths at add time — brief §6 enforced in both layers |
