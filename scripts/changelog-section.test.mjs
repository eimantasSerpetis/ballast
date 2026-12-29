// Tiny check for scripts/changelog-section.mjs (slice 28): section found, prerelease
// fallback, and missing section → non-zero exit. Run: node scripts/changelog-section.test.mjs
import { strict as assert } from 'node:assert';
import { spawnSync } from 'node:child_process';
import { mkdtempSync, writeFileSync, readFileSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { extractSection } from './changelog-section.mjs';

const sample = `# Changelog

Intro.

## v0.3.0

Newest.

## v0.2.0

Section body.

> Platform note.

## v0.1.0

Old.
`;

assert.equal(extractSection(sample, 'v0.2.0'), 'Section body.\n\n> Platform note.');
assert.equal(extractSection(sample, 'v0.2.0-rc.1'), 'Section body.\n\n> Platform note.');
assert.equal(extractSection(sample, 'v0.9.0'), null);
assert.equal(extractSection(sample, 'v0.9.0-rc.1'), null);

const dir = mkdtempSync(join(tmpdir(), 'ballast-changelog-'));
try {
  const changelog = join(dir, 'CHANGELOG.md');
  writeFileSync(changelog, sample, 'utf8');
  const script = fileURLToPath(new URL('./changelog-section.mjs', import.meta.url));

  const ok = spawnSync(process.execPath, [script, 'v0.2.0', changelog], { encoding: 'utf8' });
  assert.equal(ok.status, 0);
  assert.match(ok.stdout, /Section body\./);

  const missing = spawnSync(process.execPath, [script, 'v9.9.9', changelog], { encoding: 'utf8' });
  assert.notEqual(missing.status, 0);
  assert.match(missing.stderr, /No CHANGELOG\.md section matches tag v9\.9\.9/);

  const out = join(dir, 'body.md');
  const write = spawnSync(process.execPath, [script, 'v0.2.0', changelog, '--out', out], { encoding: 'utf8' });
  assert.equal(write.status, 0);
  assert.match(readFileSync(out, 'utf8'), /Platform note/);
} finally {
  rmSync(dir, { recursive: true, force: true });
}

console.log('changelog-section checks passed');
