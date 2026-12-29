<p align="center">
  <img src="docs/brand/ballast-logo.svg" alt="Ballast logo" width="360" />
</p>

# Ballast

See exactly where your disk space went, then safely reclaim it — a free, open-source, Windows-first disk analyzer with cleanup suggestions.

<!-- Screenshot placeholder: app screenshots are planned and parked in docs/backlog.md. -->

## Download & run (no install, no admin)

1. Grab the latest release from [GitHub Releases](../../releases): download `Ballast_win-x64.zip` and extract it anywhere.
2. Run `Ballast.Desktop.exe`. **No administrator rights and no separate .NET installation are required** — the executable is self-contained and portable.
3. Ballast never writes next to the executable: settings, scan history, the cleanup queue and the deletion action log live in `%LOCALAPPDATA%\Ballast`.

### Run modes

- **Window mode (default):** double-click `Ballast.Desktop.exe` for the native desktop window.
- **Browser mode:** run `Ballast.Desktop.exe --web`; it prints a loopback-only address (`http://127.0.0.1:5155`) that you can open in any browser. Only your own machine can connect.

### Requirements

- Windows 10 or later (x64).
- Microsoft Edge WebView2 Evergreen Runtime (preinstalled on Windows 11 and almost all up-to-date Windows 10 systems; if it is missing, install it from Microsoft).

## Safety model

Ballast is built around a few simple promises:

- **Scanning is read-only.** Looking at a drive or folder never changes, moves or deletes anything.
- **Nothing is deleted without your explicit confirmation.** Every delete goes through a dry-run review that shows the total size and item count first.
- **Recycle Bin by default.** Items are moved to the Recycle Bin; permanent deletion requires an extra, separate confirmation.
- **Protected locations stay protected.** Windows, Program Files, your user profile roots and similar system locations cannot be queued or deleted by rules, suggestions or the app.
- **Everything is logged.** Every deleted, restored or failed item is written to a local action log in `%LOCALAPPDATA%\Ballast`, and the last batch can be undone where the Recycle Bin supports it.
- **Links are never followed blindly.** Junctions and symlinks are shown but not traversed, so scans cannot loop or double-count.

## Platform notes

- **Windows 10+ (x64)** is the primary, owner-tested platform.
- **Linux and macOS builds are for testing only and have not been tested by the maintainer.** They are built from the same codebase by the release workflow; treat them as experimental. The Recycle Bin / Trash integration (safe delete and undo) is Windows-only — on other platforms Ballast scans, browses and reports only.

## Roadmap

Near-term candidates (see [`docs/scope.md`](docs/scope.md) for the full list):

- Fast NTFS MFT scan (optional, admin mode) for near-instant scans on large drives
- Treemap view ported to the new interface
- Duplicate finder
- More built-in cleanup suggestion rules

See [`CHANGELOG.md`](CHANGELOG.md) for what changed in each release.

## Build from source

Requires the .NET 10 SDK (pinned in `global.json`) and Node.js 22 for the web UI.

```powershell
cd web
npm install
npm run build
cd ..
dotnet build
dotnet test
```

Run from source:

```powershell
dotnet run --project Ballast.Desktop             # native window
dotnet run --project Ballast.Desktop -- --web    # browser mode (prints the URL)
dotnet run --project Ballast.Cli                 # headless CLI
```

Publish the portable exe:

```powershell
dotnet publish Ballast.Desktop -c Release -r win-x64
# → Ballast.Desktop\bin\Release\net10.0\win-x64\publish\Ballast.Desktop.exe
```

The real Recycle Bin round trip (delete → bin → restore) is an opt-in, destructive-safe integration test that only touches temp directories it creates itself:

```powershell
$env:BALLAST_TEST_TRASH="1"; dotnet test tests/Ballast.IntegrationTests
```

Release builds are produced by the tag-triggered GitHub Actions workflow (`.github/workflows/release.yml`) with the matching `CHANGELOG.md` section as the release notes. See [`AGENTS.md`](AGENTS.md) for the full command reference and [`docs/`](docs/) for architecture, decisions and the slice plan.

## License

MIT — see [`LICENSE`](LICENSE).
