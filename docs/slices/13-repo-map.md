# Slice 13: repo map
Effort: low (doc authoring + repo inspection only; no risky logic)

## Goal
Establish `docs/repo-map.md` as a continuously maintained **structure index**: it tells agents *what and where* each file is (paths, one-line identifiers, commands), so agents orient from the map instead of globbing/walking the tree — that is the whole point: token savings. It does NOT describe *how* things work; behavior explanations stay in `docs/architecture.md`, slice files, and code comments.

## Depends on
Slices 00–07 (they exist and are committed; the map seeds from their result). **Run this slice next, before slice 08** — the map benefits all remaining slices (08–12). It is numbered 13 only to avoid renumbering existing slice files and the decisions log.

## Scope (in)
- Create `docs/repo-map.md` with a fixed structure (see Tasks) covering the current state of the repo after slice 07.
- Entries are **structure only**: path + ≤1-line identifier of what the entry *is* (e.g. "Scanner.cs — parallel directory scanner", "RuleEngine.cs — turns rules into suggestions"). No behavior paragraphs, no how-it-works, no data-flow descriptions.
- Verify every claim in the map against the actual tree (no aspirational entries; every listed path must exist).
- Cross-link: AGENTS.md "Read first", the "Finding files" rule (locate via the map, no tree walks), and Definition of done already reference the map (planner-edited); confirm the references match the real file name/path.
- Keep the map under ~120 lines; it is an orientation index, not documentation. Deep content belongs in `docs/architecture.md` and the slice files.

## Out of scope
- Any generator script or automation (hand-maintained for now; if drift becomes a real problem, propose a script in `docs/backlog.md` — do not build one in this slice).
- Changes to application code, build config, or CI.
- Rewriting `docs/architecture.md` or any other planning doc.
- Renumbering slices 08–12.

## Tasks (ordered, concrete)
1. Inventory the repo: list all projects (`Ballast.Core/Platform/Ai/Cli/App`, `tests/*`), the key files per project, and the central interfaces (`IFileSystem`/`IPlatformServices`/`IProtectedPathSource`).
2. Write `docs/repo-map.md` with these sections — every entry is a path plus a one-line "what it is", nothing more:
   - **Projects** — one line each: name, path, purpose label (e.g. "Ballast.Core — scanning, data model, rules, suggestion engine").
   - **Key interfaces & contracts** — interface name, file it is declared in, implementing file. No semantics explanation.
   - **Key files** — per project, the 3–8 files an agent is most likely to open, each with a ≤1-line identifier.
   - **Tests** — which test project covers which project, plus the fake-filesystem helper location.
   - **Build/config files** — `Ballast.slnx`, `Directory.Packages.props`, `global.json`, `.gitattributes`, CI workflow path.
   - **Docs index** — one line per `docs/` file: what it contains (not its content).
   - **Commands** — build/test/run (copy from AGENTS.md; keep in sync, don't diverge).
   - **Current state** — which slices are done and which slice is next (one line, updated every slice).
3. Cross-check the map against reality: every listed file must exist; every listed interface must be findable by name in the codebase. Fix discrepancies.
4. Confirm AGENTS.md references the map correctly ("Read first", "Finding files" rule, Definition of done) and that the "Finding files" rule forbids glob/walk orientation; fix path/name typos if any.

## Acceptance criteria (testable)
- `docs/repo-map.md` exists with all sections above and is ≤ ~120 lines.
- Every entry is structure-only: path + ≤1-line "what it is". No behavior/how-it-works paragraphs anywhere in the map.
- Every file and interface named in the map exists in the repo (spot-checkable by grep).
- AGENTS.md references the map by its exact path in "Read first" and Definition of done, and its "Finding files" section instructs agents to locate files via the map and forbids glob/walk orientation.
- `dotnet build` and `dotnet test` still pass (nothing code-side changed, but the DoD requires it).
- Map ends with a "Current state" line naming slice 08 as next.

## Tests required
None new. Existing suite must stay green.

## How to run / test it
- `dotnet build` and `dotnet test` — must pass.
- Owner check: open `docs/repo-map.md` and verify it reads as a useful orientation doc; spot-check two or three file paths it names against the real tree.

## Risks / notes
- Main risk is staleness: mitigated by the new AGENTS.md Definition-of-done step ("update the repo map when the slice changes structure or key files") rather than by tooling.
- Do not duplicate content from `docs/architecture.md`; link to it instead. The map is the index, architecture is the explanation.
- Decision 34 in `docs/decisions.md` records this slice and its out-of-order execution.

## Done notes (left empty; the coding agent fills this in using the format in AGENTS.md)
- Changed: created `docs/repo-map.md` (94 lines, all sections from the slice; seeded from post-slice-07 tree). No code changes.
- Deviations from slice: none. AGENTS.md references already matched (planner had updated them; verified "Read first", "Finding files", Definition of done all point to `docs/repo-map.md`).
- Run it: `dotnet build` and `dotnet test` — both pass, zero warnings.
- Known issues / shortcuts: none.
- Impacts later slices: later slices must update "Current state" and any changed key files in the map per the DoD step. Map lists slice 08 as next.
