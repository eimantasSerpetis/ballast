# Harness switch: Kilo Code → pi

Status: **complete (2026-12-14).** Trial passed — slices 20 and 21 landed green in pi incl. CI — so step 4 executed: `.kilo/` deleted (decision 59; no `.kilocodemodes` was present, AGENTS.md/repo-map had no `.kilo` references). Pi is the only supported harness; this file is now a historical record.
Owner rationale: pi is lightweight and composable — add only what's needed — which matches how this project already works (slice files + AGENTS.md carry the process; the harness is a shell around them).

## Decisions (settled)
1. **Guardrail extension: yes** — pi has no permission system (runs with full user permissions), so Kilo's destructive-ops gating must be replaced in code before any pi-driven slice.
2. **MCP: lean start** — `kilo.jsonc` MCP servers (context7, microsoft-learn) and the `.kilo/skills/microsoft-*` skills are dropped. Re-add context7 later only if agents hallucinate .NET/Avalonia APIs.
3. **Cleanup: trial-then-delete** — `.kilo/` stays until one slice lands green in pi (incl. CI); then it is deleted.

## Role mapping (why)
Kilo compensated for one missing feature — per-role enforcement — by scattering rules across agents/modes/skills/config. Pi collapses this to: **AGENTS.md** (auto-loaded rulebook, already deduped), **prompt templates** (role behavior), **one extension** (enforcement). Skills would be redundant: pi auto-loads AGENTS.md, which already contains everything `ballast-dev` said.

| Kilo artifact | Disposition |
|---|---|
| `AGENTS.md` | Kept as-is (pi auto-loads it) |
| `.kilo/agents/ballast-planner.md` | → `.pi/prompts/plan.md` (done; slimmed ~2.5KB, Kilo tool references removed) |
| `.kilo/agent/ballast-coder.md` | → `.pi/prompts/slice.md` (done; ~85% was AGENTS.md duplication — now a pointer) |
| Kilo permission blocks | → `.pi/extensions/guardrails.ts` (spec below) |
| `.kilo/skills/ballast-dev` | Deleted (100% redundant with AGENTS.md) |
| `.kilo/skills/microsoft-*` + `kilo.jsonc` MCP | Deleted (decision 2) |
| Model pin `openrouter/GLM-5.3-Flash` | pi `/model` or user-level `settings.json` — not project config |

## Guardrails extension spec — `.pi/extensions/guardrails.ts`
One TypeScript extension, auto-discovered from `.pi/extensions/`. Owner-trust prompt appears on first run (pi project-trust). Use `pi.on("tool_call", ...)` with `isToolCallEventType` (see pi docs: extensions.md). Scope for the implementing session — keep it small, no npm deps:

1. **Destructive-command gate (bash/powershell tool):** if the command contains `Remove-Item`, `rm`, `del`, `rd`, `rmdir`, `format`, `Move-Item`, or `git clean` AND the targeted path is outside (a) the repo working dir or (b) `$env:TEMP` — return `{ block: true, reason: "Ballast guardrail: destructive command outside repo/temp — decision 23" }`. Path extraction can be conservative: if any token that looks like a path is outside repo/temp, block. False blocks are acceptable (user can override mentally); false allows are not. Repo-internal deletion stays allowed (git-recoverable, decision 23).
2. **App-data protection (write/edit/bash):** block any write/delete under `%LOCALAPPDATA%\Ballast` (action log integrity).
3. **Secrets protection:** block writes to `.env`, `*.key`, `*.pfx` anywhere in the repo.
4. **Planner mode (optional, lowest priority):** a `/plan-mode` command that toggles blocking `write`/`edit` outside `docs/*.md` and `AGENTS.md` for the session. Nice-to-have; skip if it adds complexity.
5. Never block: `dotnet`, `git add/commit/push`, `npm`, `gh`, reads, greps, temp-dir self-cleanup.
6. On block, the reason string must name the rule so the agent can self-correct.

Tests: a small node script or manual checklist with blocked/allowed command cases (repo delete ok, `C:\Users\...\Documents` delete blocked, `%TEMP%` ok, `%LOCALAPPDATA%\Ballast` write blocked). Acceptance: run the checklist in a pi session and paste results into the slice Done notes.

## Guardrails implementation notes (2026-12-14)

- Built as `.pi/extensions/guardrails.ts` (no npm deps) + checklist `scripts/guardrails.test.mjs` (`node scripts/guardrails.test.mjs`). Pure logic exported from the extension file; only `import type` from the pi package, so plain Node can load it and the checklist exercises the real code.
- Deviation from spec: `isToolCallEventType` not used — the file stays runtime-import-free so the node checklist can import it; handlers narrow via `event.toolName` + input casts (same pattern as pi's own permission-gate example).
- Plan-mode implemented (spec's optional item 4): `/plan-mode` command toggles blocking write/edit outside `AGENTS.md` and `.md` files anywhere under `docs/` (interpreted broadly so `docs/slices/NN-*.md` is writable — slice files are the planner's main artifact).
- Windows-style flags (`/s`, `/q`, `/`) excluded from path extraction so `rmdir /s /q %TEMP%\x` passes.

Checklist results (29/29 passed, 0 failed):

- Blocked: Documents delete, `rm -rf ~/…`, `Move-Item` out of repo, `format D:`, `git clean` with outside path, `%LOCALAPPDATA%\Ballast` write (write + bash), `.env`/`.env.local`/`*.key`/`*.pfx` writes, plan-mode writes to `src/` and `docs/data.json`
- Allowed: repo-internal deletes, `$env:TEMP` and `%TEMP%` self-cleanup, `git clean -fdx` in repo, `dotnet build`, `git add/commit/push`, `npm`, `gh run watch`, `git log --format`, repo writes, plan-mode writes to `AGENTS.md` and `docs/**/*.md`

## Remaining steps
- **Step 3 — Trial:** install pi (`powershell -c "irm https://pi.dev/install.ps1 | iex"`, Node 22.19+), `/login` with OpenRouter, verify `openrouter/GLM-5.3-Flash` resolves, trust the project. The guardrails extension is built (see implementation notes above) — remaining: run the next real slice via `/slice NN` as the pi trial.
- **Step 4 — Cleanup (after trial slice is green incl. CI):** delete `.kilo/`; delete `.kilocodemodes` if present; record in `decisions.md`; update `docs/repo-map.md` and `AGENTS.md` if they reference `.kilo`.

## Notes
- Pi discovers project templates/extensions only after project trust — expect a trust prompt on first run in the repo.
- `pi` templates support `$1` args: `/slice 21` expands the slice number; bare `/slice` asks which slice.
- The old planner persona's phase ladder (Phases 1–6) is gone — planning is far past Phase 5; keep `plan.md` as the steady-state planning prompt.
