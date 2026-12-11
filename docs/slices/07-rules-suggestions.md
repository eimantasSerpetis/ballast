# Slice 07: Rules engine + suggestions
Effort: high (protected paths, risk classification)

## Goal
Rule-based cleanup suggestions from embedded JSON rules, with risk levels and the protected-path denylist, surfaced in CLI (`ballast suggest`) and the Suggestions tab (all unchecked, "Select all safe").

## Depends on
Slice 02 (SizeTree), 05 (tabs).

## Scope (in)
- Rule JSON schema + embedded resources per `suggestion-engine.md`: `id`, `category`, `description`, `risk`, `explanationTemplate`, `criteria` (path globs, name globs, extension, min/max size, min age); schema version field
- MVP rule set exactly as listed in `suggestion-engine.md` (temp, browser caches, package-manager caches, bin/obj, crash dumps, old logs, old installers, old downloads)
- `RuleEngine` in Core: evaluate SizeTree → `Suggestion` (rule, matched paths, total size, risk, explanation); folder-subtree matching with per-file evidence
- Protected-path denylist in Platform (Windows list now; Linux/macOS stubs): `GetProtectedPaths()`/`IsProtected(path)`; suggestions intersecting protected paths are dropped at generation time — not overridable
- CLI `ballast suggest <path>`: grouped text output with risk levels and explanations
- Suggestions tab per `ui-design.md`: grouped by rule, risk badges (green/amber/red), all checkboxes unchecked, "Select all safe" button (checks only `safe`), per-rule "why" text, selected totals bar; "Add to queue" stub (disabled — slice 08)

## Out of scope
Queue, deletion, AI verification, custom user rules, rule editor UI.

## Tasks (ordered, concrete)
1. Rule schema + JSON files + loader (fail loudly on schema mismatch)
2. RuleEngine matching (globs, size, age) over SizeTree
3. Protected-path denylist + drop-filter + tests
4. Every rule: one positive + one negative unit test (fake FS fixtures)
5. CLI suggest command
6. Suggestions tab UI
7. Done notes

## Acceptance criteria (testable)
- On the owner's drive: temp/cache/bin-obj rules match; protected paths (Windows dir, Program Files, user-profile roots) never appear in any suggestion
- Risk levels classified per rule definition; `risky` items show inline warnings in UI
- CLI and UI show the same suggestion set and totals for the same scan
- "Select all safe" checks only `safe` items; nothing is ever pre-checked
- Malformed rule JSON fails scan startup with a clear error

## Tests required
Rule engine (each rule ± test), protected-path drop, glob anchoring, age/size boundaries, schema validation.

## How to run / test it (exact commands)
```powershell
dotnet test
dotnet run --project Ballast.Cli -- suggest %TEMP%     # expect temp-file suggestions
dotnet run --project Ballast.App                      # scan C:\, open Suggestions tab
```

## Risks / notes
- Denylist is the safety core: over-approximate (drop anything ambiguous). Unit tests must include tricky cases (protected path as prefix vs substring).
- Glob semantics (case-insensitivity on Windows, path separators) must be identical in tests and real runs.

## Done notes
- Changed: `Ballast.Core/Rules/` (new: `CleanupRule`/`RuleCriteria`/`Suggestion` models, `GlobMatcher` anchored case-insensitive globs, `RuleEngine` over `SizeTree` with folder-subtree + per-file evidence, `RuleSetLoader` fail-loud schema v1 validation, embedded `Rules/Data/*.json` — 6 files, 8 MVP rules); `Ballast.Core/Platform/ProtectedPathCheck.cs` (new: `IProtectedPathSource` + pure root/ancestor check); `Ballast.Platform/ProtectedPaths.cs` (new: Windows list via special folders, Linux/macOS stubs) with `PlatformServices` now implementing `IProtectedPathSource`; `Ballast.Cli/Program.cs` (`suggest` command, rules load before scan, exit 3 on rule errors); `Ballast.App`: `SuggestionsTabViewModel.cs` (new), `Views/SuggestionsTabView.axaml(.cs)` (new), `MainViewModel`/`MainView.axaml` wired; `Ballast.App.csproj` gained `InternalsVisibleTo("Ballast.App.Tests")`; tests: `GlobMatcherTests`, `RuleSetLoaderTests`, `RuleEngineTests`, `RealDriveSuggestTests` (new), `SuggestionsTabViewModelTests` (new), `MainViewModelTests` additions.
- Deviations from slice: (1) Rule schema gained `criteria.target` (files|folders) and `excludeExtensions` — decisions 32. (2) Protected-path semantics: roots + ancestors protected, descendants allowed — decisions 33 (without it the `%TEMP%`/`C:\Windows\Temp` MVP rules would be impossible). (3) Rule tests build synthetic `SizeNode` trees (slice 06 pattern) instead of fake-FS scans — faster and gives direct `ModifiedUtc` control; fake-FS style remains available. (4) `IProtectedPathSource` added as a separate Core interface (not folded into `IPlatformServices`) so existing test fakes stay untouched. (5) UI/CLI cap *displayed* items (200 per group in UI, 20 in CLI) with an explicit "and N more" note; totals always cover all items.
- Run it: `dotnet test` (106 Core + 60 App green + 3 opt-in integration skipped, 0 warnings); `dotnet run --project Ballast.Cli -- suggest %TEMP%` (verified: temp root 7.8 GB as one folder item, bin/obj, dmp, old installer/log suggestions, no protected paths); `dotnet run --project Ballast.App` → scan a root → Suggestions tab.
- Known issues / shortcuts: cross-rule overlap is possible (a `*.dmp` inside a `bin` folder appears in both build-artifacts and crash-dumps suggestions — slice 08's queue must dedupe by path); displayed-items cap means hidden items can't be checked individually (totals still correct); "1 items" plural not special-cased; `MatchesExtension` treats a bare extension list as file-name-extension only (no multi-dot handling) — consistent with `NodeFilter`; suggestion evaluation runs synchronously on the UI thread after scan (single in-memory walk; fine at MVP scale).
- Impacts later slices: slice 08 (queue) consumes `SuggestionItem` records (`FullPath`, `Bytes`, `IsDirectory`) and must dedupe overlapping rules by path and re-check protected paths before deletion (defense in depth); "Add selected to queue" button is a disabled stub awaiting `AddToQueueCommand.CanExecute => true` + queue wiring; `SuggestionGroupViewModel.Items` are pre-capped at 200 — the queue should source items from `Suggestion`, not from the VM; rule ids are now a stable contract (`temp-folders`, `browser-caches`, `package-manager-caches`, `build-artifacts`, `crash-dumps`, `old-logs`, `old-installers`, `old-downloads`).
