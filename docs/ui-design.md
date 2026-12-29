# UI Design (React cutover — decisions 57/58)

## Stack & hosting
- React + TypeScript (Vite, strict), plain CSS, no component/state libraries (decision 51). Served by `Ballast.WebApi` on 127.0.0.1 only.
- A desktop webview shell and a permanent `--web` browser mode wrap the same UI (slice 27). One window, no wizards.
- Owner's workflow: **sidebar selects a location → explorer shows it → press Scan → results tabs → add items to the cross-scan queue → delete from the queue page.**

## Layout (always-visible sidebar + main view + bottom bar)
```
+------------------+--------------------------------------------------+
| BALLAST          | C:\ > Users > me                                  |
|                  | 12,450 files · 8,204 folders · 41.2 GB in this    |
| Drives           | folder (quick stats, non-recursive)               |
| [C: ▓▓▓░ 44%]    | +------------------------------------------------+|
| [D: ▓░░░ 28%]    | | ▸ Users            312.4 GB        folder      ||
|                  | | ▸ Program Files     84.1 GB        folder      ||
| Quick targets    | |   installer.exe      1.2 GB   2026-11-02       ||
| [Downloads]      | | 🔒 PerfLogs              —       locked       ||
| [Documents]     | +------------------------------------------------+|
|                  |                                                  |
| Recents (5)      |                                                  |
| [C:\] [D:\Media] |                                                  |
|                  |                                                  |
| History          |                                                  |
| C:\       2h ago |                                                  |
| D:\Media  3d ago |                                                  |
|                  |                                                  |
| [ Queue (7) → ]  |                                                  |
+------------------+--------------------------------------------------+
| [Scan this folder]  ▓▓▓▓▓▓▓░░░ 47%  312k files · 84 GB · ETA 3 min |
+-------------------------------------------------------------------+
```
- After a scan finishes, the explorer content area is replaced by the **results view** (tabs); sidebar and bottom bar stay. [New scan] returns to the explorer at the scanned location.

## Sidebar (always visible)
- **Drives**: usage bars colored by threshold — green <70%, amber 70–90%, red ≥90% (decision 48). Click navigates the explorer there.
- **Quick targets**: known-folder chips, rendered only when they exist (decision 47). Click navigates.
- **Recents**: up to 5 chips, newest first, persisted (decision 47). Click navigates.
- **History**: past scans (metadata from `history.json`), newest first — path, when, totals. Click reopens results if still retained (in-session memory; on-disk trees pending slice 26), otherwise offers a rescan.
- **Queue**: bottom-pinned entry with live count badge; opens the queue page. The queue survives every scan and app restart.
- Below ~720px width the sidebar collapses to an icon rail (drives letters + queue badge).

## Explorer (default main view)
- Header: breadcrumb + **quick stats** for the current folder — direct-child file count, direct-child folder count, aggregate size of direct children. One non-recursive enumeration; the fetch aborts when navigating away (stale stats never land).
- Rows: folders first, then files, name-sorted within each group. Folders: name, "folder" glyph. Files: name, size, modified. No recursion — the explorer is for **choosing what to scan**, not for deep analysis (that's the scan's job).
- Inaccessible entries render as disabled locked stub rows with an expandable error note; never a dead end, never blocks siblings. Reparse points flagged with a glyph, never followed.
- Selecting a folder navigates into it; selecting a file just selects it (no scan of a single file).
- Bottom bar's [Scan this folder] scans the current location — always explicit, no implicit scans.

## Bottom bar
- [Scan this folder] (primary) becomes [Cancel] while a scan runs.
- Inline progress next to the button: determinate % for drive roots (bytes ÷ volume used-space, capped at 99% until the final snapshot — decision 45), indeterminate otherwise; honest counters (files, bytes, elapsed, rate, ETA, current dir — decision 18); skipped-items badge with expandable details. The determinate fill uses the accent color (slice 35); folder scans keep the sliding indeterminate animation (no fake percentage).
- Browsing stays enabled during a scan; starting a second scan while one runs is refused with an "already scanning" state (409). Cancel keeps partial results (decision 18).

## Results view (replaces explorer content after a scan)
- Header: summary line (target, total size, files, folders, duration, skipped badge) + tabs: **Tree · Stats · Filters · Suggestions**.
- **Tree tab**: lazy one-level expand (windowed list, scanId-scoped) — columns name (path cell), size, actions; extension-category color dot; breadcrumb drill.
- **Stats tab**: totals + extension distribution bars; **top-N lists** of largest files and largest folders, N user-selectable (25/50/100/250/500/1000). Server-side queries over the retained tree (Core `LargestQuery`), never whole-tree dumps to the client.
- **Filters tab**: extension multi-select, size range, modified range → server-side query (Core `NodeFilter` semantics, consistent with the CLI); result rows with add-to-queue.
- **Suggestions tab** (slice 31; decisions 72–74): three risk **columns** (Safe / Review / Risky) side by side above ~1100px, stacked below; one card per rule inside its column. Rules with ≤50 matches list files flat; larger rules show **folder rows** from the scan root (`…\old — 4,180 files · 12.3 GB`), expandable level by level; each level lists the 10 largest rows by bytes desc followed by a `… N more · size — show more` row (next 50). Per column: Show switch Folders / Files and a "Size at least" filter with scope Matched files / Folder total (header shows "Showing X of Y" while active). A folder checkbox covers the matched files under it (never the folder itself); risk badges safe=green / review=amber / risky=red + inline warnings; everything unchecked by default (decision 12). Every long list renders only the rows in the viewport (decision 75).
- **Tables** (slice 35; decision 82): every results, suggestions and queue table has resizable columns — drag a header border, double-click resets to defaults, focus a handle and use ArrowLeft/ArrowRight; widths persist per table in `localStorage` and handles/defaults apply below 800px where the tables collapse. Path cells (`PathCell`) use middle ellipsis: the directory part shortens (`…\parent`), the file/folder name is never truncated; the full path is on hover and via Copy path.
- **Context menu** (slice 32; decision 76): right-click / Menu key / row ⋯ on any results, suggestions or queue row → Open in File Explorer (folder) / Show in File Explorer (file, selected in its parent), Copy path.
- **Every queueable row** (tree, top lists, filters, suggestions) shows its risk level and [+] (add to queue); protected paths show a lock glyph and cannot be queued.
- Lists are windowed (only rows in the viewport + overscan are in the DOM) in Explorer, Tree, Stats, Filters, Suggestions and Queue — this is what keeps theme toggling instant with long lists.

## Queue page (sidebar entry)
- Cross-scan: entries collected from multiple scans; columns: path (resizable, middle ellipsis — directory shortens, name never truncated), risk badge, size (at add time), source scan, added (relative time, never wraps into the actions), actions (Delete, remove ✕, row ⋯). Missing paths are flagged (existence re-checked at delete time; missing ≠ fatal — reported in the results). Deletion/undo results (counts, failures, `Undo last batch`, restart hint) render directly under the queue header above the table, so they stay visible without scrolling on a long queue (slice 35).
- **Both delete paths exist (owner choice)**: per-item [Delete] + [Remove]; and [Delete all] behind a confirmation dialog.
- Delete flow (safety chain unchanged from the Avalonia app): dry-run review → quota-aware permanent gate (`TrashQuotaEvaluator`) → delete (trash, or gated permanent) → per-item results → action log → best-effort undo.
- Confirmation dialog: item count (prominent — one suggestions folder group can mean thousands of entries) + totals + per-risk breakdown + missing-item report; requires explicit confirm. Per-item delete results collapse to counts with failures listed. Destructive API requests additionally require the session confirm header (loopback-only, no CORS — Brief §6 transport guard, slice 24).
- Undo button restores the last batch (in-memory only; the UI states it is unavailable after an app restart); "open log" shows the `actions.jsonl` tail.

## States
- Empty folder: "This folder is empty." (explorer). An empty scan (`0 files · 0 folders`, no errors) renders `This folder is empty — nothing to analyze.` with a [New scan] action instead of the results tabs.
- Empty queue: "Nothing queued yet. Add items from Suggestions, stats lists, or the tree."
- No suggestions: "No cleanup suggestions for this scan — nothing matched the rules."
- Skipped items: the `⚠ N skipped` badge uses the same yellow "skipped" style in the results header and Stats totals on every scan (including reopened history rows).
- Stale confirm token (host restarted while the page was open): the destructive call silently re-reads the token once and retries; if still refused the dialog shows `The app was restarted. Reload the page and try again.` with a Reload action — never the raw `confirmation required` text.
- Access errors: locked rows + expandable details; never a dead end.
- Cancelled scan: partial results open with a "scan was cancelled" note.
- History entry without retained results: rescan prompt.

## Visual style
- Fluent-inspired tokens via CSS custom properties (tokens.css): light + dark palettes (surfaces, elevation/dialog shadows, overlay), threshold colors, risk colors, category colors, spacing scale, type scale (Segoe UI stack), 6/10/14px radii, pill, motion durations. No hardcoded colors outside tokens.css.
- Modernization pass (slice 29): consistent radii/borders/subtle elevation on cards and tables, hover/focus-visible/active/disabled states on every interactive element, modest CSS transitions (theme switch, hover, view/dialog enter; disabled under `prefers-reduced-motion`). Layout flow unchanged.
- Color carries data (decision 48 principles): usage thresholds, risk badges, extension categories — each has a light and a dark variant; text labels always accompany color.
- Inline SVG icons, no icon packages. Data-first compact rows; human size units with exact-byte tooltips.
- Narrow-window rules (down to 560×400, icon rail below 720px): tables drop the optional modified/source-scan columns, column-resize handles are hidden and default widths apply below 800px, log rows collapse to one column, dialogs scroll inside the viewport; no clipped or overlapping text.

## Accessibility
- Keyboard navigation + visible focus everywhere, labeled controls, contrast-checked theme. Tree tab remains the text equivalent of the (future) treemap.

## Themes
Light + dark palettes as tokens in tokens.css (decision 66): default follows `prefers-color-scheme`; a sidebar-footer toggle pins light/dark, persists in `localStorage`, and an inline `<head>` script applies it before first paint (no light flash in dark mode; works in both webview and `--web` modes). Both palettes are contrast-checked (WCAG AA body text) and carry dark variants for threshold/risk/category colors. The desktop window minimum is 560×400 (matches decision 49).

## Out of scope for the cutover
Treemap (Core layout math is kept and tested; React port is a later slice), AI verification (post-MVP), localization.
