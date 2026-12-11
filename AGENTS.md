# AGENTS.md

Instructions for AI coding agents working on Ballast (disk analyzer + cleanup suggestions, .NET + Avalonia).

## Read first
1. `docs/PROJECT_BRIEF.md`: vision, principles, safety rules
2. `docs/decisions.md`: settled decisions (do not relitigate)
3. `docs/repo-map.md`: current repo structure, key files, tests, commands at a glance
4. The slice file you were assigned in `docs/slices/`
5. The **Done notes of the previous slice** (deviations, impacts on later slices)

## Finding files
- Locate files through `docs/repo-map.md` first — it lists the paths and what each entry is. Do not glob or walk the tree to orient yourself; that wastes context. Search the codebase only for content the map cannot tell you (e.g. finding all callers of an interface).

## Rules
- Work **only** on the assigned slice. Do not add features outside its scope; note ideas in `docs/backlog.md` instead.
- Respect the safety rules in `docs/PROJECT_BRIEF.md` section 6. Never weaken them.
- Keep `Ballast.Core` free of UI and OS-specific dependencies; OS code goes through interfaces implemented in `Ballast.Platform`.
- Anything touching the filesystem must be testable via an abstraction (no hard-wired `System.IO` in logic that needs tests).
- Add or update tests for new logic. Build and tests must pass before finishing.
- Never run destructive operations against real user directories during development or tests; use temp directories or the fake filesystem.
- Real-drive integration tests run **only** when `BALLAST_TEST_REALPATH` is set, and are strictly read-only.
- Only fill a slice file's **Done notes**; never rewrite its scope mid-session. Park proposals in `docs/backlog.md` instead.
- Keep `docs/repo-map.md` current: at the end of every slice, update its sections (structure, key files/interfaces, current state) if the slice changed them. It is a structure index — paths + one-line "what each entry is"; behavior and design explanations go to `docs/architecture.md`, never into the map.
- NuGet package versions live in `Directory.Packages.props` (central management), not in individual `.csproj` files; new packages must be justified in `docs/decisions.md`.
- Never commit secrets, API keys, or files from `%LOCALAPPDATA%\Ballast`.
- Keep dependencies minimal; justify any new package in `docs/decisions.md`.

## Definition of done (every slice)
- Builds clean, tests pass
- Acceptance criteria in the slice file are met
- `docs/repo-map.md` updated if the slice changed repo structure or key files/interfaces
- Slice's "How to run" section is accurate, and a runnable artifact exists
- The slice file's "Done notes" section is filled in using the format below
- At the end of every slice: commit everything with the message `Slice NN: <name>` and push to `origin/main` (never commit secrets or files from `%LOCALAPPDATA%\Ballast`)
- From slice 01 onward: after pushing, watch the GitHub Actions run (`gh run watch`) until it finishes. If it fails, read the failure log, fix, commit, and push again — at most 2 attempts; then report the failure honestly in Done notes. A slice is not done while its CI run is red.

## Done notes format (write into the slice file, not chat)
```
## Done notes
- Changed: <key files/projects, 3-5 lines max>
- Deviations from slice: <anything done differently, and why; "none" if none>
- Run it: <exact command(s), verified working>
- Known issues / shortcuts: <anything incomplete, flaky or hacky>
- Impacts later slices: <assumptions or interface changes later slices must know; "none" if none>
```
- If a deviation is a real decision, also add one line to `docs/decisions.md`.
- Final chat message is a pointer only, e.g. "Slice 03 done, see Done notes. Run: `<command>`".
- Respect the slice's `Effort` setting: don't over-think low/medium slices; the slice file already holds the plan.

## Project layout (orientation only; details in `docs/architecture.md`)
- `Ballast.Core` — data model, scanner, rules, suggestion engine (no UI or OS deps)
- `Ballast.Platform` — OS implementations: drives, recycle bin/trash, protected paths, reparse detection
- `Ballast.Ai` — AI provider abstraction + verification (post-MVP)
- `Ballast.Cli` — headless CLI over Core
- `Ballast.App` — Avalonia UI
- `tests/*` — unit tests (in-memory fake filesystem) + opt-in read-only integration tests
- `docs/` — planning docs; `docs/slices/NN-*.md` — one file per implementation slice

## Commands
- Build: `dotnet build` (zero warnings required; warnings are errors)
- Test: `dotnet test` (real-drive integration tests skip unless `BALLAST_TEST_REALPATH` is set)
- Trash round trip (no GUI needed, destructive-safe on self-created temp dirs only):
  `$env:BALLAST_TEST_TRASH="1"; dotnet test tests/Ballast.IntegrationTests`
- Run CLI: `dotnet run --project Ballast.Cli`
- Run app: `dotnet run --project Ballast.App`
- Publish (local check): `dotnet publish Ballast.App -c Release -r win-x64` (single-file, self-contained, untrimmed — decision 8 fallback; output `Ballast.App/bin/Release/net10.0/win-x64/publish/Ballast.App.exe`, smoke-check with `--smoke-scan <dir>`). Release: push a `v*` tag → `.github/workflows/release.yml` builds all RIDs, smoke-tests win-x64, and publishes zips to a GitHub release with auto notes.

## Communication & token efficiency
- No progress narration ("Now I will...", "Let me check..."), no restating the task, no praise or filler.
- Don't re-read files already in context; don't re-summarize what tools just returned.
- Prefer targeted reads (grep, line ranges) over opening whole files; batch independent tool calls.
- Don't paste code or file contents back into chat after writing them; the diff is the record.
- Speak only to: ask a blocking question, report a decision that needs approval, or give the final result.
- Final report: max ~10 lines: what changed, how to run it, known issues. Detail goes in the slice file's Done notes.
- If the next step is obvious and within the slice, just do it; don't ask for permission.
