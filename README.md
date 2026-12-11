# Ballast

Free, open-source Windows-first disk analyzer with WinDirStat-style size tree and treemap views, and safe, review-before-delete cleanup suggestions.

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
