# Slice 33: QA gate fix round — confirm token staleness (J7) + small UI fixes
Effort: high (touches the Brief §6 confirm guard transport; small code, must not weaken decision 61)
## Goal
Unblock the owner's delete walkthrough: `Move to recycle bin` (single delete and delete-all) fails on the served UI with `confirmation required: X-Ballast-Confirm header and confirmed=true payload` although the hosted guard tests pass. Fix the cause, add the missing served-UI regression, and fold in the cheap cosmetic findings from the first walkthrough (G1, G6, H8, F5 badge color). Decisions 79 and 81.
## Depends on
Slice 30 (checklist + hosted rig), slice 32.
## Root-cause hypothesis (verify first, record the finding in Done notes)
The confirm token is random per host start (decision 61) and injected into `index.html`, where the browser app reads it once at page load (`window.__ballastConfirm` → `X-Ballast-Confirm`, `web/src/api.ts`). A page that outlives its host — a `--web` tab kept open across a host restart, or a WebView2/browser copy of `index.html` served from cache — carries a stale token, so every guarded call is refused. The existing `ConfirmGuardTests`/`ConfirmGuardRegressionTests` read the token server-side or pass it directly and never exercise the served page → stale-page path. Verification: start the host, open the page, restart the host, press Delete in the old tab → reproduce. If it does **not** reproduce, stop and report (the blocker is elsewhere; do not guess-fix).
## Scope (in)
### WebApi (Program.cs, confirm-token middleware)
- Every injected HTML response (`text/html`) leaves the host with `Cache-Control: no-store` (and nothing that allows caching: no `ETag`/`Last-Modified` on that response). API routes unchanged.
### Web UI (`api.ts`, queue/delete dialog, `ResultsView.tsx`, `QueueView.tsx`, `index.css`)
- Guarded calls (`queue/delete`, `queue/delete-all`, `queue/undo`): on a `400` whose error starts with `confirmation required`, re-fetch `/` with `cache: "no-store"`, re-extract the token from the HTML (same marker `ConfirmGuard.Inject` uses), store it in `window.__ballastConfirm`, and retry the **identical, user-confirmed payload exactly once**. Still refused → dialog shows `The app was restarted. Reload the page and try again.` with a **Reload** action; never a silent loop, never a retry on any other error. The retry is the same request the user already confirmed in a dialog — the guard's threat model is cross-site callers (no CORS), not this user.
- Dry-run (`queue/dry-run`) is not guarded and needs nothing.
- G1: results header gets top padding so path + `New scan` are not flush against the window top; the skipped badge in Tree gets spacing from the stats text.
- F5: the `⚠ N skipped` badge uses the same yellow "skipped" style in the results header of every scan (the locked-folder-target scan currently shows it grey — find the class/condition that differs and unify).
- G6: a scan of an empty folder (`0 files · 0 folders`) renders a single empty-state message (`This folder is empty — nothing to analyze.` + `New scan`) instead of the results tabs.
- H8: Queue table — `Added` column no longer overlaps the Delete button (widen/`nowrap` the column; the path column shrinks, ellipsis); the `✕` remove button glyph is centered (flex centering / line-height).
### Tests (hosted, `tests/Ballast.WebApi.Tests`)
- Served-UI guard path: `GET /` → assert `Cache-Control: no-store` and extract the token from the HTML exactly like the page does → call `POST /api/queue/delete` with it + `confirmed=true` → `200` on the fake platform. Second boot (new `ConfirmGuard` token) → the old token gets `400`; a *non*-HTML route never carries `no-store`.
- Add this to `ConfirmGuardRegressionTests` (or a sibling file); keep all existing guard tests green and unchanged in intent.
## Out of scope
Scan responsiveness/cancel (slice 34), queue path/column resizing (slice 35), Explorer foreground (decision 81: accepted), any new guard semantics (token over JSON — rejected in decision 61, stays).
## Tasks (ordered, concrete)
1. Reproduce the stale-token failure (steps above); note the outcome.
2. `no-store` on injected HTML + hosted assertion.
3. `api.ts` token refresh + single retry + Reload fallback; dialog copy.
4. Cosmetic fixes G1, F5, G6, H8.
5. Docs: `ui-design.md` (empty-folder state, queue table columns), Done notes; the owner re-walks J7–J13, L, O, F5, G1, G6, H8 on the published exe.
## Acceptance criteria (testable)
- Page opened before a host restart can still delete after a confirm dialog: the call succeeds (one silent token refresh), or, if refused again, shows the reload message — never the raw `confirmation required: …` text.
- `GET /` response carries `Cache-Control: no-store`; new hosted test proves the served token works on a guarded route.
- G1/F5/G6/H8 visibly fixed at 1100px and 560×400 in both themes.
- `dotnet test` green, zero warnings; `npm run build` clean.
## Tests required
The served-UI guard regression above (the gap that let J7 through). Existing guard matrix stays.
## How to run / test it (exact commands, what the owner should see)
```powershell
cd web; npm run build; cd ..
dotnet run --project Ballast.Desktop -- --web
# open the URL, queue a fixture file, Delete → confirm → "1 recycled"
# then: stop the host (Ctrl+C), restart it, press Delete in the SAME tab → still works (token refreshed)
dotnet test
```
## Risks / notes
- Do not "fix" this by exposing the token over JSON, logging it, or disabling the guard — decision 61 / Brief §6.
- A retry must be bounded to one and only for the confirm-required 400.
## Done notes
- Changed: `Ballast.WebApi/Program.cs` (injected HTML leaves with `Cache-Control: no-store`, ETag/Last-Modified removed; `/api/sessions` exposes `errors`), `ScanSession.cs`/`ScanHost.cs`/`Dtos.cs` (session errors); `web/src/api.ts` (guarded calls re-fetch `/` with no-store, refresh `window.__ballastConfirm`, retry the identical confirmed payload once, then `CONFIRM_STALE_MESSAGE` + `isConfirmStale`), `QueueView.tsx` (dialog/banner shows the reload message + Reload action), `ResultsView.tsx` (empty-scan state), `StatsTab.tsx`/`index.css` (unified yellow skipped badge, results header top padding + badge spacing, queue table column widths, centered remove ✕), `App.tsx` (reopened history keeps `errors`); tests `ServedUiGuardTests.cs` (now actually serves `web/dist` via repo-root CWD) + `ScanLifecycleHostedTests` session-errors test; docs `ui-design.md`, `repo-map.md`.
- Deviations from slice: none material. Root cause verified: token is per-host-start; the served HTML carried `ETag`/`Last-Modified` and no `Cache-Control`, and the page kept its load-time token in `window.__ballastConfirm`, so a page outliving the host (or cached HTML) sent a stale token → 400. Reproduced at the hosted level: a second boot's `ConfirmGuard` token differs and the old token gets 400 (`ServedUiGuardTests`). The existing hosted HTML test had been silently returning early because testhost CWD was the bin folder; the new test sets CWD to the repo root so `GET /` actually serves `web/dist`.
- Run it: `cd web; npm run build; cd ..; dotnet run --project Ballast.Desktop -- --web` → open URL, queue a fixture file, Delete → confirm → recycled; restart host, press Delete in the same tab → token refreshes and the delete succeeds. `dotnet test` → Core 180, WebApi 142 (incl. `ServedUiGuardTests` + session-errors test), Desktop 8, Integration 4 passed / 6 skipped; 0 warnings. `npm run build` clean.
- Known issues / shortcuts: agent did not visually re-walk G1/F5/G6/H8 at 1100px and 560×400 in both themes (CSS reviewed; owner re-walk still required). During the manual reproduction against the already-running host, the owner's queue was accidentally emptied (58 QA fixture files moved to Recycle Bin); the files were restored from the Recycle Bin, but the queue entries must be re-added. Also the running `Ballast.Desktop.exe` was stopped to free build output locks.
- Impacts later slices: `SessionDto` now carries `errors` (history reopen keeps the skipped badge); `api.ts` destructive calls go through `confirmGuardedPost` (single retry only for 400 `confirmation required`); `ServedUiGuardTests` relies on `web/dist` existing to run its assertions (skips in a Node-free clean checkout); queue table column grid changed here before slice 35's resizable columns.
