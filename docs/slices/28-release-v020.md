# Slice 28: Release v0.2.0 (React UI) + logo, README, changelog
Effort: medium (workflow rework + docs/branding assets + two owner checkpoints; no engine/UI code. The tag is the last step and only after owner approval)
## Goal
Ship the React-cutover app as v0.2.0 through the tag-triggered release workflow: brand mark (orange, ballast motif), rewritten README, first user-facing changelog section, plus the `/plan` template argument and checklist bookkeeping. Two owner checkpoints gate the tag (decision 84).
## Depends on
Slices 20–27 and 29–35 done. QA gate: owner sign-off on `4d1ffcf` in `docs/qa-checklist.md` (no release blocker; only optional O4 skipped).
## Scope (in)
### 0. Checklist bookkeeping
- Tick C3, F2, H7, K4 in `docs/qa-checklist.md` as passed on `4d1ffcf` (owner sign-off; slice 34/35 re-walks). O4 stays unchecked/skipped (optional). Add one line to the "Walkthrough log": re-walk of the slice 33–35 items passed on `4d1ffcf`; O4 skipped as not needed at this time.
- **Commit the planner's uncommitted docs first** (own commit before any slice work, message `Plan: slice 28 amended — release scope, decisions 84`): `docs/decisions.md` (decision 84), `docs/slices/28-release-v020.md` (this rewrite), `docs/qa-checklist.md` (owner sign-off edit). `qa-checklist.md` was saved with CRLF line endings — normalize it to LF (`.gitattributes` `* text=auto eol=lf`, decision 26) in the same commit; expect the whole file to show as changed. Never commit anything from `%LOCALAPPDATA%\Ballast`.
### 1. `/plan` accepts a statement (decision 84 e)
- `.pi/prompts/plan.md`: add `argument-hint: "<task>"` and a line that passes the owner's statement in (`$@`, or `${@:-…}` with a default task such as "orient on the current state and propose the next step"). Planner reads stay as they are — do **not** thin the "Read first" list.
- Verify: `/reload`, then `/plan <text>` reaches the model as part of the prompt.
### 2. Logo (owner checkpoint #1)
- Draft 2–3 SVG concepts: simple, modern, a ballast motif (keel weight / hull weight / stacked weights), **orange** as the main color — not the app's purple (decision 84). Must read at 16×16 px and in monochrome; no text baked into the mark.
- Present drafts to the owner as a contact sheet (`docs/brand/logo-drafts.svg` or PNG previews). The owner picks one and may request revisions (max 2 revision rounds).
- Final assets from the chosen mark (hand-written SVG; no gradients/filters that break at small sizes):
  - `docs/brand/ballast-logo.svg` (hero, higher quality/detail for the README), `docs/brand/ballast-mark.svg` (small-size variant), `docs/brand/ballast-logo-256.png`
  - `web/public/favicon.svg` (+ `.ico` or PNG equivalents) replacing the leftover Vite icon, referenced by `index.html`
  - Desktop window icon from the mark — verify the actual Photino.NET 4.0.16 API before using it; if there is no icon API, skip and note it
  - Optional: the app sidebar header shows the mark — only if trivial; skip if it disturbs layout
