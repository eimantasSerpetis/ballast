# Slice 35: Resizable table columns + middle-ellipsis paths (Queue first)
Effort: medium (shared table CSS across five views; pure UI, no API change; no delete-path logic touched)
## Goal
Long paths and long file names are cut off in the Queue page (owner note on checklist H7). The owner wants a solution: draggable column borders and/or path shortening — ellipsis in the path, never in the file name. Decision 82. Folded in (owner, 2026-12-30): delete results + `Undo last batch` sit below the long queue table (second-walk note) and the scan progress bar looks blank (decision 83).
## Depends on
Slice 33 (queue table column fix H8), slice 31 (windowed rows — must keep working).
## Scope (in)
### Web UI only
- **Column resizing** on every `.result-table` grid table (Queue, Tree, Stats, Filters, Suggestions): a drag handle on each header cell's right border; pointer drag changes the column width; min width per column; double-click resets to default; widths persisted in `localStorage` per table; handles hidden (and defaults applied) in the narrow (<800px) stacked layout where the tables collapse. Keyboard alternative: focus a handle, ArrowLeft/ArrowRight to resize.
- **Path display — middle ellipsis:** the path cell shows the tail of the path and the full file name (`…\BatchA\big.dmp`); the file name is never truncated. Preferred implementation: CSS `direction: rtl` + `text-align: left` + `text-overflow: ellipsis` on the cell (verify with LTR/RTL-neutral names and the leading-ellipsis look); fallback: a small JS helper that shortens the directory part. Full path stays available on hover (`title`) and through the existing `Copy path` menu item (slice 32).
- Applied to the path cells in Queue, Tree, Stats, Filters, Suggestions (folder and file rows).
- Resize + windowing: the row virtualizer must keep measuring/positioning rows correctly with user widths (columns are CSS grid tracks; rows share one style).
### Queue: results + Undo near the top
- The `queue-results` section (deletion/undo result counts, failures, `Undo last batch`, the restart hint) renders directly **under the queue header, above the table**, not after the windowed table. Acceptance: after a delete on a 300-row queue, result counts and `Undo last batch` are visible without scrolling at 560×400 and at 1100px. Keep the existing `queue-delete`/`queue-undo` calls, payload and confirm-header flow untouched — this is a render-order/CSS move only.
### Bottom bar: determinate progress fill is invisible (bug)
- `BottomBar` renders the determinate fill as `bar` + `bar-fill`, but `index.css` gives `.bar-fill` a background only under `.bar.ok/.warn/.full` (drive-threshold classes), so a drive-root scan shows an empty track while the % text ticks. Fix: the scan bar's fill gets a visible accent background (threshold-ok is acceptable; the color carries no data here). Indeterminate folder scans keep the sliding animation — there is no honest denominator for a subfolder (decision 45); do not fake one.
## Out of scope
Column reordering/show-hide, sorting by column header, server-side truncation, other tables (action log).
## Tasks (ordered, concrete)
1. Shared resizable-column hook + CSS (`useResizableColumns.ts` or equivalent, `index.css`).
2. Wire into the Queue table; verify with 300-char paths and 200-char file names.
3. Middle-ellipsis path cell component; apply to Queue, then the other four tables.
4. Queue: move results/Undo above the table; verify with a 300-row queue.
5. Bottom bar: visible determinate fill; verify on a drive-root scan (fill grows to the capped 99%) and on a folder scan (sliding animation).
6. Narrow-layout + both-theme pass; `npm run build`.
7. Docs: `ui-design.md` (tables + queue page + bottom bar sections), Done notes.
## Acceptance criteria (testable)
- Dragging a column border resizes it in every results/suggestions/queue table; widths survive reload; double-click resets; keyboard resizing works.
- A long path shows as `…\parent\file.ext` with the file name fully visible at default widths; hovering shows the full path; Copy path copies the full path.
- Windowed lists still scroll correctly after resizing; 560×400 layout unchanged.
- After a delete on a 300-row queue, result counts and `Undo last batch` are visible without scrolling.
- Drive-root scan: the bar's fill is visible and grows with the %; folder scan: sliding indeterminate bar; no blank bar in either case.
- `npm run build` (tsc + vite) clean; `dotnet test` unaffected.
## Tests required
No JS test framework exists (decision 51: no new packages); owner visual check + build. If a tiny DOM-free unit for the path-shortening helper is added, run it with `node` (no framework).
## How to run / test it (exact commands, what the owner should see)
```powershell
cd web; npm run build; cd ..
dotnet run --project Ballast.Desktop
# Queue with long paths: drag the Path column border wider/narrower; file names stay readable; hover shows the full path
# Add 300+ items to the queue, delete all (trash) → counts + Undo visible above the table without scrolling
# Scan a drive root (C:\) → bar fill grows with the %; scan a subfolder → sliding bar
```
## Risks / notes
- Don't truncate the file name to make the path fit — the owner's explicit rule.
- CSS-only middle ellipsis has bidi pitfalls with RTL characters in names; if it looks wrong, use the JS helper.
## Done notes
- Changed:
- Deviations from slice:
- Run it:
- Known issues / shortcuts:
- Impacts later slices:
