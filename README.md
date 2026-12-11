# Ballast

Free, open-source Windows-first disk analyzer with WinDirStat-style size tree and treemap views, and safe, review-before-delete cleanup suggestions.

## Download & run (no install, no admin)

1. Grab the latest release from [GitHub Releases](../../releases): download the zip for your platform (e.g. `Ballast_win-x64.zip`) and extract it anywhere.
2. Run the executable inside — `Ballast.exe` on Windows. **No administrator rights and no .NET installation are required**; the exe is self-contained.
3. Ballast never writes next to the exe: settings and the deletion action log live in `%LOCALAPPDATA%\Ballast`.

Platform notes:

- **Windows 10+ (x64)** is the primary, owner-tested platform.
- **Linux (x64)** and **macOS (Apple silicon `osx-arm64`, Intel `osx-x64`)** artifacts are compile-only: they are built by CI but are *not tested* by the maintainer — treat them as experimental. The macOS builds are unsigned; Gatekeeper may block the first launch (right-click → Open, or `xattr -d com.apple.quarantine Ballast`). On Linux the executable is named `Ballast`.
- The Recycle Bin / Trash integration (safe delete + undo) is Windows-only; on other platforms Ballast scans and reports only.

## Build

```powershell
dotnet build
dotnet test
```

Requires the .NET 10 SDK (pinned in `global.json`).

The real-shell Recycle Bin round trip (delete → bin destination → restore) is an
opt-in, destructive-safe integration test that only touches temp directories it
creates itself:

```powershell
$env:BALLAST_TEST_TRASH="1"; dotnet test tests/Ballast.IntegrationTests
```

CI runs it on every push (`windows-latest`).

## Run

```powershell
dotnet run --project Ballast.Cli   # headless CLI (banner only in skeleton)
dotnet run --project Ballast.App   # Avalonia desktop app
```

See `AGENTS.md` for the full command reference and `docs/` for architecture, decisions, and the slice plan.

## Release

Tag-triggered: pushing a tag (`git tag v0.1.0 && git push origin v0.1.0`) builds self-contained single-file executables for `win-x64`, `linux-x64`, `osx-arm64`, and `osx-x64` in GitHub Actions, smoke-tests the Windows build (launch + fixture scan + no-writes-beside-exe), and publishes a GitHub release with one zip per platform and auto-generated notes. Local check: `dotnet publish Ballast.App -c Release -r win-x64`.