### 3. README rewrite (decisions 68, 84)
- The current README is stale (`Ballast.exe`, treemap views, `Ballast.App`). Rewrite: logo hero, one-line pitch, screenshot placeholder (screenshots stay parked in backlog), Download & run (zip name, `Ballast.Desktop.exe`, no install/admin, self-contained), run modes (exe / `--web`), requirements (Windows 10+ x64, WebView2 Evergreen runtime), safety model in user words (Brief §6), platform note, roadmap (near-term: MFT fast scan, treemap React port, duplicate finder, more suggestion rules; link to `docs/scope.md`), link to `CHANGELOG.md`, Build section, license.
- **Platform note (decision 84 b)**, verbatim intent: "Linux and macOS builds are for testing only and have not been tested by the maintainer." Keep it until a non-Windows build has actually been tested.
### 4. `CHANGELOG.md` (decisions 68, 84 a)
- New file at repo root. Intro + the untested-non-Windows note from scope 3. Then `## v0.2.0`, grouped **Added / Changed / Fixed**, model-written and user-facing: what the app does now (scan, explorer, results tabs, suggestions with safe/review/risky, cleanup queue, recycle-bin delete + undo, light/dark theme), important changes since v0.1.0 (new UI replacing the old desktop app, desktop shell, scan history), notable fixes. **No slice numbers, no internal class/API names, no commit log.**
- Later releases append a new section on top; the untested-non-Windows note stays at the top of the file until it changes.
### 5. Release workflow (`.github/workflows/release.yml`)
- Rebuild for the desktop-shell path: Node 22, `npm ci && npm run build` → `dotnet publish Ballast.Desktop -c Release -r win-x64` → smoke test via `--smoke-scan <fixture>` → zip `Ballast.Desktop.exe` (+ only what the smoke test proves required) as `Ballast_win-x64.zip` → GitHub release for tag `vX.Y.Z` with the matching `CHANGELOG.md` section as its body. The workflow **fails** if no section matches the tag.
- Other RIDs (linux-x64, osx-arm64, osx-x64): compile-only (record exactly what was built), labeled experimental in the release body.
- Do not resurrect the old `Ballast.App` job (slice 25). `ci.yml` stays as is.
- Test the workflow with a throwaway tag `v0.2.0-rc.1` that creates a **draft** release only; delete the rc tag and draft release after the green run. The real tag is pushed only at task 8.
## Out of scope
New features; auto-update; code signing; screenshots (parked); thinning the planner's reads; MFT fast scan (slice 11, post-release); AI verification/treemap UI work.
## Tasks (ordered, concrete)
1. Commit the three uncommitted planner/owner docs files as they stand (scope 0, second bullet); then checklist bookkeeping (scope 0, first bullet).
2. `/plan` argument (scope 1); verify with `/reload` + `/plan <text>`.
3. Logo drafts → owner picks one (checkpoint #1) → final assets (favicon, window icon, PNG).
4. README rewrite.
5. `CHANGELOG.md` v0.2.0 section (draft; owner review in task 7).
6. Release workflow rebuild; test with the throwaway `v0.2.0-rc.1` draft-release tag; delete the rc tag and draft afterwards.
7. Local publish + smoke (commands below); owner reviews logo assets, rendered README, changelog section and the published exe (checkpoint #2). Fixes applied in-slice.
8. Commit/push (`Slice 28: Release v0.2.0`); tag `v0.2.0`; push the tag; `gh run watch` to a green, published release.
## Acceptance criteria (testable)
- `/plan <statement>` passes the statement to the model; `/plan` alone still works with the default orientation task.
- Logo: owner-approved orange ballast-motif mark as `docs/brand/ballast-logo.svg`, small mark and 256px PNG; favicon replaced; window icon set (or its absence noted with the verified reason).
- README: logo hero, correct exe/zip names, desktop + `--web` run modes, WebView2 requirement, safety model, untested non-Windows note, roadmap, changelog link; no references to `Ballast.App`, `Ballast.exe` or a shipped treemap.
- `CHANGELOG.md`: intro + untested non-Windows note + `## v0.2.0` (Added/Changed/Fixed), user-facing, no slice numbers or internal names.
- Workflow: the throwaway `v0.2.0-rc.1` tag produces a green run with `Ballast_win-x64.zip` (smoke passed) as a draft release; the final `v0.2.0` tag produces the published release with the changelog section as body; a tag without a changelog section fails the workflow.
- `dotnet build` zero warnings, `dotnet test` green, `npm run build` clean.
- Checklist: C3/F2/H7/K4 ticked; O4 skipped; walkthrough log updated.
## Tests required
No new unit tests expected. If the changelog-section extraction is a script (PowerShell or JS), add a tiny node/pwsh check for it (section found / missing → non-zero exit). The workflow's smoke test is the real gate.
## How to run / test it (exact commands, what the owner should see)
```powershell
cd web; npm run build; cd ..
dotnet publish Ballast.Desktop -c Release -r win-x64
# → Ballast.Desktop\bin\Release\net10.0\win-x64\publish\Ballast.Desktop.exe
# smoke: & "Ballast.Desktop\bin\Release\net10.0\win-x64\publish\Ballast.Desktop.exe" --smoke-scan $env:TEMP   # exits 0
# owner: view README.md rendered (VS Code preview / GitHub) — logo + wording; read the CHANGELOG.md v0.2.0 section
# tag (only after both owner checkpoints): git tag v0.2.0; git push origin v0.2.0; gh run watch
```
## Risks / notes
- Do not tag before both owner checkpoints. If the release run still fails after 2 fix attempts, report it in Done notes and remove the tag so nothing broken is shipped.
- Logo: orange, not the app's purple (decision 84). Flat shapes; legible at 16px.
- The workflow only builds and packages — no product behavior change; Brief §6 untouched.
- rc tags must never appear as published releases.
- Linux/macOS jobs are compile-only; never claim they were tested (README/changelog note).
## Done notes
- Changed: brand assets from owner-picked C3 (`docs/brand/ballast-logo.svg`, `ballast-mark.svg`, `ballast-logo-256.png`, `ballast-icon.ico`, draft contact sheets); `web/public/favicon.svg` + `favicon.ico`/PNG equivalents + `index.html` links + sidebar brand mark; `Ballast.Desktop` exe/window icon (`WindowIcon.cs`, `ApplicationIcon` + embedded ico, `SetIconFile`); rewritten `README.md`; new `CHANGELOG.md` (v0.2.0 Added/Changed/Fixed); rebuilt `.github/workflows/release.yml` (changelog validation, win-x64 smoke + zip, compile-only cross-RID zips, draft-prerelease/published release with changelog body) + `scripts/changelog-section.mjs`/`.test.mjs`; `.pi/prompts/plan.md` gains `argument-hint` + `${@:-…}` task; checklist walkthrough log line; `docs/repo-map.md` + `docs/architecture.md`.
- Deviations from slice: prerelease tags (`v0.2.0-rc.1`) fall back to the base-version `## v0.2.0` section so the throwaway rc test can run; the release body is the changelog section plus an appended "Release assets" block naming each zip and labeling linux/macOS experimental. Cross-RID artifacts are published (never run) as zips, matching the README platform note. Logo: C3 chosen after two revision sheets (`logo-drafts-r2/r3.svg` kept in `docs/brand/`). Photino.NET 4.0.16 has `SetIconFile(string path)` only, so the embedded `.ico` is extracted to `%TEMP%\Ballast\ballast.ico` at window start; the exe icon also uses `ApplicationIcon` on Windows.
- Run it: `cd web; npm install; npm run build; cd ..; dotnet build; dotnet test`; `dotnet publish Ballast.Desktop -c Release -r win-x64`; smoke: `& ".\Ballast.Desktop\bin\Release\net10.0\win-x64\publish\Ballast.Desktop.exe" --smoke-scan $env:TEMP` (exits 0). Changelog check: `node scripts/changelog-section.test.mjs`. Release: push tag `vX.Y.Z` (or rc tag for draft), workflow `.github/workflows/release.yml`.
- Known issues / shortcuts: `/plan <text>` substitution needs `/reload` in an active pi session (template follows pi prompt-template docs); screenshots remain parked; O4 skipped as optional; Linux/macOS zips are compile-only and untested. Workflow verification: throwaway `v0.2.0-rc.1` run green — draft release with `Ballast_win-x64.zip` (published-exe smoke passed) + linux-x64/osx-arm64/osx-x64 zips, changelog body; `v9.9.9-nope` (no changelog section) failed at the changelog job as required; both tags and the rc draft deleted afterwards. Owner checkpoints: C3 chosen after two revision sheets (`logo-drafts-r2/r3.svg`); checkpoint #2 (logo assets, README, changelog, published exe) approved before the tag. Final `v0.2.0` tag run green → published GitHub release `Ballast v0.2.0` with `Ballast_win-x64.zip` (smoke passed) + 3 experimental zips and the changelog section as body; main CI green on the slice commit.
- Impacts later slices: every release needs a `## vX.Y.Z` section on top of `CHANGELOG.md` (the release job fails without it) and keeps the untested-non-Windows note; prerelease tags create draft releases only; `scripts/changelog-section.mjs` is the shared extractor (test via `node scripts/changelog-section.test.mjs`).
