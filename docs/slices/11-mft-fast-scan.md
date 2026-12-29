# Slice 11: NTFS MFT fast scan (optional, admin) — React-era reslice
Effort: high (Windows-only, low-level; heaviest technical slice in the project — mandatory spike before coding)
> Resliced 2026-12-16 for the React cutover (the Avalonia-era version referenced removed `Ballast.App`).
> **Parked per decision 65**: execute only after the v0.2.0 release (slice 28). Owner-requested feature.
## Goal
An opt-in, admin-elevated fast scan mode that reads the NTFS MFT directly instead of enumerating directories — dramatically faster on large system drives.
## Depends on
Release v0.2.0 (slice 28) done. Engine work lands in `Ballast.Platform` + `Ballast.Core` and is CLI-verifiable; no UI dependency.
## Scope (in)
- Windows-only `MftScanner` in `Ballast.Platform`: read MFT records via `DeviceIoControl` with `FSCTL_ENUM_USN_DATA` (approach to be verified via a technical spike against current Microsoft docs before coding; record findings in `decisions.md`)
- Path reconstruction from USN records + parent FRNs; handle orphaned records (unresolvable parents) by counting them under a synthetic "unresolved" node
- Build the same `ScanReport`/`SizeNode` tree contract as the normal scanner; same reparse-point semantics — recorded, never followed, zero-size flagged (decisions 7/27); hardlinks: same double-count limitation as the normal scan, documented
- CLI first: `ballast scan <path> --fast` (admin required) and `--fast --verify` (runs both scanners, diffs totals)
- Elevation: CLI documents it; if not elevated, refuse with an explanatory message and offer normal scan
## Out of scope
- **UI integration is a separate later slice**: a "Fast scan (admin)" affordance in the React shell (sidebar or bottom bar near the scan button), elevation prompt/restart flow, remembered preference — needs its own slice because the React shell has no settings surface yet (decision 58)
- Other filesystems, non-Windows, sparse-file special casing, hardlink-aware accounting (backlog)
## Tasks (ordered, concrete)
1. Spike: verify MFT/USN access approach with current docs; record in decisions.md
2. Record enumeration + size extraction
3. Path reconstruction + orphan handling
4. `ScanReport`/`SizeNode` contract conformance + tests against a generated fixture volume (VHD if practical)
5. CLI `--fast` / `--fast --verify` wiring + elevation refusal message
6. `--verify` diff run on the owner's C:\; benchmark vs. normal scan; Done notes
## Acceptance criteria (testable)
- On the owner's system drive: fast scan completes ≥5–10× faster than normal scan
- `--verify` totals match normal scan within documented tolerance (same total bytes; inaccessible-entry counts documented)
- Without elevation the CLI refuses cleanly and the normal scan is unaffected
## Tests required
Fixture-volume tests for record parsing and path reconstruction; consistency diff tests. Real MFT reads are owner-verified (admin tests never run in CI).
## How to run / test it (exact commands)
```powershell
dotnet run --project Ballast.Cli -- scan C:\ --fast --verify
```
## Risks / notes
- The spike is mandatory before implementation; don't bet on paper.
- MFT reads need admin and can be slow on first pass; benchmark and record.
- This slice is skippable without harming any other feature; the UI integration slice can be skipped too — CLI remains the entry point.
## Done notes (left empty; the coding agent fills this in using the format in AGENTS.md)
- Changed:
- Deviations from slice:
- Run it:
- Known issues / shortcuts:
- Impacts later slices:
