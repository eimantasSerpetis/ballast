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
- Changed:
- Deviations from slice:
- Run it:
- Known issues / shortcuts:
- Impacts later slices:
