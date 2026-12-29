# Slice 30: QA gate — coder test round + owner checklist
Effort: high (edge cases around the delete chain and scan lifecycle; ends in an owner walkthrough that gates the release)
## Goal
Harden the app before v0.2.0 with two legs: (a) the coder deepens automated coverage on weak spots and edge cases, fixing what falls out; (b) the owner gets a clearly defined, checkable manual QA plan (`docs/qa-checklist.md`) and walks it item by item.
## Depends on
Slices 29, 31 and 32 (test against the final Suggestions UI and the Explorer context menu). Order per decision 77: 31 → 32 → this slice → release 28.
## Scope (in)
### Coder leg — automated
- Hosted end-to-end flows (`Microsoft.AspNetCore.Mvc.Testing`, slice-24 pattern): scan → tree/stats/filters/suggestions → queue add → dry-run → guarded delete (trash mode) → undo → log tail, on the fake filesystem.
- Adversarial / edge-case coverage where it's thin:
  - Paths: unicode, very long paths, names with trailing dots/spaces (Windows quirks), reserved device names.
  - Scan lifecycle: cancel mid-scan then rescan same target; SSE disconnect mid-scan; 409 while running; three-session retention eviction during active queries.
  - Explorer: nonexistent path, drive root, empty folder, access-denied stubs mixed with normal rows.
  - Queue: persistence corrupt-file tolerance, dedupe of case-variant duplicates, protected rejection, missing-at-delete-time reporting, quota permanent-gate, undo-after-restart semantics (decision 62 — must surface honestly in the UI).
  - Confirm guard: regressions on all destructive routes (header + payload + no-CORS).
- Fix what these tests expose (small fixes in-slice; big ones become pre-release slices — decision 67).
### Owner leg — manual
- Suggestion items follow decisions 72–74: three risk columns side by side at ≥1100px and stacked at 560×400; a rule with >50 matches shows folder rows (10 largest + a "… more" row); expanding a folder shows one level; the size filter works in both scopes (matched files / folder total); checking a folder row and pressing [Add checked] queues the matched files only (the folder itself is never queued).
- Explorer menu items (decision 76): right-click / Menu key / ⋯ button on a row in Tree, Stats, Filters, Suggestions and Queue opens the menu; Open/Show in File Explorer works for folders and files in window and `--web` modes; a missing path shows a message.
- `docs/qa-checklist.md`: numbered checkbox items grouped by area (install/publish, window mode, `--web` mode, home/sidebar, explorer, scan + progress + cancel, results tabs, suggestions (columns, folder rows, filters, group → queue), Explorer context menu, queue delete flows + confirmation + undo, history, error states, responsive widths, light+dark themes). Each item: exact steps + expected result.
- The checklist also covers the owner checks left open in the slice 29 Done notes: both-theme contrast sweep, theme persistence across reload/window restart, no-flash first paint, 560×400 window clamp, and the theme toggle with a long list displayed (slice 31 measures it; the owner confirms it).
- Owner walks the checklist on the local build (`dotnet run --project Ballast.Desktop`) **and** on the published exe; records pass/fail.
- Fix round for the failures the owner finds (same rule: small now, slice if big).
## Out of scope
New features, perf work beyond what a test exposes, CI changes beyond adding the new tests to the normal run, load/stress testing, linux/macOS verification.
## Tasks (ordered, concrete)
1. End-to-end hosted flow tests (happy path through the safety chain).
2. Adversarial/edge-case tests per the list above; triage failures into fix-now vs. slice.
3. Fix round; keep suites green and warning-free.
4. Write `docs/qa-checklist.md`; sanity-walk it once on the local build so every item is executable as written.
5. Owner walks the checklist (local build + published exe); coder fixes what falls out; re-walk failed items only.
6. Docs: decisions/repo-map if structure changed; Done notes.
## Acceptance criteria (testable)
- All new tests green in CI; `dotnet test` clean with zero warnings.
- `docs/qa-checklist.md` exists and every item is independently executable (no ambiguity the owner has to guess through).
- Owner has walked the full checklist with no open blockers on the published exe.
## Tests required
The new ones (e2e + edge cases). Owner manual gate is the release condition.
## How to run / test it (exact commands, what the owner should see)
```powershell
dotnet test
cd web; npm run build; cd ..
dotnet publish Ballast.Desktop -c Release -r win-x64   # owner gate target
# owner: open docs/qa-checklist.md, check items off one by one on the published exe
```
## Risks / notes
- Edge-case "fixes" can balloon: triage strictly — correctness/safety bugs fix now; cosmetics and nice-to-haves go to the backlog.
- The checklist is a release artifact: write it so a future owner can re-run it for v0.3.0 (no slice-specific wording).
- Do not weaken the safety chain to make a test pass; if a §6 rule blocks a scenario, that's a finding, not a bug.
## Done notes
- Changed: New hosted test rig `tests/Ballast.WebApi.Tests/HostedBallast.cs` + `EndToEndFlowTests.cs` (scan → tree/stats/largest/filter/suggestions → queue add/group/filter/dedupe/protected → dry-run quota gate → guarded trash delete → undo → permanent delete → log tail), `ScanLifecycleHostedTests.cs` (cancel/rescan, 409, SSE disconnect, retention eviction under active queries), `PathEdgeCaseTests.cs` (unicode/long/trailing-dot/space/reserved names + explorer edge API), `ConfirmGuardRegressionTests.cs` (all destructive routes matrix); edge tests added to Core `ScannerTests`/`ActionLogTests`, WebApi `QueueServiceTests`/`QueueCleanupServiceTests`/`ExplorerServiceTests`. Fixes exposed: SSE no longer buffered by confirm-token middleware (API routes pass through untouched; only HTML pages buffered), result endpoints snapshot `session.Result` once (no 200 `null` during retention eviction), `QueueService.Load` drops corrupt/partial rows, `ActionLog.Read` skips JSON `null` lines, queue UI states undo is in-memory and cleared by restart. Docs: `docs/qa-checklist.md` (numbered owner release-gate checklist with fixture script), `docs/repo-map.md`, `docs/ui-design.md`.
- Deviations from slice: none material. Owner leg (visual walkthrough of `docs/qa-checklist.md` on local build + published exe) cannot be performed by the coding session; the coding session verified build/web-build/publish/smoke-scan and the checklist's API/technical paths via hosted tests. Owner must walk the checklist and record pass/fail before the release tag.
- Run it: `dotnet test` → 180 Core + 140 WebApi + 8 Desktop passed, 4 integration passed / 6 skipped, 0 warnings. `cd web; npm run build` clean. `dotnet publish Ballast.Desktop -c Release -r win-x64` produced `Ballast.Desktop\bin\Release\net10.0\win-x64\publish\Ballast.Desktop.exe`; `--smoke-scan <temp dir>` exited 0. Owner walkthrough: `docs/qa-checklist.md` (start with A5 fixture, run published exe or `dotnet run --project Ballast.Desktop` / `-- --web`).
- Known issues / shortcuts: visual/responsive/theme/Explorer-context-menu/delete-recycle-bin items remain owner-verified only; automated tests use the fake filesystem/platform. The QA fixture's locked folder depends on `icacls /deny` working for the owner's account (checklist notes the skip). Action log/recents/history written to real `%LOCALAPPDATA%\Ballast` during manual `--smoke-scan`/app runs are runtime state, not committed.
- Impacts later slices: slice 28 release must wait for the owner's completed `docs/qa-checklist.md` (no open blockers on the published exe). New regression surfaces CI already runs via `dotnet test`; no CI workflow changes. `POST /api/shell/reveal`, `/api/queue/*` and scan endpoints retain existing contracts; SSE now streams live progress as clients expect.
- Owner walkthrough result (2026-12-29, planner triage): 67 items checked; delete flow blocked at J7 (stale confirm token), scan progress/cancel on fast disks (F2/K4/C3), queue layout (H7/H8) and small cosmetics (G1/G6/F5) open. Triaged in decisions 79–82 → slices 33 (fix round), 34 (scan responsiveness), 35 (queue path/columns); owner notes in `docs/qa-checklist.md` "Walkthrough log". The release gate stays: no open blockers on the published exe before the `v0.2.0` tag.
