# Slice 11: NTFS MFT fast scan (optional, admin)
Effort: high (post-MVP; Windows-only, low-level)

## Goal
An opt-in, admin-elevated fast scan mode that reads the NTFS MFT directly instead of enumerating directories — dramatically faster on large system drives.

## Depends on
Slices 15–16 (UI rework — home/target screen, responsive shell, determinate full-volume progress; decision 50). The elevation toggle lands on the reworked home screen, and the MFT scanner must feed the same `ScanProgress` model — the UI's % will simply move faster (decision 45). Slice 10 (packaging) remains a precondition via that chain.

## Scope (in)
- Windows-only `MftScanner` in `Ballast.Platform`: read MFT records via `DeviceIoControl` with `FSCTL_ENUM_USN_DATA` (approach to be verified via a technical spike against current Microsoft docs before coding; record findings in `decisions.md`)
- Path reconstruction from USN records + parent FRNs; handle orphaned records (unresolvable parents) by counting them under a synthetic "unresolved" node
- Build the same `SizeTree` contract as the normal scanner; same reparse-point recording semantics (hardlinks: same double-count limitation as normal scan — documented)
- Elevation UX: "Fast mode (admin)" toggle on the target screen; when not elevated, offer restart-with-elevation or fall back silently to normal scan (user choice, remembered setting)
- Consistency check command: `ballast scan --fast --verify` runs both scanners and diffs totals

## Out of scope
Other filesystems, non-Windows, sparse-file special casing, hardlink-aware accounting (backlog).

## Tasks (ordered, concrete)
1. Spike: verify MFT/USN access approach with current docs; record in decisions.md
2. Record enumeration + size extraction
3. Path reconstruction + orphan handling
4. SizeTree contract conformance + tests against a generated fixture volume (VHD if practical)
5. Elevation toggle + fallback UX
6. `--verify` diff command + owner comparison run on C:\
7. Done notes

## Acceptance criteria (testable)
- On the owner's system drive: fast scan completes ≥5–10× faster than normal scan
- `--verify` totals match normal scan within documented tolerance (same total bytes; inaccessible-entry counts documented)
- Without elevation the app runs identically (normal scan, no prompts beyond the initial choice)

## Tests required
Fixture-volume tests for record parsing and path reconstruction; consistency diff tests. Real MFT reads are owner-verified (admin tests never run in CI).

## How to run / test it (exact commands)
```powershell
dotnet run --project Ballast.Cli -- scan C:\ --fast --verify
dotnet run --project Ballast.App     # toggle Fast mode (admin) on target screen
```

## Risks / notes
- Heaviest technical slice in the project; the spike is mandatory before implementation.
- MFT reads need admin and can be slow on first pass; benchmark and record.
- This slice is skippable without harming any other feature.

## Done notes
- Changed:
- Deviations from slice:
- Run it:
- Known issues / shortcuts:
- Impacts later slices:
