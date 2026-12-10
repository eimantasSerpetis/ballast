# Slice 09: Treemap
Effort: medium (custom rendering — the largest UI slice)

## Goal
A WinDirStat-style squarified treemap of the scanned tree with zoom, breadcrumb, tooltips, and category colors.

## Depends on
Slice 05 (tree data, breadcrumb pattern).

## Scope (in)
- Squarified treemap layout algorithm in Core (pure, unit-tested: given node weights + viewport → rectangles; areas proportional, no overlaps, aspect-ratio bound)
- Custom Avalonia control rendering tiles via `DrawingContext`; only visible tiles drawn
- Color by extension category (docs/media/code/archives/executables/other) + legend; folders = darker borders; tiles < ~8×8 px collapse into an "other" tile
- Interactions per `ui-design.md`: hover tooltip (name, size, % of parent), click = zoom into folder, breadcrumb = up, right-click menu (Open in Explorer, Copy path), keyboard: arrows navigate tiles, Enter zooms

## Out of scope
Sunburst, animations, rendering the treemap for filtered views, touch gestures.

## Tasks (ordered, concrete)
1. Squarified layout algorithm + unit tests
2. Custom control: render loop, hit-testing, virtualization by visibility
3. Category color mapping + legend
4. Tooltip, zoom, breadcrumb, context menu, keyboard
5. Performance pass on ≥200k-file scan; Done notes

## Acceptance criteria (testable)
- Layout unit tests pass: proportional areas, full coverage, containment
- Rendering a 200k-file scan stays interactive (hover/zoom < 100 ms feel)
- Zoomed folder matches Tree tab's same-folder contents; breadcrumb depth unlimited
- Keyboard-only users can navigate tiles and zoom

## Tests required
Layout math unit tests. Interaction verified manually per "How to run".

## How to run / test it (exact commands)
```powershell
dotnet test
dotnet run --project Ballast.App
# scan a large folder, open Treemap tab, hover, click-zoom, breadcrumb up, right-click
```

## Risks / notes
- Keep layout pure Core code (testable) — only rendering lives in the control.
- If perf lags, downsample small tiles earlier rather than fighting the renderer.

## Done notes
- Changed:
- Deviations from slice:
- Run it:
- Known issues / shortcuts:
- Impacts later slices:
