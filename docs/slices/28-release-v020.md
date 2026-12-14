# Slice 28: Release v0.2.0 (React UI)
Effort: medium (workflow rework + owner verification gate; replaces cancelled slices 17–18)
## Goal
Ship the React-cutover app as v0.2.0 through the tag-triggered release workflow, behind an explicit owner verification gate.
## Depends on
Slices 20–27 all done (26 ships nothing on a NO-GO verdict, but its decision must be recorded first).
## Scope (in)
- Owner verification gate (before tagging): the owner walks the published win-x64 build against the `docs/ui-design.md` checklist — scan, results tabs, queue, delete-all with confirmation, undo, history, `--web` mode. Fix session for what's broken (small fixes in this slice; larger ones become new slices before the tag).
- `.github/workflows/release.yml` rebuild:
  - Build web UI (`npm ci && npm run build`) → publish `Ballast.Desktop` (win-x64 single-file, self-contained, untrimmed) → smoke-test the publish output via `--smoke-scan` → zip → GitHub release with auto notes.
  - Other RIDs: compile-only where the host builds (record which), same policy as the old workflow.
- README refresh: run instructions (exe / `--web`), requirements (WebView2/Evergreen note if the spike chose WebView2), screenshot candidate parked in backlog.
- Tag `v0.2.0` once the gate passes; watch the workflow to a green release.
## Out of scope
New features; anything failing the walkthrough becomes a slice before this one, not inside it; auto-update.
## Tasks (ordered, concrete)
1. Rework `release.yml` for the desktop-shell build path.
2. Local dry run: publish + smoke locally, verify zip contents.
3. Owner verification gate; fix round.
4. README refresh; tag `v0.2.0`; watch the release run.
## Acceptance criteria (testable)
- Pushing `v0.2.0` produces a green run: win-x64 zip attached to a GitHub release, smoke test passed, auto notes generated.
- The downloaded exe passes the owner's `docs/ui-design.md` walkthrough.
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
## Done notes (left empty; the coding agent fills this in using the format in AGENTS.md)
- Changed:
- Deviations from slice:
- Run it:
- Known issues / shortcuts:
- Impacts later slices:
