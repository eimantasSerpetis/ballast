# UI Design

## Screen flow
`Home (target) → Scan progress → Main window`. Single window, no wizards. [New scan] in the main window returns to Home (decision 50).

## Screen 1 — Home / target (also the app's empty state)
```
+----------------------------------------------------------------+
| Ballast                                                        |
| What do you want to scan?                                      |
|                                                                |
| Quick targets: [Downloads] [Documents] [Desktop] [C:\Users\me] |
| Recent: [C:\] [D:\Media] [C:\Users\me\Downloads]  (max 5)      |
|                                                                |
| Drives                                                         |
| +------------------------------------------------------------+ |
| | (icon) C:\ Windows   412 GB used / 931 GB   [=== 44% ===]   | |
| +------------------------------------------------------------+ |
| | (icon) D:\ Media     1.1 TB / 4 TB          [===== 28% ==]  | |
| +------------------------------------------------------------+ |
|                                                                |
| [ Browse for a folder… ]                      [ Scan ]        |
+----------------------------------------------------------------+
```
- Drive cards: usage bar colored by threshold — green <70%, amber 70–90%, red ≥90% (decision 48). Single click selects; double-click/Enter scans immediately; [Scan] stays as the primary button.
- Quick targets: known folders, rendered only when they exist (decision 47). Recents deduped, max 5, newest first, persisted in settings.
- Every element selects, scans, or informs — no dead space.

## Screen 2 — Scan progress
```
+--------------------------------------------------+
| Scanning C:\                          [Cancel]   |
| [███████████████░░░░░░░░]  47%   ~3 min left     |
| 312,450 files · 84.2 GB · 00:41 · 7,400 files/s  |
| current: C:\Users\me\AppData\Local\…             |
| ⚠ 12 items skipped (no access)       [details]  |
+--------------------------------------------------+
```
- Full-volume scans: determinate % = bytes scanned ÷ volume used-space, capped at 99% until the final snapshot, then 100 (decision 45).
- Folder scans / unknown denominator: indeterminate bar + the same honest counters (decision 18 remainder).
- Cancel keeps partial results (decision 18); skipped count always visible.

## Screen 3 — Main window
```
+--------------------------------------------------------------------+
| C:\ — 412 GB · 128,450 files · 11,204 folders · scanned in 0:42    |
| ▾ C:\ > Users > me              [New scan] [Re-scan]  ⚠ 12 skipped  |
+--------------------------------------------------------------------+
| Drives            | [Tree][Treemap][Largest][Suggestions 3.2G][Queue 7] |
| ( ) C: 412 GB     |                                                 |
| (•) D: 1.1 TB     |              active tab                          |
|     [Scan D:\]    |                                                 |
| Scanned root …    |                                                 |
+--------------------------------------------------------------------+
```
- Header line 1 = scan summary (target, size, file/dir counts, duration). Line 2 = breadcrumb + actions + skipped badge.
- Sidebar drives: **two-click flow** (decision 46) — click selects and reveals [Scan \<drive\>]; queue-guard confirmation only when the queue holds pending entries; the queue survives every scan.
- Tab headers carry live badges: Suggestions (count · reclaimable total), Queue (count).
- Skipped-items badge persists; details expandable.

### Tree tab
- Flat virtualized list (unchanged); rows add an extension-category color dot. Columns: name, size, % of parent, files, modified. Drill by click.

### Treemap tab
- Squarified tiles, color = extension category, legend. Folder tile outlines **1px** (thinner than slice 09); focus outline stays 2px. Tiles below ~8×8px collapse into "other".
- Tooltip: name, size, % of parent, category. Click zooms, breadcrumb backs up, right-click menu, arrows + Enter keyboard nav.

### Largest tab
- Top-100 files / top-50 folders; filter chips; category color chip per row; double-click/Enter locates.

### Suggestions tab
- Grouped by rule; risk badges safe=green, review=amber, risky=red + inline warnings; everything unchecked by default (decision 12); group totals + per-item "why" lines.

### Queue tab + cleanup flow
- Unchanged flow (review → quota-aware permanent gate → delete with per-item results → log → best-effort undo). Totals + per-risk breakdown always visible.

## Responsive rules (decision 49)
- Window minimum 560×400.
- Below ~800px width: sidebar collapses to a slim strip (drive letters + toggle); tab strip scrolls horizontally; header wraps to two rows.
- Breadcrumb collapses to a dropdown ("… > me") when it can't fit.
- Avalonia has no breakpoints: simple Bounds-driven visibility toggles in XAML; testable behavior lives in VMs.

## States
- Empty folder: "This folder is empty."
- No suggestions: "No cleanup suggestions for this scan — nothing matched the rules."
- Empty queue: "Nothing queued yet. Add items from the Suggestions tab."
- Access errors: badge + expandable details; never a dead end.
- AI verification (post-MVP): per-suggestion [Verify]; advisory line ("AI: keep — looks like active project (low confidence)").

## Visual style
- Fluent 2 (Avalonia 12 built-in), follows system theme (decision 17).
- Color carries data (decision 48): usage thresholds green/amber/red, risk badges, category colors from TreemapPalette. Color is never the only signal — text labels accompany it.
- Icons: inline vector PathIcons, no packages.
- Density: data-first compact rows; human size units with exact-byte tooltips.

## Accessibility (decision 19)
- Standard Fluent keyboard nav, labeled controls, theme contrast. Tree tab remains the text equivalent of the treemap.
