/**
 * Ballast guardrails extension (docs/harness-switch.md spec, decision 56).
 *
 * Pi has no permission system, so Kilo's destructive-ops gating is replaced here:
 *  1. Destructive commands (rm, del, Remove-Item, rd, rmdir, format, Move-Item, git clean)
 *     are blocked when a targeted path is outside the repo working dir or $env:TEMP.
 *     Conservative by design: false blocks are acceptable, false allows are not.
 *  2. Writes/deletes under %LOCALAPPDATA%\Ballast are blocked (action log integrity).
 *  3. Writes to secrets (.env, *.key, *.pfx) inside the repo are blocked.
 *  4. /plan-mode toggles blocking write/edit outside docs/*.md and AGENTS.md.
 *  5. Never blocked: dotnet, git add/commit/push, npm, gh, reads, greps, temp self-cleanup.
 *
 * Deliberately has no runtime pi imports (only `import type`), so the pure logic
 * can be exercised directly by scripts/guardrails.test.mjs under plain Node.
 */

import type { ExtensionAPI } from "@earendil-works/pi-coding-agent";
import * as path from "node:path";
import * as os from "node:os";

// ---------------------------------------------------------------------------
// Pure logic (exported for scripts/guardrails.test.mjs)
// ---------------------------------------------------------------------------

/** Normalize for comparison: resolve + forward slashes + lowercase (Windows-safe). */
export function normalizePath(p: string): string {
  return path.resolve(p).replace(/\\/g, "/").toLowerCase();
}

/** True if `p` equals or lies under `dir` (both normalized). */
export function isWithin(dir: string, p: string): boolean {
  if (!dir) return false;
  return p === dir || p.startsWith(dir + "/");
}

const DESTRUCTIVE_RE = /\b(remove-item|rm|del|rd|rmdir|format|move-item)\b/i;
const GIT_CLEAN_RE = /\bgit\s+clean\b/i;

/** Tokens that plausibly name paths (drive roots, UNC, slash-containing, ~, env-var forms). */
export function extractPathTokens(command: string): string[] {
  const tokens = command.match(/[^\s"']+|"[^"]*"|'[^']*'/g) ?? [];
  const out: string[] = [];
  for (const raw of tokens) {
    let t = raw.replace(/^["']|["']$/g, "").replace(/[,;]+$/g, "");
    if (!t || t.startsWith("-")) continue; // flags: -Recurse, --format, ...
    if (/^\/[A-Za-z]?$/.test(t)) continue; // Windows flags: /s, /q, /
    const looksLikePath =
      /^[A-Za-z]:([\\/]|$)/.test(t) || // C:\ or C:
      t.startsWith("\\\\") ||
      /[\\/]/.test(t) ||
      t.startsWith("~") ||
      /^%[^%]+%/.test(t) ||
      /^\$env:/i.test(t);
    if (!looksLikePath) continue;
    const star = t.indexOf("*");
    if (star > 0) t = t.slice(0, star); // wildcard: judge by its directory part
    if (t) out.push(t);
  }
  return out;
}

/** Expand %VAR% / $env:VAR / $VAR and ~; resolve against `cwd`. Returns null when unusable. */
export function resolveToken(token: string, cwd: string): string | null {
  let t = token.replace(/%([^%\s]+)%/g, (_m, name: string) => process.env[name.toUpperCase()] ?? "");
  t = t.replace(/\$env:([A-Za-z_][A-Za-z0-9_]*)/gi, (_m, name: string) => process.env[name.toUpperCase()] ?? "");
  t = t.replace(/\$\{?([A-Za-z_][A-Za-z0-9_]*)\}?/g, (m, name: string) =>
    typeof process.env[name] === "string" ? (process.env[name] as string) : m
  );
  if (t.startsWith("~")) {
    const home = process.env.USERPROFILE ?? process.env.HOME ?? os.homedir();
    t = home + t.slice(1);
  }
  if (!t || !/[\\/:~]/.test(t)) return null;
  return path.resolve(cwd, t);
}

/**
 * Rules 1 + 2 for bash/powershell commands.
 * Returns a block reason, or null when the command is allowed.
 */
export function checkBashCommand(command: string, repoRoot: string, tempDirs: string[], localAppData: string | null): string | null {
  const root = normalizePath(repoRoot);
  const temps = tempDirs.filter(Boolean).map(normalizePath);

  for (const token of extractPathTokens(command)) {
    const resolved = resolveToken(token, repoRoot);
    if (!resolved) continue;
    const norm = normalizePath(resolved);

    // Rule 2: %LOCALAPPDATA%\Ballast is off-limits to bash entirely (write/delete protection).
    if (localAppData && isWithin(normalizePath(path.join(localAppData, "Ballast")), norm)) {
      return `Ballast guardrail: command touches %LOCALAPPDATA%\\Ballast (action log integrity) — decision 56. Offending path: ${resolved}`;
    }

    // Rule 1 only applies to destructive commands.
    if (DESTRUCTIVE_RE.test(command) || GIT_CLEAN_RE.test(command)) {
      const inRepo = isWithin(root, norm);
      const inTemp = temps.some((tmp) => isWithin(tmp, norm));
      if (!inRepo && !inTemp) {
        return `Ballast guardrail: destructive command targets a path outside the repo and temp (decision 23/56). Offending path: ${resolved}. Repo-internal and %TEMP% deletions are allowed.`;
      }
    }
  }

  // `format X:` with a bare drive: token may be exactly the drive root — covered above by
  // resolve/normalize, but a bare drive with no slash (e.g. "D:") resolves to cwd on
  // some platforms; treat explicit drive letters without a path as outside the repo.
  if (/\bformat\b/i.test(command)) {
    const bare = /(?:^|\s)([A-Za-z]):(?![\\/])(?=\s|$)/.exec(command);
    if (bare) {
      return `Ballast guardrail: destructive command targets a path outside the repo and temp (decision 23/56). Offending path: ${bare[1]}:\\`;
    }
  }

  return null;
}

/**
 * Rules 2 + 3 for write/edit paths.
 * Returns a block reason, or null when the write is allowed.
 */
export function checkWritePath(rawPath: string, repoRoot: string, localAppData: string | null): string | null {
  const resolved = path.resolve(repoRoot, rawPath);
  const norm = normalizePath(resolved);

  if (localAppData && isWithin(normalizePath(path.join(localAppData, "Ballast")), norm)) {
    return `Ballast guardrail: writes under %LOCALAPPDATA%\\Ballast are blocked (action log integrity) — decision 56. Path: ${resolved}`;
  }

  const root = normalizePath(repoRoot);
  if (isWithin(root, norm)) {
    const base = path.basename(norm);
    if (/^\.env(\..+)?$/.test(base) || /\.(key|pfx)$/.test(base)) {
      return `Ballast guardrail: writing secrets (${base}) is blocked — decision 56. Path: ${resolved}`;
    }
  }
  return null;
}

/** Rule 4: plan-mode allows only docs/*.md and AGENTS.md inside the repo. */
export function checkPlanMode(rawPath: string, repoRoot: string): string | null {
  const resolved = path.resolve(repoRoot, rawPath);
  const rel = path.relative(repoRoot, resolved).replace(/\\/g, "/");
  const allowed = rel === "AGENTS.md" || /^docs\/.+\.md$/i.test(rel);
  if (!allowed) {
    return `Ballast guardrail: plan mode is on — only docs/*.md and AGENTS.md may be written (decision 56). Path: ${resolved}. Toggle with /plan-mode.`;
  }
  return null;
}

// ---------------------------------------------------------------------------
// Extension wiring
// ---------------------------------------------------------------------------

interface BashInput {
  command?: string;
}
interface PathInput {
  path?: string;
}

export default function (pi: ExtensionAPI) {
  const repoRoot = process.cwd();
  const localAppData = process.env.LOCALAPPDATA ?? null;
  const tempDirs = [process.env.TEMP, process.env.TMP, os.tmpdir()].filter((d): d is string => !!d);
  let planMode = false;

  pi.registerCommand("plan-mode", {
    description: "Toggle planner mode: block write/edit outside docs/*.md and AGENTS.md",
    handler: async (_args: string, ctx) => {
      planMode = !planMode;
      ctx.ui.notify(planMode ? "Planner mode ON — writes restricted to docs/*.md and AGENTS.md" : "Planner mode OFF", "info");
    },
  });

  pi.on("tool_call", async (event) => {
    if (event.toolName === "bash" || event.toolName === "powershell") {
      const command = (event.input as BashInput).command;
      if (typeof command !== "string") return undefined;
      const reason = checkBashCommand(command, repoRoot, tempDirs, localAppData);
      if (reason) return { block: true, reason };
      return undefined;
    }

    if (event.toolName === "write" || event.toolName === "edit") {
      const target = (event.input as PathInput).path;
      if (typeof target !== "string") return undefined;
      const reason = checkWritePath(target, repoRoot, localAppData) ?? (planMode ? checkPlanMode(target, repoRoot) : null);
      if (reason) return { block: true, reason };
      return undefined;
    }

    return undefined;
  });
}
