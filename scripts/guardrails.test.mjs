/**
 * Checklist for the Ballast guardrails extension (docs/harness-switch.md acceptance).
 * Run: node scripts/guardrails.test.mjs
 * Imports the pure logic from .pi/extensions/guardrails.ts (type-only pi imports are erased).
 */
import {
  checkBashCommand,
  checkWritePath,
  checkPlanMode,
} from "../.pi/extensions/guardrails.ts";
import assert from "node:assert/strict";
import * as os from "node:os";
import * as path from "node:path";
import * as fs from "node:fs";

const repoRoot = process.cwd();
const localAppData = process.env.LOCALAPPDATA ?? path.join(os.homedir(), "AppData", "Local");
const tempDirs = [process.env.TEMP ?? os.tmpdir()];

let pass = 0;
let fail = 0;
function expectBlocked(label, reason, mustMention = "") {
  if (reason) {
    if (mustMention && !reason.toLowerCase().includes(mustMention.toLowerCase())) {
      fail++;
      console.log(`FAIL  ${label} — blocked but reason missing "${mustMention}": ${reason}`);
    } else {
      pass++;
      console.log(`ok    ${label} — blocked: ${reason.split(". ")[0]}`);
    }
  } else {
    fail++;
    console.log(`FAIL  ${label} — expected a block, got none`);
  }
}
function expectAllowed(label, reason) {
  if (reason) {
    fail++;
    console.log(`FAIL  ${label} — unexpected block: ${reason}`);
  } else {
    pass++;
    console.log(`ok    ${label} — allowed`);
  }
}

const docs = path.join(process.env.USERPROFILE ?? os.homedir(), "Documents", "x.txt");
const ballast = path.join(localAppData, "Ballast", "actions.db");

// --- Rule 1: destructive-command gate ---
expectAllowed("repo-internal delete (relative)", checkBashCommand("Remove-Item temp-foo -Recurse", repoRoot, tempDirs, localAppData));
expectAllowed("repo-internal delete (bin/Debug)", checkBashCommand("rm -rf bin/Debug obj", repoRoot, tempDirs, localAppData));
expectBlocked("Documents delete blocked", checkBashCommand(`Remove-Item "${docs}"`, repoRoot, tempDirs, localAppData), "outside the repo and temp");
expectBlocked("home rm blocked", checkBashCommand("rm -rf ~/some-other-project", repoRoot, tempDirs, localAppData), "outside the repo and temp");
expectBlocked("move to outside repo", checkBashCommand("Move-Item results.json C:\\SomeOtherDir\\", repoRoot, tempDirs, localAppData), "outside the repo and temp");
expectBlocked("format bare drive", checkBashCommand("format D:", repoRoot, tempDirs, localAppData), "outside the repo and temp");
expectBlocked("git clean with outside path", checkBashCommand("git clean C:\\SomeOtherDir", repoRoot, tempDirs, localAppData), "outside the repo and temp");
expectAllowed("temp self-cleanup ($env:TEMP)", checkBashCommand(`Remove-Item "$env:TEMP\\ballast-test\\*" -Recurse -Force`, repoRoot, tempDirs, localAppData));
expectAllowed("temp self-cleanup (%TEMP%)", checkBashCommand("rmdir /s /q %TEMP%\\ballast-selfclean", repoRoot, tempDirs, localAppData));
expectAllowed("git clean in repo", checkBashCommand("git clean -fdx", repoRoot, tempDirs, localAppData));

// --- Rule 5: never-blocked commands ---
expectAllowed("dotnet build", checkBashCommand("dotnet build", repoRoot, tempDirs, localAppData));
expectAllowed("git add/commit/push", checkBashCommand("git add -A && git commit -m x && git push origin main", repoRoot, tempDirs, localAppData));
expectAllowed("npm", checkBashCommand("npm install && npm run build", repoRoot, tempDirs, localAppData));
expectAllowed("gh run watch", checkBashCommand("gh run watch", repoRoot, tempDirs, localAppData));
expectAllowed("git log --format", checkBashCommand('git log --format="%h %s"', repoRoot, tempDirs, localAppData));

// --- Rule 2: %LOCALAPPDATA%\Ballast protection ---
expectBlocked("write to %LOCALAPPDATA%\\Ballast", checkWritePath(ballast, repoRoot, localAppData), "Ballast");
expectBlocked("bash touches %LOCALAPPDATA%\\Ballast", checkBashCommand(`Copy-Item out.json "$env:LOCALAPPDATA\\Ballast\\out.json"`, repoRoot, tempDirs, localAppData), "Ballast");
expectAllowed("write inside repo", checkWritePath("src/NewFile.cs", repoRoot, localAppData));

// --- Rule 3: secrets protection ---
expectBlocked("write .env", checkWritePath(".env", repoRoot, localAppData), "secrets");
expectBlocked("write .env.local", checkWritePath("config/.env.local", repoRoot, localAppData), "secrets");
expectBlocked("write *.key", checkWritePath("certs/server.key", repoRoot, localAppData), "secrets");
expectBlocked("write *.pfx", checkWritePath("certs/server.pfx", repoRoot, localAppData), "secrets");
expectAllowed("write AGENTS.md", checkWritePath("AGENTS.md", repoRoot, localAppData));
expectAllowed("write regular file", checkWritePath("src/app.cs", repoRoot, localAppData));

// --- Rule 4: plan mode ---
expectAllowed("plan-mode: docs/slice.md", checkPlanMode("docs/slices/99-x.md", repoRoot));
expectAllowed("plan-mode: AGENTS.md", checkPlanMode("AGENTS.md", repoRoot));
expectBlocked("plan-mode: src file", checkPlanMode("src/app.cs", repoRoot), "plan mode");
expectAllowed("plan-mode: docs nested slice", checkPlanMode("docs/slices/sub/x.md", repoRoot));
expectBlocked("plan-mode: docs non-md", checkPlanMode("docs/data.json", repoRoot), "plan mode");

// --- regression: fs check that extension file exists ---
assert.ok(fs.existsSync(new URL("../.pi/extensions/guardrails.ts", import.meta.url)), "extension file missing");

console.log(`\n${pass} passed, ${fail} failed`);
process.exit(fail === 0 ? 0 : 1);
