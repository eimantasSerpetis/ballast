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
## Done notes (left empty; the coding agent fills this in using the format in AGENTS.md)
- Changed:
- Deviations from slice:
- Run it:
- Known issues / shortcuts:
- Impacts later slices:
