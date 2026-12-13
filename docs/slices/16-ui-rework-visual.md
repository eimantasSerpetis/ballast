# Slice 16: UI rework — progress & visual polish
Effort: medium (progress logic is VM-level and unit-testable; the rest is styling)

> **FROZEN — decision 51.** Do not start this slice until the slice-19 React prototype verdict is recorded in `docs/decisions.md`. On GO, this slice is rewritten for the React cutover; on NO-GO, it runs as-is.

## Goal
Determinate progress for full-volume scans (decision 45), a restyled progress screen, data-colored UI (threshold bars, category dots, risk badges, tab badges), inline icons, thinner treemap borders, and actionable empty states.

## Depends on
Slice 15.

## Scope (in)
- Determinate progress: when the scan target is a volume root, `ProgressViewModel` receives the volume's used-bytes denominator (from existing drive enumeration) and exposes a `Fraction` (0–0.99 during the scan, 1.0 on the final snapshot); `ProgressView` renders a determinate bar with a % label. Folder scans / unknown denominator → indeterminate bar + counters (unchanged). No `ScanProgress`/scanner contract change — the ratio is computed in the VM from bytes already reported.
- `ProgressView` restyle: single card — title, large % (or "Scanning…" when indeterminate), colored bar, counters row (files, size, elapsed, rate, ETA), current path, skipped chip with expandable details.
- Treemap: folder tile outlines 1px (thinner than slice 09); focus outline stays 2px; tooltip shows name, size, % of parent, category (verify; extend if missing).
- Tab badges: Suggestions tab header shows item count + reclaimable total; Queue tab header shows queue count (both live).
- Category color dots on Tree rows and chips on Largest rows (reuse `TreemapPalette`/`ExtensionCategory`).
- Risk badge colors (safe=green, review=amber, risky=red) consistent across Suggestions and Queue.
- Inline vector icons (PathIcon resources: new-scan, re-scan, warning, folder, drive) — no new packages.
- Actionable empty states per `docs/ui-design.md` (empty folder, no suggestions, empty queue).
- Colors as theme-aware XAML brush resources with light/dark variants — no hardcoded hex in code-behind.

## Out of scope
MFT (11), AI, sunburst, localization, theming overhaul, any new visualization type.

## Tasks (ordered, concrete)
1. `ProgressViewModel`: denominator + `Fraction` + %-text logic; unit tests (cap at 99, final = 100, zero/unknown denominator → indeterminate, folder scan → indeterminate).
2. Wire the denominator at scan start (`ShellViewModel`/`MainViewModel`) when the target is a drive root.
3. `ProgressView.axaml` restyle per wireframe.
4. `TreemapControl`: folder border pen width 1; tooltip completeness check/extension.
5. Tab badge VM properties + `MainView.axaml` tab headers; category dots/chips in Tree/Largest templates; icon resource dictionary; empty-state texts.
6. Update `docs/repo-map.md`, fill Done notes, commit `Slice 16: UI rework — progress & visual polish`, push, watch CI.

## Acceptance criteria (testable)
- Full-volume scan: the bar rises smoothly with a % label, never exceeds 99 before completion, shows 100% at the end; folder scan: indeterminate bar; both keep the existing counters, rate, ETA and cancel behavior.
- Cancel mid-scan still keeps partial results.
- Treemap folder borders are visibly thinner than in slice 09; tooltips contain name, size, % of parent, category.
- Suggestions/Queue tab headers show live counts; adding to the queue updates the badge without a tab switch.
- Tree/Largest rows show category color; every empty state shows its new actionable text.
- `dotnet build` zero warnings; `dotnet test` green.

## Tests required
`Ballast.App.Tests`: `Fraction` logic (cases above), tab-badge updates, empty-state texts. No Core/scanner changes → no new Core tests.

## How to run / test it (exact commands)
```powershell
dotnet test
dotnet run --project Ballast.App
# full-drive scan: watch % climb to 100; folder scan: indeterminate bar;
# treemap: thinner borders; tabs: live badges
```

## Risks / notes
- The used-bytes denominator includes inaccessible data, so the raw ratio can asymptote below 100 — the 99% cap + final 100% handles this by design (decision 45).
- No `ScanProgress` schema change; MFT (slice 11) later feeds the same model — its % will simply move fast.

## Done notes (left empty; the coding agent fills this in using the format in AGENTS.md)
- Changed:
- Deviations from slice:
- Run it:
- Known issues / shortcuts:
- Impacts later slices:
