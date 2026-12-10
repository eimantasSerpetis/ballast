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
- Changed:
- Deviations from slice:
- Run it:
- Known issues / shortcuts:
- Impacts later slices:
