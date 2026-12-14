# Slice 23: Cleanup queue — cross-scan build & manage (no delete yet)
Effort: medium (queue state + add flows; no destructive endpoints — delete is slice 24)
## Goal
The cross-scan deletion queue (decision 58): server-side queue over the existing Core `CleanupQueue` model, persisted across restarts, fed from suggestions/stats/filters/tree rows, with risk badges, dedupe, protected-path rejection and missing-path flags.
## Depends on
Slice 22.
## Scope (in)
- Queue service (testable layer, fake FS/platform):
  - Entries: path, kind (file/folder), risk level, source scanId, size at add time. Dedupe by path (case-insensitive) — adding an existing path is a no-op (not an error).
  - Persistence: `%LOCALAPPDATA%\Ballast\queue.json`; survives restarts.
  - `GET /api/queue` re-verifies existence and flags missing paths (advisory flag, entry stays).
  - `POST /api/queue/add` (array of items), `POST /api/queue/remove`, `POST /api/queue/clear`.
  - Protected paths (Core `IProtectedPathCheck`) are rejected with a clear reason — they never enter the queue.
- UI:
  - Queue page (sidebar entry, replaces the placeholder): rows with path, size, risk badge, source scan, missing badge; per-item [Remove]; [Clear all]; count badge stays live.
  - Add-to-queue everywhere: [+] on Stats top-N rows, Filters results, Tree rows, Suggestions (checkbox + [Add checked] per group); every queueable row shows its risk level; protected rows show a lock glyph and no [+].
- Tests in `tests/Ballast.WebApi.Tests`: add/dedupe, protected rejection, missing-flag, persistence round trip, suggestions add flow, clear/remove.
## Out of scope
Anything destructive: dry-run, delete, undo, action log UI (24), the confirm-token guard (24), Ballast.App changes.
## Tasks (ordered, concrete)
1. Queue service + persistence + endpoints + tests.
2. Queue page UI.
3. [+] wiring on all four surfaces + risk display.
4. Walkthrough, repo-map/Done notes, CI.
## Acceptance criteria (testable)
- Queue items from two different scans in one browser session; badge counts match; restarting the host keeps the queue.
- Re-adding the same path doesn't duplicate; a protected path (e.g. `C:\Windows`) is rejected with a reason; deleting a queued file on disk then refreshing the queue shows the missing flag.
- Grep-verifiable: no route mutates or deletes anything on disk; queue file writes only under `%LOCALAPPDATA%\Ballast`.
## Tests required
Listed in scope.
## How to run / test it (exact commands, what the owner should see)
```powershell
cd web; npm install; npm run build; cd ..
dotnet run --project Ballast.WebApi   # scan → add from Suggestions/Stats/Tree → sidebar Queue (badge) shows them
dotnet test
```
## Risks / notes
- The queue is long-lived: keep it dumb (paths + metadata); never let it hold references to scan trees (they get evicted).
- Risk level must travel with the entry at add time — don't try to recompute it later from a stale tree.
## Done notes
- Changed: `Ballast.WebApi/QueueService.cs` (new; add with case-insensitive dedupe — duplicates are a no-op not an error — protected-path rejection with reason, remove/clear, list with advisory missing flags; risk + source scanId stored at add time and never recomputed) + `BallastPaths.QueuePath` (`queue.json`) + queue endpoints (GET /api/queue, POST /api/queue/add|remove|clear) in `Program.cs`; `IFileSystem` gained `FileExists` (RealFileSystem + all three test fakes); `TreeService`/`ResultsService` now flag protected rows (`isProtected` on NodeDto/ResultRowDto/SuggestionItemDto); Web: `QueueView.tsx` (full page: path/size/risk/source/missing badges, per-item [Remove], [Clear all]), `QueueBits.tsx` (shared RiskBadge/ProtectedLock/AddToQueueButton + `toQueueItem`), [+] + risk badges wired on Stats top-N, Filters results, Tree rows and Suggestions (checkboxes + [Add checked] per group, risk from the rule, unchecked by default per decision 12); App owns the live sidebar badge. Tests: `QueueServiceTests.cs` (12) + TreeService/ResultsService fixture updates. `docs/repo-map.md` + `docs/decisions.md` (decision 60) updated.
- Deviations from slice: (1) manually picked rows (Stats/Filters/Tree) queue as **review** risk — no rule means no honest safe/risky label; suggestions carry their rule's risk (recorded as decision 60); (2) protected flags are computed server-side on every queueable row type so the UI needs no path logic (Core `ProtectedPathCheck` semantics: roots + ancestors only, descendants stay queueable); (3) `IFileSystem` gained `FileExists` (Core + all fakes) for the missing-flag check — slice 24's delete-time re-verification will reuse it; (4) suggestion DTO assembly was rewritten from nested lambdas to a foreach (`ToGroup`) — the nested-lambda type inference broke with the new field and the explicit loop is clearer.
- Run it: `cd web; npm install; npm run build; cd ..; dotnet run --project Ballast.WebApi` → scan → add from Suggestions (checkbox + Add checked) / Stats / Filters / Tree → sidebar Queue badge counts → Queue page lists entries. Verified live: cross-scan entries in one queue, restart keeps the queue (`queue.json` round trip), deleting a queued file then re-listing shows `missing`, `C:\Windows` rejected with "protected system path — never queued", case-insensitive duplicate add is a no-op. Tests: `dotnet test` (339 passed).
- Known issues / shortcuts: queue add/remove/clear endpoints return per-item outcomes only on add (remove/clear return 204 — the UI refetches); a folder-sized `Bytes` is the tree's total at add time and can go stale (advisory by design — slice 24 re-verifies existence); suggestion item lists still unbounded per group (evidence capped 200 in Core, unchanged from slice 22).
- Impacts later slices: slice 24's delete flow reads the queue via `QueueService.List()` — entries already carry path/kind/size/risk/source; existence re-check at delete time can reuse `IFileSystem.FileExists`/`DirectoryExists`; the destructive-API confirm header (slice 24) must be added to a new `/api/queue/delete*` route — no existing route mutates anything on disk; the queue file is the only state, so slice 26's persistence work needs nothing else.
