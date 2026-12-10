# Ballast

Free, open-source Windows-first disk analyzer with WinDirStat-style size tree and treemap views, and safe, review-before-delete cleanup suggestions.

## Build

```powershell
dotnet build
dotnet test
```

Requires the .NET 10 SDK (pinned in `global.json`).

## Run

```powershell
dotnet run --project Ballast.Cli   # headless CLI (banner only in skeleton)
dotnet run --project Ballast.App   # Avalonia desktop app
```

See `AGENTS.md` for the full command reference and `docs/` for architecture, decisions, and the slice plan.
