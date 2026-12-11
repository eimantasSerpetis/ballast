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
- Changed: Core `Visualization/` (SquarifiedLayout, TreemapRect, TreemapTile, TreemapBuilder, ExtensionCategory/Classifier); App `Controls/TreemapControl.cs` + `Controls/TreemapPalette.cs`, `ViewModels/TreemapTabViewModel.cs`, `Views/TreemapTabView.axaml(.cs)`, MainView.axaml (DataTemplate + Treemap tab ContentControl), MainViewModel (navigation relay). Tests: Core.Tests `SquarifiedLayoutTests`/`TreemapBuilderTests`/`ExtensionCategoryTests`/`TreemapPerfTests`, App.Tests `TreemapTabViewModelTests`.
- Deviations from slice: none in scope. Implementation notes: (1) `InternalsVisibleTo` for App.Tests NOT needed — VM tests build trees via the fake-FS scanner (`TreeFake.Scan`), so no internals are touched (no csproj/decision change); (2) Avalonia 12.2 API fixes against the pre-written control: `ImmutableSolidColorBrush` lives in `Avalonia.Media.Immutable`, `OnPointerPressed` overrides take `PointerPressedEventArgs` (not `PointerEventArgs`), `IClipboard` moved to `Avalonia.Input.Platform` with `SetTextAsync` as a `ClipboardExtensions` method, and `GetObservable(...).Subscribe(lambda)` has no BCL `Subscribe(Action)` extension in .NET 10 (that type is WPF-only) — replaced with a `PropertyChanged` hook on `BoundsProperty`. The other flagged risks (ContextMenu.Open(Control), Rect.WithX/WithY, 4-arg Typeface ctor, ContextMenu.Items collection-initializer) compile as written. (3) Fixed a VM bug found by tests: the legend omitted the "Folder" entry (`TreemapLegendItemViewModel.Folder` was built but never added); legend is now Folder + 6 categories = 7 rows.
- Run it: `dotnet build` and `dotnet test` (all green, 0 warnings; perf guard: 200k-node deep + flat-200k-children layouts each < 3 s, measured far under). Interactive: `dotnet run --project Ballast.App`, scan a folder, open the Treemap tab — hover tooltip, click/Enter zoom, arrows/Home/End/Escape, right-click (Open in Explorer / Copy path), legend. App startup verified programmatically (no exceptions); full GUI interaction pass is owner-verified.
- Known issues / shortcuts: the treemap tooltip is drawn in-render (not an Avalonia ToolTip), so it follows the pointer without hover delay and is clipped to the control bounds by repositioning. `SetFolder` relay is one-way-safe but re-enters on zoom (zoom → Tree.NavigateInto → Breadcrumb change → SetFolder with the same folder → no-op); verified harmless. Zero-weight folders render nothing (by design — empty folders are invisible in a size treemap).
- Impacts later slices: decision #43 — the Treemap tab depends on the MainViewModel relay; if Tree-tab navigation semantics change, the treemap follows automatically. `TreemapBuilder.MinTilePixelSize`/`FolderBorderThickness` are public Core constants the control relies on. Rendering uses in-render painting; if a later slice adds sunburst or animations, keep tile building in Core and only drawing in controls.
