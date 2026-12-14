# Slice 21: Web UI shell — sidebar + explorer + bottom bar
Effort: medium (all read-only; layout + state machine over slice-20 endpoints; no destructive logic)
## Goal
The cutover shell per `docs/ui-design.md`: persistent sidebar (drives, quick targets, recents, history, queue entry), custom simplified explorer as the main view, bottom bar with [Scan this folder]/[Cancel] + inline progress. This replaces the prototype's home screen.
## Depends on
Slice 20.
## Scope (in)
- CSS token foundation (`tokens.css`): threshold colors (green/amber/red), risk colors, category colors, spacing, Segoe UI type scale, radii; one theme (decision 58).
- Sidebar: drives with threshold-colored usage bars; quick-target chips (only if they exist); recents chips (max 5); history rows (path, when, totals; click → reopen retained results, rescan prompt for metadata-only entries); bottom-pinned Queue entry with count badge (placeholder "empty queue" page until 23). Collapses to an icon rail below ~720px width.
- Explorer view: breadcrumb; quick-stats header from `/api/explorer/list` (direct files/folders counts + aggregate size); windowed rows (folders first, then files, name-sorted); locked rows disabled with lock glyph + expandable note; reparse glyph; click-to-navigate; stale-response protection (abort/ignore on navigation).
- Bottom bar: [Scan this folder] scans the current location; becomes [Cancel] while running; inline progress (determinate % for drive roots capped at 99 — decision 45; indeterminate otherwise; honest counters, ETA, current dir, skipped badge); browsing stays enabled during a scan; second start attempt shows "already scanning" (409 handling).
- Results placeholder: after a scan, content area switches to a tab strip — Tree tab active (existing lazy TreeView re-scoped to scanId), Stats/Filters/Suggestions as disabled placeholders (22); [New scan] returns to the explorer.
- Repo-map/Done-notes updates; CI green.
## Out of scope
Stats/Filters/Suggestions tabs (22), queue content (23–24), delete anything, treemap, theming beyond tokens, Ballast.App changes.
## Tasks (ordered, concrete)
1. `tokens.css` + app shell layout (sidebar / main / bottom bar grid).
2. Sidebar components (drives, quick targets, recents, history, queue placeholder).
3. Explorer view (breadcrumb, quick stats, windowed rows, locked/reparse rows).
4. Bottom bar + scan lifecycle wiring (scanId + SSE reuse).
5. History reopen-retained / rescan-prompt logic.
6. Walkthrough, docs, CI.
## Acceptance criteria (testable — manual browser walkthrough per `docs/ui-design.md`)
- Sidebar always visible; drive/quick-target/recent click navigates the explorer.
- Explorer shows quick stats; navigating a large folder is responsive; locked rows visible and disabled.
- [Scan this folder] starts a scan; progress ticks inline in the bottom bar; browsing during the scan works; cancel returns to a clean explorer state.
- Finished scan opens the results tab strip with a working Tree tab; [New scan] returns to the explorer.
- History row reopens a retained scan; a metadata-only row offers a rescan; history survives a host restart.
- Grep-verifiable: no new destructive API calls anywhere in `web/src`.
## Tests required
None new (prototype discipline: the walkthrough is the UI test; API covered in 20).
## How to run / test it (exact commands, what the owner should see)
```powershell
cd web; npm install; npm run build; cd ..
dotnet run --project Ballast.WebApi   # open http://127.0.0.1:5155 — sidebar + explorer shell
```
## Risks / notes
- Stale quick-stats race: cancel in-flight fetches on navigation or tag responses with their requested path.
- Row windowing: reuse the TreeView scroll-windowing approach; explorer folders can hold 100k+ entries.
- Do not read settings beyond what slice 20 already persists.
## Done notes (left empty; the coding agent fills this in using the format in AGENTS.md)
- Changed: `web/` fully re-shelled — new `tokens.css` (decision 58 token set: threshold/risk/category colors, spacing, Segoe UI scale, radii, one light theme), `Sidebar.tsx` (drives with threshold bars, quick-target/recents chips, history rows, bottom-pinned queue entry with badge; icon rail below ~720px), `ExplorerView.tsx` (breadcrumb, non-recursive quick stats, scroll-windowed rows folders-first/name-sorted, locked stub rows with expandable note + lock glyph, reparse glyph, AbortController + tag-free abort-on-navigate stale protection), `BottomBar.tsx` ([Scan this folder]↔[Cancel], inline determinate/indeterminate progress — decision 45, honest counters/ETA/current dir/skipped badge, 409 surfaced as "A scan is already running."), `ResultsView.tsx` (summary + tab strip: Tree live, Stats/Filters/Suggestions disabled placeholders, [New scan] back to explorer), `QueueView.tsx` (empty-state placeholder), `icons.tsx` (inline SVGs); `App.tsx` rewritten as shell state machine (explorer/results/queue + one SSE stream for the active scan, browsing enabled while scanning, cancel → clean explorer); `TreeView.tsx` re-scoped to a tab body; `HomeView.tsx`/`ProgressView.tsx` deleted. Backend: one small addition — `GET /api/sessions` (finished sessions newest-first with `hasTree` flag, from a new `ScanSessionStore.ListFinished()`) + test; without it the UI cannot match a history row to a retained scanId after a page reload. `docs/repo-map.md` updated.
- Deviations from slice: (1) `GET /api/sessions` added as above — minimal host-side retention lookup; slice said "over slice-20 endpoints" but reopen-retained is unknowable client-side after reload otherwise. (2) Cancel returns to a clean explorer per the acceptance criteria (supersedes the ui-design.md "partial results with cancelled note" for the in-scan cancel path); however a *cancelled* scan whose partial tree is retained can still be reopened from history — its results view shows a "scan was cancelled — results are partial" note. (3) Explorer row sorting (folders first, name-sorted) done client-side; slice-20 API returns enumeration order.
- Run it: `cd web; npm install; npm run build; cd ..; dotnet run --project Ballast.WebApi` → http://127.0.0.1:5155. Verified: sidebar drives/targets/recents/history/queue render from /api/targets + /api/sessions; explorer lists C:\ with quick stats, locked stub rows expandable, 404 path handled; scan of C:\Users\tipoe\Downloads completes → results tab strip with working Tree tab; cancel mid-scan of C:\ → clean explorer; host restart keeps history + recents.
- Known issues / shortcuts: queue badge is hardcoded 0 (placeholder page) until slice 23; the results Tree tab reuses the prototype's size-desc tree ordering (not the explorer's name sort) — matches slice-19/20 semantics; icon rail hides history/quick targets entirely below 720px (drives + queue badge only); no automated UI tests (prototype discipline per slice).
- Impacts later slices: `/api/sessions` response shape (`SessionDto`: scanId/path/status/files/folders/bytes/elapsedSeconds/hasTree) is now part of the contract — slice 22 (results tabs) can reuse it for tab-state recovery and slice 26 must keep `hasTree` meaningful when full-tree persistence lands; `HomeView`/`ProgressView` are gone — any residual references must not be revived; queue badge count plumbing (App state → Sidebar prop) exists and just needs real data in slice 23.
