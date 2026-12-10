---
name: ballast-dev
description: Use when implementing or testing a Ballast slice. Build, test and run commands for the Ballast solution, the no-destructive-ops safety rule, and the Done-notes format for slice files.
---

# Ballast Dev

Project skill for coding sessions on Ballast (disk analyzer, .NET 10 + Avalonia).

## Status
Build/test/run commands are finalized in slice 01 (solution skeleton). Until then,
follow `AGENTS.md` at the repo root and the assigned slice file in `docs/slices/`.
Update this section when slice 01 lands.

## Planned commands (verify in slice 01)
- `dotnet build` — build all projects, zero warnings required
- `dotnet test` — run all unit tests (in-memory fake filesystem)
- Real-drive integration tests run only when `BALLAST_TEST_REALPATH` is set, and are strictly read-only
- CLI: `dotnet run --project Ballast.Cli` (from slice 02)
- App: `dotnet run --project Ballast.App` (from slice 04)

## Safety rule (non-negotiable)
- No destructive operations (`Remove-Item`, `rm`, `del`, `format`) against real user
  directories, other drives, or owner data. Ever.
- Deletion-logic tests use temp directories or the fake filesystem only.
- Scanning is strictly read-only; never follow symlinks/junctions blindly.
- Repo-internal deletion is allowed (git-tracked and recoverable) — stage or commit
  before large refactors.
- NuGet versions live in `Directory.Packages.props`; justify new packages in
  `docs/decisions.md`.

## Done notes format (fill into the assigned slice file, never into chat)
```
## Done notes
- Changed: <key files/projects, 3-5 lines max>
- Deviations from slice: <anything done differently, and why; "none" if none>
- Run it: <exact command(s), verified working>
- Known issues / shortcuts: <anything incomplete, flaky or hacky>
- Impacts later slices: <assumptions or interface changes later slices must know; "none" if none>
```
If a deviation is a real decision, add one line to `docs/decisions.md`.
