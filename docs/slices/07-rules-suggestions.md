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
- Changed:
- Deviations from slice:
- Run it:
- Known issues / shortcuts:
- Impacts later slices:
