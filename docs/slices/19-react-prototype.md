# Slice 19: React UI prototype — browser-mode scan walkthrough
Effort: medium (new stack for the coding agent, but a thin read-only surface over the existing engine; no destructive logic, all scan/queue safety code stays in Core)

## Goal
Answer the UI-pivot question (decision 51) with evidence: build the core UI loop — Home (drive cards, quick targets, recents) → scan with live progress → lazy-loading tree — as a React + TypeScript web app served from a loopback-only API over the existing .NET engine, then compare agent output quality, time and token spend against the equivalent Avalonia slices (04/05/15) before committing to the cutover.

## Depends on
Slices 00–15 (engine as-is). Runs **before** slice 16, which is FROZEN until this slice's verdict is recorded (decision 51).

## Scope (in)
- `web/` — React + TypeScript + Vite app (official `react-ts` template, strict TS; no component/state/UI library — plain CSS; template deps only). `.gitignore` gets `web/node_modules/` and `web/dist/`.
- `Ballast.WebApi/` — new ASP.NET Core minimal-API project (added to `Ballast.slnx`) referencing `Ballast.Core` + `Ballast.Platform` only (NOT Ballast.App — no viewmodels in the API). Kestrel bound to 127.0.0.1 only (fixed default port, e.g. 5155). Serves the built `web/dist` from disk at runtime; `dotnet build` must not invoke npm. On start it prints the URL (browser mode, decision 51 — auto-opening the browser is cutover polish).
- Endpoints (thin, hand-written DTOs — decision 51 efficiency note; no codegen):
  - `GET /api/targets` — drives (usage numbers + threshold level), quick targets (`IPlatformServices.GetQuickTargets`), recents (`SettingsStore`; started scans persist recents like slice 15)
  - `POST /api/scan {path}` — starts a scan via the existing `Scanner` (409 while one is running); records the recent target
  - `GET /api/scan/progress` — SSE stream of the existing `ScanProgress` counters (files, bytes, elapsed, rate, ETA, current dir) + terminal summary event
  - `POST /api/scan/cancel`
  - `GET /api/tree/children?path=...` — one folder level of the in-memory `SizeNode` tree, children size-sorted (desc, ordinal name tie-break), served lazily (the browser never receives the whole tree)
- UI screens (mirror `docs/ui-design.md` semantics, web layout): drive cards with threshold-colored usage bars (green <70% / amber 70–90% / red ≥90%), quick-target chips + recents as chips, progress view (honest counters; indeterminate bar), tree view (windowed/virtualized rendering, expand loads children via API, breadcrumb navigation).
- `tests/Ballast.WebApi.Tests/` — new small xUnit project for the API service layer (fake-filesystem scan, children sorting, scan lifecycle: double-start 409, cancel; recents persistence round trip). HTTP layer stays thin mapping.
- CI (`ci.yml`): add a web build step (`actions/setup-node`, then `npm ci && npm run build` in `web/`); existing `dotnet build`/`dotnet test` must stay green and Node-free.

## Out of scope
Any destructive endpoint — no queue, suggestions, delete, undo, settings write beyond recents (the API is read-only by construction). Treemap, largest/filters. Webview shell (Photino/WebView2), Electron, auto-opening the browser, theming, component libraries, API schema tooling/codegen. Touching `Ballast.App` (the Avalonia app keeps working and building). Slice 16 content.

## Tasks (ordered, concrete)
1. Scaffold `web/` (Vite `react-ts` template, strict) and `Ballast.WebApi` (minimal API, loopback-only Kestrel, static files from `web/dist`); add both + the test project to `Ballast.slnx`; update `.gitignore`.
2. `GET /api/targets` + Home screen (cards with usage bars, chips, [Scan] action).
3. Scan lifecycle endpoints + SSE progress + progress view; recents recorded + persisted on scan start.
4. `GET /api/tree/children` + lazy tree with breadcrumb.
5. Service-layer unit tests (`tests/Ballast.WebApi.Tests`, fake filesystem).
6. CI: web build step; verify `dotnet build`/`dotnet test` green without Node.
7. Update `docs/repo-map.md`; fill Done notes including **measured agent time/token spend** for the owner's GO/NO-GO comparison; commit `Slice 19: React UI prototype`, push, watch CI.

## Acceptance criteria (testable)
- `cd web; npm install; npm run build` then `dotnet run --project Ballast.WebApi` prints `http://127.0.0.1:<port>` and serves the app.
- Browser walkthrough: drive cards render with colored usage bars; a quick-target chip or [Scan] starts a scan; progress counters tick live; cancel works and returns to Home; the tree expands folders lazily via the API; breadcrumb navigation works; restarting the host shows persisted recents.
- Grep-verifiable: no API route mutates or deletes anything; Kestrel binds 127.0.0.1 only.
- CI green including the web build step; `dotnet build` needs no Node.
- Done notes record time/token spend; owner records the GO/NO-GO verdict as a follow-up entry in `docs/decisions.md`.

