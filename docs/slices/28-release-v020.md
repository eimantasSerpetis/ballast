# Slice 28: Release v0.2.0 (React UI)
Effort: medium (workflow rework + owner verification gate; replaces cancelled slices 17–18)
## Goal
Ship the React-cutover app as v0.2.0 through the tag-triggered release workflow, behind an explicit owner verification gate.
## Depends on
Slices 20–27 and 29–35 all done (order per decisions 77 and 79; 26 shipped nothing on its NO-GO verdict — decision 63 records it). Slices 33–35 fix the findings of the first owner walkthrough (decisions 79–82); only the re-walk of the failed items remains as this slice's gate.
## Scope (in)
- Owner verification gate (before tagging): the owner re-walks the items tagged `Re-walk after slice NN` and the still-unchecked sections J, L, O in `docs/qa-checklist.md` on the published win-x64 build (first full walkthrough done 2026-12-29; findings triaged in decisions 79–82 → slices 33–35). Small cosmetics found in the re-walk are fixed inside this slice; anything larger becomes a slice before the tag.
- `.github/workflows/release.yml` rebuild:
  - Build web UI (`npm ci && npm run build`) → publish `Ballast.Desktop` (win-x64 single-file, self-contained, untrimmed) → smoke-test the publish output via `--smoke-scan` → zip → GitHub release with auto notes.
  - Other RIDs: compile-only where the host builds (record which), same policy as the old workflow.
- `CHANGELOG.md` (decision 68): hand-written, user-facing v0.2.0 section summarizing the React cutover era (slices 19–30) — what the app does now, safety model, how to get it. Not a commit log.
- README refresh (decision 68): run instructions (exe / `--web`), requirements (WebView2 Evergreen runtime — confirmed in slice 27), a roadmap section (near-term: MFT fast scan, treemap React port, duplicate finder; later: see `docs/scope.md`). Screenshot candidate stays parked in backlog.
- Tag `v0.2.0` once the gate passes; watch the workflow to a green release.
## Out of scope
New features; anything failing the walkthrough becomes a slice before this one, not inside it; auto-update.
## Tasks (ordered, concrete)
1. Rework `release.yml` for the desktop-shell build path.
2. Local dry run: publish + smoke locally, verify zip contents.
3. Owner verification gate (qa-checklist on the published exe); fix round.
4. Write `CHANGELOG.md`; refresh README (instructions + roadmap).
5. Tag `v0.2.0`; watch the release run.
## Acceptance criteria (testable)
- Pushing `v0.2.0` produces a green run: win-x64 zip attached to a GitHub release, smoke test passed, auto notes generated.
- The downloaded exe passes the owner's `docs/qa-checklist.md` walkthrough.
- `CHANGELOG.md` carries a complete v0.2.0 section; README run instructions verified against the released exe; roadmap section present.
## Tests required
Existing suites; smoke test in the workflow; manual owner gate.
## How to run / test it (exact commands, what the owner should see)
```powershell
cd web; npm run build; cd ..
dotnet publish Ballast.Desktop -c Release -r win-x64    # the artifact the workflow ships
# tag: git tag v0.2.0; git push origin v0.2.0 → gh run watch
```
## Risks / notes
- If the release workflow was made inert in slice 25, this slice re-enables and rebuilds it — don't resurrect the Ballast.App job.
- Check the release asset size (self-contained ASP.NET host is bigger than the old Avalonia exe; that's accepted — decision 8 fallback stands).
- Published output carries inert sidecar files (`.pdb`, `deps.json`, `web.config` — slice 27 note); default: zip the exe plus anything the smoke test proves required, not the dead weight.
## Done notes (left empty; the coding agent fills this in using the format in AGENTS.md)
- Changed:
- Deviations from slice:
- Run it:
- Known issues / shortcuts:
- Impacts later slices:
