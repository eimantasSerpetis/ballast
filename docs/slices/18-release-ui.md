# Slice 18: Release v0.2.0 (UI rework)
Effort: low

## Goal
Ship the UI-reworked app as v0.2.0 through the existing tag-triggered release workflow.

## Depends on
Slice 17 (owner sign-off).

## Scope (in)
- Confirm CI green on `main` after slices 15–17.
- README touch-up only if the rework changed documented behavior (add an honest "What's new" line: reworked home screen, determinate volume-scan progress, responsive layout).
- Push tag `v0.2.0` (v0.1.0 is the current latest release).
- Watch the release workflow (per-RID zips, win-x64 smoke test); if it fails: read log, fix, re-tag — max 2 attempts, then report honestly.
- Verify the GitHub release: artifacts downloadable, auto notes present; spot-check the win-x64 zip (exe launches, `--smoke-scan` passes).
- Record the release URL in Done notes.

## Out of scope
Code changes beyond release plumbing/README. MFT (slice 11) proceeds after this.

## Tasks (ordered, concrete)
1. Verify CI green on `main`; sanity-check `git tag -l` (expect v0.1.0 only).
2. README "What's new" line if applicable.
3. `git tag v0.2.0` then `git push origin v0.2.0`.
4. `gh run watch` the release workflow to completion.
5. Verify the release page; download + spot-check the win-x64 zip (`--smoke-scan <temp dir>` exits 0).
6. Done notes + release URL; commit any README change as `Slice 18: Release v0.2.0`, push, watch CI.

## Acceptance criteria (testable)
- GitHub release "Ballast v0.2.0" published with per-RID zips.
- Workflow log shows the win-x64 smoke test passed.
- Downloaded win-x64 exe launches and `--smoke-scan` exits 0.

## Tests required
None new; the release workflow's smoke test is the gate.

## How to run / test it (exact commands)
```powershell
dotnet publish Ballast.App -c Release -r win-x64   # sanity build first
git tag v0.2.0
git push origin v0.2.0
gh run watch
```

## Risks / notes
- Never move or overwrite a published tag: if the release fails after tagging, fix forward and cut v0.2.1 instead.
- The workflow already smoke-tests win-x64 and builds all RIDs (slice 10).

## Done notes (left empty; the coding agent fills this in using the format in AGENTS.md)
- Changed:
- Deviations from slice:
- Run it:
- Known issues / shortcuts:
- Impacts later slices:
