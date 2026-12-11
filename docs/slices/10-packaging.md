# Slice 10: Packaging & release
Effort: medium

## Goal
One-command portable release: single-file self-contained executables produced by CI on tags, starting with win-x64.

## Depends on
Slices 01–09 (all MVP features).

## Scope (in)
- Publish profiles: self-contained single-file per RID (`win-x64` primary; `linux-x64`, `osx-arm64`, `osx-x64` jobs added to CI)
- Trimming: enable, then a launch smoke test in CI (trimmed exe starts, scans a tiny fixture, renders UI headlessly where possible); if it fails, fall back to untrimmed and record in `decisions.md` (decision 8)
- Tag-triggered GitHub Actions release: artifacts zipped per RID, release notes generated
- README: download/run instructions, no-admin-required note
- AGENTS.md Commands: publish command filled in
- Verify app data writes to `%LOCALAPPDATA%\Ballast` (not next to the exe)

## Out of scope
Auto-update (parked), code signing, winget/store distribution.

## Tasks (ordered, concrete)
1. win-x64 publish profile + local launch smoke test (owner runs exe on a clean machine path)
2. Trimming experiment + decision record
3. Release workflow on tags
4. Linux/macOS publish jobs (compile-and-publish only, no owner testing)
5. README + Done notes

## Acceptance criteria (testable)
- Pushing a tag produces a GitHub release with downloadable artifacts
- `Ballast_win-x64.zip` → extract → run `Ballast.exe` on a machine without .NET installed → full app works
- Trimmed exe launches and scans (or fallback recorded)
- No files written next to the exe

## Tests required
CI smoke test of the published exe (tiny fixture scan). Manual owner check for the rest.

## How to run / test it (exact commands)
```powershell
dotnet publish Ballast.App -c Release -r win-x64   # local check
git tag v0.1.0 && git push origin v0.1.0           # triggers release build
```

## Risks / notes
- Single-file + Avalonia + trimming can produce reflection failures; smoke test before shipping, fallback documented.
- macOS x64/arm64: dual artifacts, owner-untested — label clearly in README.

## Done notes
- Changed: `Ballast.App.csproj` — self-contained single-file publish shape, `IncludeNativeLibrariesForSelfExtract` (Avalonia's Skia/GLES/HarfBuzz go inside the exe), `DebugType=embedded` while publishing (release zip ships only the exe; the Skia/HarfBuzz native PDBs alone would add ~100 MB); new `Ballast.App/Properties/PublishProfiles/{win-x64,linux-x64,osx-arm64,osx-x64}.pubxml`; `Ballast.App/Program.cs` gained a hidden `--smoke-scan <dir>` headless path (real Core+Platform scanner, exit 0/2, no UI, writes nothing); new `.github/workflows/release.yml` (tag `v*` → matrix publish win-x64/linux-x64/osx-arm64/osx-x64, `dotnet test` + smoke only on windows, one zip per RID, `gh release create --generate-notes`); `README.md` download/run/release sections (no-admin note, macOS unsigned/untested labels, Windows-only trash); `AGENTS.md` publish command filled in; `docs/decisions.md` #44; `docs/repo-map.md`.
- Deviations from slice: (1) Trimming could not even be launch-tested — `dotnet publish` fails on trim-analysis errors (IL2026 System.Text.Json reflection in `ActionLog`/`RuleSetLoader`/`SettingsStore`, IL2050 COM interop in `TrashInterop`), so the pre-agreed fallback (decision 8) applies: untrimmed single file, recorded as decision #44 with a backlog entry for the proper source-gen-JSON fix. (2) "Smoke test scans a tiny fixture": the App exe has no headless UI mode, so the smoke scan is a `--smoke-scan` arg on the published exe (exercises the trimmed... untrimmed bundle's Core+Platform scan path end-to-end); GUI rendering is smoke-tested as "window comes up and stays alive 12 s" — no UI automation. (3) Release zips contain exactly one executable (`Ballast.exe` on Windows, `Ballast` on unix — renamed from `Ballast.App(.exe)` to match the acceptance criterion).
- Run it: `dotnet publish Ballast.App -c Release -r win-x64` → `Ballast.App/bin/Release/net10.0/win-x64/publish/Ballast.App.exe` (104 MB single file). Verified locally: `--smoke-scan <fixture>` → exit 0 (missing dir → 2); GUI launch alive after 12 s, publish dir byte-identical afterwards (nothing written beside the exe); app data in `%LOCALAPPDATA%\Ballast`. Release verified live: `git tag v0.1.0 && git push origin v0.1.0` → release run green (all 4 RIDs published), GitHub release `Ballast v0.1.0` with `Ballast_win-x64.zip`/`linux-x64`/`osx-arm64`/`osx-x64`; downloaded + extracted the win zip (contains exactly `Ballast.exe`) and its `--smoke-scan` exits 0.
- Known issues / shortcuts: no `dotnet test` on linux/mac release jobs (compile-and-publish only, per slice task 4); re-pushing an existing tag uploads zips with `--clobber` but does not regenerate notes; macOS artifacts unsigned (Gatekeeper note in README); `--smoke-scan` returns exit codes only (WinExe has no attached console); the first release run failed because the `release` job had no git checkout for `gh` (fixed same session, tag re-pointed and re-run green — CI watched per AGENTS rule, 2-attempt cap respected).
- Impacts later slices: `--smoke-scan <dir>` on `Ballast.App` is a reserved CLI surface — keep it working; the release workflow smoke test depends on it. Trimming rework is backlog item ("trim-safe JSON"); if anyone re-enables `PublishTrimmed`, the release smoke test in `release.yml` is the gate. All publish shape settings live in `Ballast.App.csproj`, so `-r <rid>` and the pubxml profiles always produce identical output.
