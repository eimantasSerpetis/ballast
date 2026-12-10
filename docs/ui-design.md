# UI Design

## Screen flow
`Target → Scan progress → Main window`. Single window app; no wizards.

## Screen 1 — Scan target (also the app's empty state)
```
+-----------------------------------------------------+
| Ballast                                       [gear] |
| What do you want to scan?                           |
|                                                     |
| ( ) [========= C:\ System   412 GB / 931 GB =====] |
| ( ) [==== D:\ Media     1.1 TB / 4 TB ===========]  |
| ( ) [=== E:\ Backup     88 GB / 250 GB ==========]  |
|                                                     |
| [ Browse for a folder... ]                           |
|                                                     |
| [ Scan ]   (enabled when a target is chosen)        |
+-----------------------------------------------------+
```
- Drive rows: letter+label, used/total, usage bar (click = select). No admin needed.

## Screen 2 — Scan progress
```
+-----------------------------------------------------+
| Scanning C:\                                 [Cancel]|
| ~~~~~~~ animated bar (no fake %) ~~~~~~~~~~~        |
| 128,450 files   84.2 GB   00:41 elapsed             |
| 3,120 files/s   ETA ~2 min (once stable)            |
| current: C:\Users\me\AppData\Local\Temp\...          |
| 12 items skipped (no access)   [details]            |
+-----------------------------------------------------+
```
- Cancel is immediate; partial results are kept for the scanned portion (decision 18).
- Skipped-item count always visible; scan never fails wholesale on per-dir errors.

## Screen 3 — Main window
```
+-----------------------------------------------------------------+
| Ballast  breadcrumb: [C:\] > [Users] > [me]   [search] [gear]    |
| +---------+ +-------------------------------------------------+ |
| | Sidebar | | [Tree] [Treemap] [Largest] [Suggestions] [Queue]| |
| | Drives  | |-------------------------------------------------|  |
| | C: 412G | |                                                 | |
| | D: 1.1T | |              active tab content                 | |
| | E: 88G  | |                                                 | |
| |---------| |                                                 | |
| | Scanned | |                                                 | |
| | root    | |                                                 | |
| +---------+ +-------------------------------------------------+ |
+-----------------------------------------------------------------+
```
- Sidebar switches scan targets; breadcrumb shared by Tree and Treemap tabs.
- Skipped-items notice persists as a subtle badge; [re-scan] in header.

### Tree tab (text equivalent of the treemap — a11y fallback)
- Virtualized tree/list sorted by size desc. Columns: name, size, % of parent, files, modified. Drill by click.

### Treemap tab
- Squarified tiles; color = extension category (docs / media / code / archives / executables / other) with a legend; folders = darker tile borders.
- Tiles below ~8×8 px collapse into an "other" tile.
- Interactions: hover = tooltip (name, size, % of parent); click = zoom into folder; breadcrumb = back up; right-click = Open in Explorer / Copy path / Suggest cleanup for this folder; keyboard: arrows navigate tiles, Enter zooms.
- Custom control drawn via DrawingContext; only visible tiles rendered.

### Largest tab
- Top-100 files and top-50 folders tables; filter chips: extension, size ≥, age ≥ (MVP filters).

### Suggestions tab
```
+-----------------------------------------------------------------+
| Rule: Old installers in Downloads            [review]  (12) 3.2G |
|   [ ] installer-2024-01.msi   890 MB   why: matched *.msi >30d   |
|   [ ] setup_old.exe           1.2 GB   ...                      |
|-----------------------------------------------------------------|
| Rule: Windows temp files                      [safe]  (340) 1.8G|
|   [ ] (340 files)                                             |
|   ...                                                            |
| [ Select all safe ]                selected: 0 items, 0 B      |
| [ Add selected to queue ]                                        |
+-----------------------------------------------------------------+
```
- Grouped by rule; risk badge per group (safe=green, review=amber, risky=red + inline warning text).
- Everything unchecked by default; "Select all safe" checks only `safe` (decision 12).

### Queue tab + cleanup flow
1. Selected items listed (path, size, rule, risk); totals shown.
2. [Review & delete] → confirmation dialog: item count, total size, per-risk breakdown.
   - Oversized-for-bin items shown in a distinct "will be **permanently** deleted" section requiring a separate explicit checkbox+confirm.
3. Deletion progress with per-item results (ok / failed: reason).
4. Done summary: "Freed X GB", [Undo last action] (per-entry best-effort restore), [Open action log].
5. Undo: per-entry restore; `permanent` entries disabled with "not restorable" tooltip.

## States
- Empty scan / empty folder: "Nothing to show here."
- Access errors: badge + expandable details; never a dead end.
- AI verification (post-MVP): per-suggestion [Verify] button; result renders as advisory line ("AI: keep — looks like active project (low confidence)").

## Visual style
- Fluent 2 (Avalonia 12 built-in), follows system theme, override in settings (decision 17).
- Density: data-first, compact rows; sizes in human units (GB/MB) with tooltips for exact bytes.

## Accessibility (decision 19)
- Full keyboard navigation; all controls labeled for screen readers; theme contrast only.
- Tree tab is the canonical text equivalent of the treemap; no exhaustive a11y audit in MVP.
