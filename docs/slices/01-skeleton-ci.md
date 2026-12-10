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
- Changed:
- Deviations from slice:
- Run it:
- Known issues / shortcuts:
- Impacts later slices:
