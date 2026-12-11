# Repo map

Structure index: what is where. Behavior/design explanations live in `docs/architecture.md`, `docs/slices/*`, and code comments — not here. Keep entries to path + one line. Update this map whenever a slice changes structure or key files (see AGENTS.md Definition of done).

## Projects

- `Ballast.Core` — data model, scanner, filters, rules/suggestion engine, settings (no UI/OS deps)
- `Ballast.Platform` — OS implementations: real filesystem, platform services, protected paths
- `Ballast.Ai` — placeholder for AI verification (post-MVP; currently empty)
- `Ballast.Cli` — headless CLI over Core (scan, filters, suggestions)
- `Ballast.App` — Avalonia UI (MVVM, hand-rolled base classes)
- `tests/Ballast.Core.Tests` — unit tests for Core (fake filesystem)
- `tests/Ballast.App.Tests` — unit tests for App view models
- `tests/Ballast.IntegrationTests` — opt-in real-drive tests, run only when `BALLAST_TEST_REALPATH` is set

## Key interfaces & contracts

- `IFileSystem` — declared `Ballast.Core/FileSystem/IFileSystem.cs`; test fake: `tests/Ballast.Core.Tests/FakeFileSystem.cs`; real impl: `Ballast.Platform/RealFileSystem.cs`
- `IPlatformServices` — declared `Ballast.Core/Platform/IPlatformServices.cs`; impl: `Ballast.Platform/PlatformServices.cs`
- `IProtectedPathSource` — declared `Ballast.Core/Platform/ProtectedPathCheck.cs`; impl: `Ballast.Platform/PlatformServices.cs`
- `IUiDispatcher` — declared `Ballast.App/ViewModels/ShellViewModel.cs`; impl: `Ballast.App/AvaloniaUiDispatcher.cs`

## Key files

### Ballast.Core
- `Scanning/Scanner.cs` — parallel directory scanner (post-order size aggregation; reparse points flagged, never followed)
- `Scanning/SizeNode.cs` — tree node model (size, modified time, reparse flag)
- `Scanning/ScanProgress.cs` — progress event model + ETA estimator
- `Reporting/ScanReport.cs` — scan result model (schema v1, JSON-serializable)
- `Filters/FilterParser.cs`, `Filters/NodeFilter.cs`, `Filters/LargestQuery.cs` — shared filter syntax, matching, largest-N query
- `Rules/RuleEngine.cs` — turns rule sets into suggestions; drops protected/ancestor items
- `Rules/RuleSetLoader.cs` — loads JSON rule sets from `Rules/Data/*.json`
- `Rules/GlobMatcher.cs` — glob matching for rule criteria
- `Rules/CleanupRule.cs`, `Rules/Suggestion.cs` — rule + suggestion models
- `Formatting/DisplayFormat.cs` — shared size/elapsed/ETA formatting
- `Settings/AppSettings.cs` — settings model + JSON store

### Ballast.Platform
- `RealFileSystem.cs` — System.IO implementation of `IFileSystem`
- `PlatformServices.cs` — drive enumeration + protected-path source
- `ProtectedPaths.cs` — Windows protected-path list

### Ballast.Cli
- `Program.cs` — CLI entry point (scan, largest, suggest commands)
- `ScanProgressDisplay.cs` — progress rendering to console

### Ballast.App
- `Program.cs`, `App.axaml(.cs)`, `MainWindow.axaml(.cs)` — Avalonia bootstrap
- `ViewModels/ShellViewModel.cs` — top-level state machine (target → progress → tabs)
- `ViewModels/MainViewModel.cs`, `ViewModels/ProgressViewModel.cs` — scan orchestration + progress display
- `ViewModels/TreeTabViewModel.cs` — tree tab (flat virtualized list, drill-down)
- `ViewModels/LargestTabViewModel.cs` — largest files tab + filter parsing
- `ViewModels/SuggestionsTabViewModel.cs` — suggestions tab
- `Views/MainView.axaml`, `Views/TargetView.axaml`, `Views/ProgressView.axaml` — shell, target selection, progress views
- `Views/TreeTabView.axaml`, `Views/LargestTabView.axaml`, `Views/SuggestionsTabView.axaml` — tab views

## Tests

- `tests/Ballast.Core.Tests` → covers Ballast.Core; `FakeFileSystem.cs` is the in-memory FS helper
- `tests/Ballast.App.Tests` → covers App view models; `TestSupport.cs` holds shared helpers
- `tests/Ballast.IntegrationTests` → real-drive, read-only; skipped unless `BALLAST_TEST_REALPATH` is set

## Build/config files

- `Ballast.slnx` — solution (SDK-style .slnx)
- `Directory.Build.props` — shared TFM (net10.0), nullable, warnings-as-errors
- `Directory.Packages.props` — central NuGet version management
- `global.json` — SDK 10.0.404 pin
- `.gitattributes` — LF line-ending policy
- `.editorconfig` — code style
- `.github/workflows/ci.yml` — CI (build + test)

## Docs index

- `docs/PROJECT_BRIEF.md` — vision, principles, safety rules (§6 non-negotiable)
- `docs/decisions.md` — settled decision log (do not relitigate)
- `docs/architecture.md` — how the system works (behavior/design)
- `docs/suggestion-engine.md` — rule/suggestion engine design
- `docs/ui-design.md` — UI design
- `docs/scope.md` — MVP scope
- `docs/backlog.md` — parked ideas
- `docs/slices/NN-*.md` — one file per implementation slice (work orders + Done notes)
- `docs/repo-map.md` — this file

## Commands

- Build: `dotnet build` (zero warnings required; warnings are errors)
- Test: `dotnet test` (real-drive integration tests skip unless `BALLAST_TEST_REALPATH` is set)
- Run CLI: `dotnet run --project Ballast.Cli`
- Run app: `dotnet run --project Ballast.App`

## Current state

- Done: slices 00–07, 13. Next: slice 08 (queue + safe delete).
