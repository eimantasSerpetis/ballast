# Slice 17: UI verification round (owner-driven)
Effort: low (fix session driven by owner findings; no new features)

## Goal
The owner verifies the reworked UI end-to-end on a real published build; the coding agent fixes what's broken. This slice is the gate before release v0.2.0.

## Depends on
Slice 16.

## Scope (in)
- Local publish: `dotnet publish Ballast.App -c Release -r win-x64` → hand the single exe to the owner with the checklist below.
- Owner walks the checklist against real drives and reports issues.
- In-session fixes: bugfixes only. Anything that is a new feature or redesign goes to `docs/backlog.md` instead.
- Re-verification of fixed items; owner sign-off recorded in Done notes.

## Out of scope
New features, redesign beyond fixes, MFT (11), release tagging (slice 18).

## Owner checklist
1. Home: quick-target chips scan the correct folders; missing known folders render no chip.
2. Home: double-click a drive scans it; recents update and persist after app restart (max 5).
3. Full-drive scan: % climbs and hits 100 at the end; folder scan shows the indeterminate bar; cancel keeps partial results.
4. Main window: two-click sidebar scan works; the queue-guard dialog appears only with queued items; the queue survives the rescan.
5. Small window (~560×400): nothing clipped; sidebar slim strip works; breadcrumb dropdown; tabs scroll.
6. Header summary numbers match the scan; skipped badge expands/collapses.
7. Treemap: thinner borders, complete tooltips, zoom/breadcrumb/keyboard nav intact.
8. Suggestions → queue → review → delete (**only on a self-created temp folder**) → undo.
9. Light and dark system themes both look right (no invisible or low-contrast elements).

## Tasks (ordered, concrete)
1. Publish + hand over the exe and checklist.
2. Collect owner findings; triage into fixes vs backlog.
3. Fix, add regression unit tests per fix, re-verify with the owner; update `docs/repo-map.md` if structure changed.
4. Fill Done notes including an explicit `Owner sign-off:` line; commit `Slice 17: UI verification round`, push, watch CI.

## Acceptance criteria (testable)
- Every checklist item is checked off, or its issue is fixed and re-verified.
- Done notes contain an explicit "Owner sign-off:" line.
- `dotnet build` zero warnings; `dotnet test` green (including regression tests for fixes).

## Tests required
One regression unit test per fixed bug; no new suites.

## How to run / test it (exact commands)
```powershell
dotnet publish Ballast.App -c Release -r win-x64
& "Ballast.App\bin\Release\net10.0\win-x64\publish\Ballast.App.exe"
```

## Risks / notes
- Checklist step 8 (delete/undo) must run only on a self-created temp folder — never real user data.
- If the owner finds structural issues, slice 18 is blocked until they are fixed — that is the point of this gate.

## Done notes (left empty; the coding agent fills this in using the format in AGENTS.md)
- Changed:
- Deviations from slice:
- Run it:
- Known issues / shortcuts:
- Impacts later slices:
