# Slice 29: Dark theme + UI modernization
Effort: medium (token palette + toggle + a polish pass over every view; owner visual gate at the end)
## Goal
The React UI gets a real dark theme and a "somewhat more modern" visual pass — same layout, same features, better surfaces: refined tokens, consistent radii/elevation, smoother states.
## Depends on
Slices 20–27 (full shell UI). Order per decision 65: this slice precedes the QA gate (30) and release (28).
## Scope (in)
- **Dark theme** (decision 66):
  - Extend `web/src/tokens.css` with a dark palette (CSS custom properties only — no theme API, no settings endpoint). Dark variants for the data-carrying colors too: threshold (green/amber/red), risk badges, extension categories.
  - Default = follow `prefers-color-scheme`; manual light/dark toggle in the sidebar footer (persisted in `localStorage`, applied before first paint to avoid flash).
- **Modernization pass** (no layout restructuring, no new features):
  - Consistent radii, borders/subtle elevation, spacing rhythm from the token scale.
  - Hover/focus/active/disabled states on all interactive elements (rows, chips, buttons, tabs).
  - Modest transitions on theme switch, hover, and view changes (no animation framework).
  - Row and card treatment refreshed across explorer, results tabs, queue, bottom bar, dialogs.
  - Fix text-overlap/clipping issues found during the pass (owner-reported).
- **Suggestions tab restructure** (owner-requested, pre-code scope amendment — the slice's one deliberate layout change):
  - Three visually separated risk sections — Safe / Review / Risky — each holding that risk's rule groups; section header carries the risk badge plus item/bytes totals.
  - Per group: header row (badge, item count, total bytes, [Add checked]) at the **top** of the group; explanation and item list below it.
  - Sorting: groups by total bytes desc, items within a group by bytes desc (client-side in TSX — API/DTO unchanged).
- **Photino window minimum size**: `MinWidth=560, MinHeight=400` in `Ballast.Desktop` (matches the web minimum, decision 49); browser mode unchanged.
- Contrast check both themes (body text WCAG AA; badges/labels keep text alongside color — decision 48).
- Owner walkthrough at slice end (visual acceptance, both themes).
## Out of scope
Layout/flow changes beyond the scoped suggestions-tab restructure; light-mode-only redesigns beyond polish, component/state libraries (decision 51), theme setting synced to disk, localization.
## Tasks (ordered, concrete)
1. Dark palette in tokens.css; audit every hardcoded color in `index.css`/components and move stragglers into tokens.
2. Theme toggle + `localStorage` persistence + no-flash first paint; both window and `--web` modes.
3. Suggestions tab restructure: risk sections, group header (with [Add checked]) at top, bytes-desc sorting (client-side); no changes to queue semantics.
4. Modernization pass view by view: explorer → results tabs → queue → bottom bar → sidebar → dialogs; fix overlap/clipping as found.
5. Contrast + responsive check (min 560×400, icon rail below ~720px) in both themes; set Photino `MinWidth`/`MinHeight` (560×400) and verify the window clamps.
6. Owner walkthrough; docs (ui-design.md visual section, decisions if needed); Done notes.
## Acceptance criteria (testable)
- Both themes render every view (explorer, all four results tabs, queue, dialogs) with no unreadable or broken-contrast elements the owner flags.
- Toggle choice survives a page reload in `--web` and a window restart in webview mode.
- First paint shows the chosen theme (no light flash in dark mode).
- No layout regressions at 560×400 and at the icon-rail breakpoint.
- Suggestions tab renders Safe / Review / Risky sections; each group's header with [Add checked] sits above its items; groups ordered by total bytes desc, items by bytes desc.
- The desktop window cannot be resized below 560×400.
- No overlapping or clipped text in any view at 560×400 and at default window size (owner's overlap report fixed).
- `dotnet test` green; smoke test (`--smoke-scan`) still passes.
## Tests required
Existing suites stay green (UI is CSS/TSX-only; `dotnet test` unaffected except smoke asset resolution). Manual owner walkthrough is the visual gate.
## How to run / test it (exact commands, what the owner should see)
```powershell
cd web; npm run build; cd ..
dotnet run --project Ballast.Desktop        # window; toggle in sidebar footer
dotnet run --project Ballast.Desktop -- --web
dotnet test
```
## Risks / notes
- Hardcoded colors outside tokens.css are the likely source of dark-mode bugs — task 1 exists to flush them out; do it first, not last.
- "Modern" is subjective: the owner walkthrough decides; treat feedback as fix-now if small, backlog/slice if structural.
- The suggestions restructure touches queue-wired UI — keep semantics untouched: unchecked-by-default (decision 12), rule-carried risk + server-side protected flag (decision 60), confirm-header flow unchanged. It must not read as license to rework other views' layout.
- Dark category colors that lose distinctness (e.g. code vs. archives) matter more than decorative polish — data color is decision 48's principle.
## Done notes
- Changed: `web/src/tokens.css` (full light + dark palettes incl. dark threshold/risk/category variants, elevation, overlay, motion tokens); `web/index.html` (pre-paint inline theme script reading `localStorage['ballast-theme']`); `web/src/Sidebar.tsx` (footer light/dark toggle with sun/moon icons, follows `prefers-color-scheme` until pinned); `web/src/SuggestionsTab.tsx` (Safe/Review/Risky sections with totals header, group header at top with badge/count/total/[Add checked], groups + items bytes-desc client-side); `web/src/index.css` (modernization pass, states/transitions, no hardcoded colors, narrow-window rules); `Ballast.Desktop/Program.cs` (`SetMinSize(560, 400)`); `web/src/StatsTab.tsx` (+Risk/Actions header columns matching rows); `web/src/QueueView.tsx` (`.results-table` class); `web/src/icons.tsx` (+Sun/Moon); docs: `ui-design.md`, `repo-map.md`.
- Deviations from slice: none in scope. Detail: at ≤719px the tables drop the optional Modified / Source-scan columns (and log rows collapse to one column) instead of shrinking/overlapping; header/Risk column mismatch in StatsTab was fixed as part of the overlap/clipping pass. `--accent-text` token added so link/text accent stays AA in dark while solid buttons keep white-on-accent.
- Run it: `cd web; npm run build; cd ..` then `dotnet run --project Ballast.Desktop` (window, toggle in sidebar footer) or `dotnet run --project Ballast.Desktop -- --web`; `dotnet test` → 260 passed / 6 skipped integration (168 Core, 80 WebApi, 8 Desktop, 4 integration); smoke: `dotnet run --project Ballast.Desktop -- --smoke-scan <dir>` → exit 0.
- Known issues / shortcuts: owner visual walkthrough (both themes, 560×400 + icon-rail breakpoint, suggestions restructure) is still pending — not runnable from the coding session; no runtime layout check beyond the CSS rules above. Photino window clamp (`SetMinSize`) compiles against the shipped assembly but was not interactively dragged to verify.
- Impacts later slices: slice 30 QA checklist should include both-theme contrast sweep, theme persistence across reload/window restart, no-flash first paint, suggestions section ordering/headers, and 560×400 resize clamp. Theme preference key is `localStorage['ballast-theme']` values `light`/`dark`. No API/DTO changes.
