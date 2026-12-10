# Slice 00: Repo bootstrap & agent tooling
Effort: low

## Goal
Set up every prerequisite (git, GitHub repo, .NET SDK, Avalonia templates, Kilo coding agent, MCP servers, skills) so all later coding sessions start from a clean, reproducible baseline. No application code in this slice.

## Depends on
Nothing. This is the first slice.

## Scope (in)
1. **Tooling check / install** (record versions found in Done notes):
   - `dotnet --version` → must be ≥ 10.0 (install via `winget install Microsoft.DotNet.SDK.10`, or from https://dotnet.microsoft.com/download if the winget id differs)
   - `git --version` → set `user.name`/`user.email` if unset
   - `gh` CLI (optional but recommended for repo creation)
2. **Git repo:**
   - `git init -b main`
   - Move `docs/AGENTS.md` to the **repo root** (Kilo auto-loads it only from there; `PROJECT_BRIEF.md` stays in `docs/`); fix its internal references if needed
   - `.gitignore`: `bin/`, `obj/`, `.vs/`, `*.user`, `TestResults/`, `.kilo/worktrees/`, `.kilo/agent-manager.json` (UI state, not config — see AGENTS.md note)
   - `LICENSE` (MIT, `Copyright (c) 2026 <owner name>`)
   - Initial commit containing `docs/`, `AGENTS.md`(docs), `.kilo/` config; push to a new **public GitHub repo** (`gh repo create ballast --public --source . --push`, or owner does it manually)
3. **Kilo agent config (canonical `.kilo/` directory):**
   - `.kilo/agent/ballast-coder.md` is **already authored by the planner** — verify it loads as a selectable primary agent; tune its permission block only if something misfires and record any change in Done notes. Do not rewrite its system prompt.
   - Migrate the legacy `.kilocodemodes` planner into `.kilo/agents/ballast-planner.md` (same content, new agent format: `mode: primary`, keep its docs-only edit restriction), then delete `.kilocodemodes`. Verify the planner still loads.
4. **MCP servers** in project `.kilo/kilo.json` (remote, no local install):
   ```jsonc
   "mcp": {
     "microsoft-learn": { "type": "remote", "url": "https://learn.microsoft.com/api/mcp", "enabled": true },
     "context7":        { "type": "remote", "url": "https://mcp.context7.com/mcp", "enabled": true }
   }
   ```
   Both are read-only docs servers; set their tool permissions to `allow`. If an endpoint changed, verify against their GitHub READMEs and note it.
5. **Skills:**
   - Author project skill `.kilo/skills/ballast-dev/SKILL.md` (`name: ballast-dev`): description "Use when implementing or testing a Ballast slice"; body: build/test/run commands (fill from slice 01 once known; initially point to AGENTS.md), the no-destructive-ops rule, and the Done-notes format.
   - Browse `github.com/Kilo-Org/skills` and `github.com/Kilo-Org/kilo-marketplace`; copy any clearly useful .NET/Avalonia/testing skill into `.kilo/skills/` (project). Record what was installed and why in Done notes. Do not install skills that execute scripts from untrusted sources (project skills can't run embedded commands anyway — that's a feature).
6. **Smoke test artifact:** `dotnet new avalonia.app -o smoke-test` → `dotnet run --project smoke-test` → an Avalonia window appears → close it, delete the folder.

## Out of scope
- Solution/projects/`.csproj` files, `.editorconfig`, CI workflow (all in slice 01)
- Any Ballast application code
- App icon / branding

## Tasks (ordered, concrete)
1. Check/install SDK, git, gh; record versions
2. git init, .gitignore, LICENSE, initial commit, push to GitHub
3. Verify `.kilo/agent/ballast-coder.md` loads as a primary agent (do not rewrite it)
4. Migrate `.kilocodemodes` → `.kilo/agents/ballast-planner.md`, verify planner loads, delete legacy file
5. `.kilo/kilo.json` with the two MCP servers + permissions
6. `.kilo/skills/ballast-dev/SKILL.md` + any marketplace picks
7. Avalonia template install + smoke test app
8. Fill Done notes

## Acceptance criteria (testable)
- `dotnet --version` prints 10.x; `git log` shows the initial commit; `git remote -v` shows the GitHub origin
- `dotnet new list` shows Avalonia templates; smoke-test app opened a window
- Kilo shows both agents (Ballast Coder as a selectable primary agent, planner still working)
- `/mcps` (or equivalent) shows microsoft-learn and context7 connected
- ballast-dev skill appears in the `/` skills group (ask the agent "what skills do you have?" to confirm)

## Tests required
None (no code in this slice). The smoke-test app is the verification.

## How to run / test it (exact commands)
```powershell
dotnet --version                # expect 10.x
git log --oneline               # expect initial commit
dotnet new install Avalonia.Templates
dotnet new avalonia.app -o smoke-test
dotnet run --project smoke-test # expect: an empty Avalonia window
Remove-Item -Recurse smoke-test # cleanup after closing the window
```
Owner should also open a fresh Kilo session and confirm: agent switcher lists Ballast Coder; `/` menu lists ballast-dev; `/mcps` lists both servers.

## Risks / notes
- Remote MCP endpoints can change; verify URLs against the Microsoft Learn / Context7 READMEs at install time if a connection fails.
- Project-level skills are untrusted by design (no embedded shell commands) — fine for text instructions.
- `winget` package id for the .NET 10 SDK may differ; fall back to the web installer.
- `.kilo/agent-manager.json` must stay gitignored (live UI state), while `.kilo/agent/*.md` and `.kilo/kilo.json` are committed.

## Done notes
- Changed: `git init -b main` + initial commit `1bf49a3` (docs/, AGENTS.md, LICENSE, .gitignore, .kilo config). Legacy `.kilocodemodes` migrated to `.kilo/agents/ballast-planner.md` (same prompt body, new agent frontmatter, `mode: primary`, edit restricted to `*.md` via permission globs) and deleted. `.kilo/kilo.jsonc` extended with microsoft-learn + context7 remote MCP servers and `allow` permissions for their tools. `.kilo/skills/ballast-dev/SKILL.md` authored; `.kilo/skills/microsoft-docs/` and `.kilo/skills/microsoft-code-reference/` copied from the marketplace. Avalonia smoke test created, run, verified, deleted.
- Deviations from slice: (1) Config went into the existing `.kilo/kilo.jsonc` instead of creating `.kilo/kilo.json` — same loader, avoids duplicate config files. (2) `gh` was missing and is now installed (v2.106.1) but **not authenticated**; `gh repo create ballast --public --source . --push` could not run — owner must run `gh auth login` then `gh repo create ballast --public --source . --push`. (3) Avalonia template defaults to `net11.0`; smoke-test csproj retargeted to `net10.0` to build on SDK 10.0.404 (recorded in decisions.md #24). (4) Neither Kilo-Org repo contains a .NET/Avalonia/testing skill; installed the two Microsoft docs skills (sourced from MicrosoftDocs/mcp, text-only) as the clearly useful picks. (5) `AGENTS.md` was already at the repo root (planner pre-moved it); verified its internal `docs/...` references, nothing to fix.
- Run it: `dotnet --version` → 10.0.404; `git log --oneline` → initial commit; `dotnet new list | findstr avalonia` → 3 templates; smoke test: `dotnet new avalonia.app -o smoke-test` + retarget `net10.0` + `dotnet run --project smoke-test` (window confirmed: live process `smoke-test`, MainWindowTitle "smoke_test", Responding=True), then `Remove-Item -Recurse smoke-test`.
- Known issues / shortcuts: ~~No `origin` remote yet~~ **Resolved:** owner authenticated gh; repo https://github.com/eimantasSerpetis/ballast (public, empty) already existed, so `git remote add origin` + `git push -u origin main` used instead of `gh repo create` (name-collision error otherwise). Acceptance criterion `git remote -v shows origin` now met. **Verified in-session:** both MCP servers respond (microsoft-learn docs search + Context7 library resolve returned live results), and the skills list shows ballast-dev + microsoft-docs + microsoft-code-reference loaded (kilo-config built-in). LICENSE copyright uses git user.name "MUTTISPC" — owner may want their real name/handle.
- Impacts later slices: Slice 01 must explicitly set `<TargetFramework>net10.0</TargetFramework>` in every csproj (Avalonia templates default to net11.0) and should add a `.gitattributes`/`core.autocrlf` policy decision for the LF/CRLF warnings seen at commit. MCP tool permission keys (`microsoft-learn_*`, `context7_*` → allow) are already in project config, so later slices can call those tools without approval prompts.
