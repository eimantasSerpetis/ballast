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
## Done notes
- Changed: deleted `Ballast.App/` (incl. `Properties/PublishProfiles/*.pubxml`) and `tests/Ballast.App.Tests/` from disk; `Ballast.slnx` updated (App + App.Tests removed); `Directory.Packages.props` dropped the now-unused Avalonia `PackageVersion` block (decision 6 line is historical — nothing references it); `.github/workflows/release.yml` replaced with an inert placeholder (`publish` job `if: false` + a clear comment that slice 28 rebuilds it; tag pushes are accepted, no artifacts, no release); `ci.yml` untouched — it never built the App (verified); docs updated: `docs/repo-map.md` (App/App.Tests/PublishProfiles/IUiDispatcher entries removed, WebApi.Tests noted as the ported-coverage home, release.yml line, current state), `docs/architecture.md` (Avalonia removed from versions/projects, WebApi described as the presentation backend, packaging noted as paused until slice 27/28, data-flow line and smoke wording de-Avalonia'd), `AGENTS.md` (removed `Run app` + publish lines, added release-is-inert note, dropped `+ Avalonia` from the header line).
- Deviations from slice: none. (`Directory.Packages.props` cleanup is implied by removing the App; no new decisions recorded — decision 57 already records the Avalonia retirement.)
- Run it: `dotnet build` → 0 warnings / 0 errors; `dotnet test` → 258 passed (168 Core, 80 WebApi, 10 Integration with 3 real-path skips); `BALLAST_TEST_TRASH=1` → 7 passed incl. the trash round trip; `Test-Path ./Ballast.App` → False.
- Known issues / shortcuts: none. Release capability is intentionally paused — the skipped `publish` job in `release.yml` must NOT be re-enabled until slice 28 rebuilds the workflow for the v0.2.0 React release.
- Impacts later slices: `--smoke-scan` headless arg is gone with the App (slice 28's release smoke test needs a WebApi-based equivalent); `IUiDispatcher` (declared in App) is gone — nothing else referenced it; slice 27 (desktop shell) defines whatever shell/packaging it needs; slice 28 rebuilds `release.yml` from scratch.
