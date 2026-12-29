#!/usr/bin/env node
// Extract the CHANGELOG.md section for a release tag (slice 28, decision 84).
// Usage: node scripts/changelog-section.mjs <tag> [changelog-path] [--out <file>]
// Exit 0 and print the section body (without the "## <tag>" heading) when found;
// exit 1 when no section matches the tag. Prerelease tags (v0.2.0-rc.1) fall back
// to the base version section (v0.2.0); exact matches win.
import { readFileSync, writeFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

export function extractSection(markdown, tag) {
  const candidates = [tag];
  const base = tag.replace(/-.*$/, '');
  if (base !== tag) candidates.push(base);

  const lines = markdown.split(/\r?\n/);
  for (const candidate of candidates) {
    const heading = `## ${candidate}`;
    const start = lines.findIndex((line) => line.trim() === heading);
    if (start === -1) continue;
    const body = [];
    for (let i = start + 1; i < lines.length; i++) {
      if (/^##\s/.test(lines[i])) break;
      body.push(lines[i]);
    }
    const text = body.join('\n').trim();
    if (text) return text;
  }
  return null;
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  const args = process.argv.slice(2);
  const tag = args[0];
  let changelog = 'CHANGELOG.md';
  let out = null;
  for (let i = 1; i < args.length; i++) {
    if (args[i] === '--out' && args[i + 1]) {
      out = args[++i];
    } else {
      changelog = args[i];
    }
  }
  if (!tag) {
    console.error('Usage: node scripts/changelog-section.mjs <tag> [changelog-path] [--out <file>]');
    process.exit(2);
  }
  const markdown = readFileSync(changelog, 'utf8');
  const section = extractSection(markdown, tag);
  if (!section) {
    console.error(`No CHANGELOG.md section matches tag ${tag} (looked for "## ${tag}").`);
    process.exit(1);
  }
  if (out) writeFileSync(out, section + '\n', 'utf8');
  else process.stdout.write(section + '\n');
}
