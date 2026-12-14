# Slice 25: Retire Ballast.App (Avalonia)
Effort: low (deletion + docs; no new logic; slice 24 already ported the test coverage)
## Goal
Remove the Avalonia app and its tests now that the web UI covers all flows with ported coverage; keep CI green and docs accurate.
## Depends on
Slice 24 (queue/delete coverage ported to `tests/Ballast.WebApi.Tests` — verify its Done notes before starting).
## Scope (in)
- Remove `Ballast.App` and `tests/Ballast.App.Tests` from the solution and disk; remove `Ballast.App/Properties/PublishProfiles/`.
- `Ballast.slnx` updated; any solution-wide references to the App cleaned (CLI smoke paths that don't involve the App stay).
- `.github/workflows/release.yml`: make the App publish job inert (skip with a clear comment) so the file stays valid until slice 28 rebuilds it. CI (`ci.yml`) must be unaffected (it never built the App? verify; if it did, drop that step).
- Docs: `docs/repo-map.md` (drop App sections, note App.Tests coverage now lives in WebApi.Tests), `docs/architecture.md` (remove Avalonia sections; describe WebApi as the presentation backend), `AGENTS.md` Commands section (remove `dotnet run --project Ballast.App` and the App publish line; the web walkthrough commands already exist).
- Verify `dotnet build` / `dotnet test` green Node-free; CI green.
## Out of scope
Webview shell (27), release workflow rework beyond neutralizing the App job (28), any web/ changes.
## Tasks (ordered, concrete)
1. Delete projects/profiles; update `Ballast.slnx`.
2. Neutralize the App job in `release.yml`.
3. Docs updates (repo-map, architecture, AGENTS.md commands).
4. Build/test/CI verification; Done notes.
## Acceptance criteria (testable)
- `dotnet build` and `dotnet test` green with no `Ballast.App` on disk; CI green.
- Grep: no references to `Ballast.App` in `*.slnx`, `*.csproj`, `*.yml`.
- `gh run watch` on the pushed commit finishes green.
## Tests required
Existing suites only (this slice removes code and coverage that slice 24 replaced).
## How to run / test it (exact commands, what the owner should see)
```powershell
dotnet build; dotnet test    # green, Node-free
Test-Path .\Ballast.App      # False
```
## Risks / notes
- Release capability is intentionally paused until slice 27/28 — record that in Done notes so nobody "fixes" the skipped job.
- If anything in Core references the App (it shouldn't — dependency direction is App→Core), fix the direction, don't hack.
## Done notes (left empty; the coding agent fills this in using the format in AGENTS.md)
- Changed:
- Deviations from slice:
- Run it:
- Known issues / shortcuts:
- Impacts later slices:
