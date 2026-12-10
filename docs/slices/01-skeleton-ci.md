# Slice 01: Solution skeleton + CI
Effort: medium

## Goal
A building, testable, CI-verified solution containing all Ballast projects (empty of feature code), with shared build configuration and the AGENTS.md command reference filled in.

## Depends on
Slice 00.

## Scope (in)
- `Ballast.sln` with projects: `Ballast.Core` (classlib), `Ballast.Platform` (classlib, references Core interfaces), `Ballast.Ai` (empty classlib stub), `Ballast.Cli` (console app, prints name/version banner and exits), `Ballast.App` (Avalonia app from template, default window), `tests/Ballast.Core.Tests` (xUnit), `tests/Ballast.IntegrationTests` (xUnit, opt-in, empty)
- `global.json` pinning the installed .NET 10 SDK version
- `Directory.Packages.props` with central package versions (Avalonia pinned to one coherent 12.2.x line; xUnit)
- `Directory.Build.props`: `net10.0`, `Nullable enable`, `LangVersion latest`, `TreatWarningsAsErrors true`
- `.editorconfig` (standard .NET conventions)
- GitHub Actions workflow: `dotnet build` + `dotnet test` on `windows-latest` on every push
- Fill the **Commands** section of `docs/AGENTS.md`: build, test, run CLI, run app, publish
- Minimal `README.md` (project name, one-line description, build commands)

## Out of scope
Any scanner, rules, UI-screen, or platform logic. Tag-triggered publish (slice 10). Linux/macOS CI.

## Tasks (ordered, concrete)
1. `dotnet new sln` + all projects; wire references (Platform→Core, Cli→Core+Platform, App→Core+Platform, tests→Core)
2. `global.json`, `Directory.Build.props`, `Directory.Packages.props`, `.editorconfig`
3. CLI banner; one trivial xUnit test in Core.Tests (proves pipeline)
4. IntegrationTests project with opt-in env-var skip logic (`BALLAST_TEST_REALPATH` unset ⇒ all tests skip)
5. CI workflow; push and confirm green
6. Update AGENTS.md Commands; fill Done notes

## Acceptance criteria (testable)
- `dotnet build` and `dotnet test` succeed locally with zero warnings
- CI run is green on GitHub
- `dotnet run --project Ballast.Cli` prints the banner; `dotnet run --project Ballast.App` opens the template window
- Integration test run without the env var skips silently

## Tests required
One pipeline-proving unit test. Nothing else (no logic yet).

## How to run / test it (exact commands)
```powershell
dotnet build
dotnet test
dotnet run --project Ballast.Cli      # banner: "Ballast v0.1.0-dev"
dotnet run --project Ballast.App      # empty Avalonia window
```

## Risks / notes
- Avalonia template defaults may not match Avalonia 12.2 package versions in `Directory.Packages.props`; align them and record the exact version chosen in Done notes.
- `TreatWarningsAsErrors` surfaces template warnings; fix rather than suppress.

## Done notes
- Changed: `Ballast.slnx` (SDK 10's `dotnet new sln` default format) with all 7 projects wired: Platform→Core, Cli→Core+Platform, App→Core+Platform, tests→Core. Shared config: `global.json` (SDK 10.0.404, `rollForward: latestFeature`), `Directory.Build.props` (net10.0, Nullable enable, LangVersion latest, TreatWarningsAsErrors, ImplicitUsings), `Directory.Packages.props` (Avalonia 12.2.1 line: Avalonia, Avalonia.Desktop, Avalonia.Themes.Fluent2, Avalonia.Fonts.Inter, AvaloniaUI.DiagnosticsSupport 2.2.3; xUnit 2.9.3 + Microsoft.NET.Test.Sdk 17.14.1 + runner.visualstudio 3.1.4 + coverlet.collector 6.0.4), `.editorconfig`, `.gitattributes` (LF-normalized, from slice 00 impact note). `Ballast.Cli/Program.cs` banner "Ballast v0.1.0-dev"; `tests/Ballast.Core.Tests/PipelineTests.cs` pipeline-proving test; `tests/Ballast.IntegrationTests/OptInSkipTests.cs` with `RealPathFact` attribute (skips unless `BALLAST_TEST_REALPATH` points at an existing dir); `.github/workflows/ci.yml` (windows-latest, checkout@v4 + setup-dotnet@v4); `README.md`; AGENTS.md Commands filled.
- Deviations from slice: (1) Solution file is `Ballast.slnx` (XML solution format), not `Ballast.sln` — `dotnet new sln` on SDK 10.0.404 emits .slnx by default; content identical, tooling accepts it. (2) Avalonia 12.2 template ships `Avalonia.Themes.Fluent2` + `<Fluent2Theme />` markup and `AvaloniaUI.DiagnosticsSupport` 2.2.3 (replaces `Avalonia.Diagnostics`); kept as generated, pinned centrally. (3) Test packages kept at the template-generated known-good versions (Test.Sdk 17.14.1, runner.visualstudio 3.1.4) instead of the newest 18.x/4.x majors. (4) `.gitattributes` added now (slice 00 impact note asked for a line-ending policy decision). (5) coverlet.collector included in Core.Tests only.
- Run it: `dotnet build` (0 warnings, 0 errors); `dotnet test` (1 passed, integration test skipped silently); `dotnet run --project Ballast.Cli` → "Ballast v0.1.0-dev"; `dotnet run --project Ballast.App` → window opens (verified: launched `Ballast.App.exe`, MainWindowTitle "Ballast.App", Responding=True). Pushed `815f6ba`; CI run 48604583755 green on windows-latest.
- Known issues / shortcuts: CLI banner version is a hardcoded string ("0.1.0-dev"), not wired to assembly version — revisit at the packaging slice. App launch verified programmatically (process + window title), not by eyeballing the UI.
- Impacts later slices: Solution is `Ballast.slnx` — any tooling must reference that filename. Theme type is `Fluent2Theme` from package `Avalonia.Themes.Fluent2` (not `FluentTheme`); decision 17's "Fluent 2" is already satisfied. Every new NuGet package needs a `PackageVersion` entry in `Directory.Packages.props` and a justification in `docs/decisions.md`. `TreatWarningsAsErrors` is on repo-wide. Integration tests: use the `RealPathFactAttribute` in `Ballast.IntegrationTests` for any real-drive test.