## Tests required
Service layer: scan lifecycle (start/409/cancel/complete), tree-children sorting + missing-path behavior, targets assembly (drives + quick targets + recents), recents persistence round trip. No UI unit tests — the manual walkthrough is the UI test (prototype only).

## How to run / test it (exact commands)
```powershell
cd web; npm install; npm run build; cd ..
dotnet run --project Ballast.WebApi    # prints http://127.0.0.1:5155 — open in a browser
dotnet test
```

## Risks / notes
- **Timebox**: this slice exists to measure, not to ship — if it drags past one session, record honestly and let the owner judge anyway (decision 51).
- SSE through the Vite dev proxy needs config; the runnable artifact uses the Kestrel-served build, dev proxy is dev convenience only.
- Windows paths over JSON/URLs: encode; paths travel as plain strings, case-insensitive where compared.
- 200k-node scans: lazy per-folder loading keeps responses small; if latency shows, paging is a cutover item (park it).
- The children-sort comparator duplicates the tree tab's logic — acceptable duplication for the prototype; a GO cutover consolidates (park in backlog if it stings).
- When the cutover adds destructive endpoints, they need a loopback guard (per-request token/confirmation) so any local process can't silently drive deletes — Brief §6 transport safety, not this slice.
- New-dependency policy: decision 51 supersedes "no new packages" for the web stack — NuGet stays clean (ASP.NET Core is a framework reference, not a package); npm deps = the official Vite template set only.
- Photino.NET facts are unverified (Context7 has no Photino.NET doc set) — the cutover slice must verify before use; raw WebView2 is the documented fallback.

## Done notes
- Changed: new `web/` React+TS+Vite app (official react-ts template deps only, plain CSS): `src/api.ts` typed fetch helpers, `src/App.tsx` home→progress→tree state machine, `src/HomeView.tsx` (drive cards with ok/warn/full usage bars, quick-target/recents chips, [Scan]), `src/ProgressView.tsx` (EventSource SSE on /api/scan/progress, honest counters, indeterminate bar / determinate % for drive roots, cancel; closed on "done"), `src/TreeView.tsx` (lazy one-level expand, breadcrumb, simple scroll windowing). New `Ballast.WebApi` (Dtos.cs, TargetsService.cs, ScanHost.cs, TreeService.cs, Program.cs: Kestrel 127.0.0.1:5155 only, serves web/dist, prints URL) + `tests/Ballast.WebApi.Tests` (13 tests) added to `Ballast.slnx`. CI gained setup-node + `npm ci && npm run build` (working-directory: web); dotnet steps stay Node-free. `.gitignore` + `web/node_modules/`, `web/dist/`. `docs/repo-map.md` updated.
- Deviations from slice: none in scope. Two fixes made beyond the listed test-data corrections: TreeService.FindNode could not resolve absolute paths containing the scan root (children DTOs carry absolute paths, so the browser expansion required it) — now resolves case-insensitively against the root (recorded as decision 52); UseDefaultFiles needed an explicit FileProvider because wwwroot does not exist (root URL otherwise 404).
- Run it: `cd web; npm install; npm run build; cd ..; dotnet run --project Ballast.WebApi` → http://127.0.0.1:5155. Verified via HTTP walk: / serves the app, /api/targets returns drives+quick targets+recents, POST /api/scan 202 (409 while running, covered by ScanHostTests), SSE "progress" ticks live and terminal "done" arrives, cancel → done event status "cancelled" (UI routes to Home), /api/tree/children lazy loads with 404 on unknown paths, recents persist across host restart. Full suite: `dotnet test` green (168 Core, 108 App, 13 WebApi, 4+6 skipped Integration); `dotnet build` 0 warnings, Node-free.
- Known issues / shortcuts: the SSE progress snapshot emitted right at completion shows elapsedSeconds 0 (stopwatch already reset) — harmless because the terminal "done" event carries the real duration; GetSnapshot timestamps could be frozen at transition in the cutover. GUI-less session: the visual walkthrough was verified over HTTP (endpoints + served bundle); the owner should do the final browser click-through. Token spend is an estimate — exact counter not exposed to the agent.
- Known measurements — agent time/token spend (decision 51 GO/NO-GO): session 1 (2026-12-13 ~13:03Z–~15:30Z, ~2–2.5h): scaffold + API + services + tests + web UI coding, ~0.6–0.8M tokens estimated. Session 2 (~17:30Z–17:45Z, ~15 min): 3 test fixes + FindNode absolute-path fix + UI finishing + docs/CI, ~0.2M tokens estimated. Total ≈ 2.5–3h and ≈ 0.8–1.0M tokens for the whole slice — compare against Avalonia slices 04/05/15 before recording the verdict.
- Impacts later slices: read-only API contract settled (`/api/targets`, `/api/scan`, `/api/scan/progress` SSE "progress"/"done", `/api/tree/children?path=`, all hand-written DTOs in Dtos.cs) — a GO cutover reuses these and adds destructive endpoints behind a loopback confirmation guard (Brief §6). TreeService children sort duplicates the App tree-tab comparator (park for consolidation). The web UI is served from `web/dist`; `dotnet build` must never invoke npm.
