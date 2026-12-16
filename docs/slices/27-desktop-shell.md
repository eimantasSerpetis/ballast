# Slice 27: Desktop shell — webview host + `--web` browser mode
Effort: high (native webview integration + single-file packaging: the riskiest unknowns of the cutover; verify facts before committing)
## Goal
Single-exe desktop experience: a native webview shell hosting the web UI, plus the permanent `--web` browser mode (decision 51/58), packaged for win-x64.
## Depends on
Slices 21 (full shell UI) and 25 (App gone).
## Scope (in)
- **Verify the shell choice first, as a spike, before committing** (decision to `docs/decisions.md`):
  - Photino.NET preferred on paper — verify current docs upstream (Context7 has no Photino doc set, slice 19 note): .NET version support, single-file self-contained publish compatibility, Windows webview engine used.
  - Fallback: raw **WebView2** (documented; Evergreen runtime preinstalled on Win11/virtually all Win10, with bootstrapper fallback per MS docs).
  - Pick the one that demonstrably works single-file on win-x64; don't bet on paper.
- New host project (e.g. `Ballast.Desktop`): hosts `Ballast.WebApi` in-process on loopback; opens the webview window loading the served app; serves `web/dist` from **bundled resources**, not disk paths; `--web` skips the webview and prints the URL (browser auto-open is parked — backlog); `--smoke-scan <dir>` headless mode: start, run a real scan internally, exit 0 (replaces the Avalonia smoke path for release).
- Packaging: single-file, self-contained, untrimmed win-x64 publish profile (decision 8 fallback path); smoke-test the publish output locally.
- CI: build the host; run the `--smoke-scan` smoke step against a fixture directory.
- Docs: `docs/repo-map.md`, `docs/architecture.md`, `AGENTS.md` commands (new run/publish commands).
## Out of scope
Release workflow/tagging (28), linux/macOS webview (compile-only status unchanged), auto-update, installer, tray/UI chrome beyond the window.
## Tasks (ordered, concrete)
1. Spike: verify Photino.NET facts vs WebView2; record the decision with links/evidence.
2. Host project: in-process WebApi + static asset embedding + `--web` + `--smoke-scan`.
3. Webview window wiring; publish profile; local smoke of published exe.
4. CI updates; docs; Done notes.
## Acceptance criteria (testable)
- `dotnet publish Ballast.Desktop -c Release -r win-x64` → single exe; double-click opens a window running the full UI against the loopback API.
- `Ballast.Desktop.exe --web` prints the URL and serves the same UI without a webview.
- `Ballast.Desktop.exe --smoke-scan <fixture>` exits 0 in CI.
- Destructive routes still require the slice-24 confirm guard (regression-check one 400 by hand).
## Tests required
Host bootstrap unit tests (asset resolution, arg parsing); smoke test in CI; existing suites stay green.
## How to run / test it (exact commands, what the owner should see)
```powershell
cd web; npm run build; cd ..
dotnet publish Ballast.Desktop -c Release -r win-x64
# run the exe from publish output: window opens with the full UI
# same exe with --web → prints URL; with --smoke-scan <dir> → exits 0
dotnet test
```
## Risks / notes
- Native-lib packaging under single-file publish is the classic failure mode — smoke-test the **published** exe, not just `dotnet run`.
- Loopback binding stays 127.0.0.1-only; the webview loads it by URL, the browser mode reuses it — one server, two faces (decision 51).
- If the spike kills Photino, take WebView2 without re-litigating; record and move.
## Done notes
- Changed: new `Ballast.Desktop` host (Sdk.Web, Photino.NET 4.0.16 — decision 64) hosting `Ballast.WebApi` in-process via the new `Program.BuildApp(uiFiles)` (Program.cs extracted from top-level statements; behavior unchanged, port now `Program.Port`); `web/dist` embedded at build time (conditional ItemGroup — Node-free builds skip it) and served from memory via `EmbeddedFileProvider`; `Entry.Main` dispatches window (Photino → WebView2) / `--web` / `--smoke-scan`; `tests/Ballast.Desktop.Tests` (8 tests: arg parsing + asset resolution); CI publishes the exe and smoke-scans the published binary; docs: decisions 64, repo-map, architecture, AGENTS commands.
- Deviations from slice: none in scope. Note on the publish mechanics: the exe-references-exe self-contained mismatch (NETSDK1150) needed `ValidateExecutableReferencesMatchSelfContained=false` in `Ballast.Desktop.csproj` — the referenced framework-dependent `Ballast.WebApi` contributes only its managed dll to the bundle. Publish output carries small sidecar files (`.pdb`s, `Ballast.WebApi.deps.json`/`.runtimeconfig.json`, `web.config`, a staticwebassets endpoints json) next to the single exe; they are inert at runtime and slice 28 can trim the artifact if wanted.
- Run it: `cd web; npm run build; cd ..` then `dotnet run --project Ballast.Desktop` (webview window) / `--web` (URL to browser) / `--smoke-scan <dir>` (exit 0). Publish: `dotnet publish Ballast.Desktop -c Release -r win-x64` → single 105 MB exe; all three modes smoke-tested on the published binary (index 200 + confirm token injected, vite asset 200, guarded route 400 without the header). `dotnet test` → 266 passed (168 Core, 80 WebApi, 8 Desktop, 10 Integration incl. trash).
- Known issues / shortcuts: browser auto-open in `--web` mode parked in backlog (per slice). **WebView2 black window fixed**: .NET console apps run the main thread MTA by default, and WebView2's environment creation fails silently on an MTA thread — the window opens but stays black and `msedgewebview2` never spawns. Fix: `[STAThread]` on `Entry.Main` (STA also suits the Photino message loop); owner verified the UI renders correctly after the fix. Window-mode visuals beyond that need owner eyes. First launch of the published exe extracts native libs to temp (Photino `IncludeNativeLibrariesForSelfExtract`), so startup has a short one-time delay. Smoke scans write normal app-data rows (history/recents) wherever they run.
- Impacts later slices: slice 28 release workflow should use `dotnet publish Ballast.Desktop -c Release -r win-x64` and run `--smoke-scan` on the artifact; `Program.BuildApp(IFileProvider?)` is the stable hook if anything else ever hosts the API in-process; `Program.Port` is the single port constant.
