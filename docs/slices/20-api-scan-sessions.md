# Slice 20: API rework — scan sessions, history store, explorer endpoints
Effort: medium (established layering from slice 19; no destructive logic; session/history state is the only new design surface)
## Goal
Turn the single-scan prototype API into the cutover backend: scanId-addressed scans with retained results, an on-disk scan-history store (metadata only — decision 58), and explorer endpoints (arbitrary-path listing with non-recursive quick stats). The prototype web UI keeps working.
## Depends on
Slice 19. Slices 16–18 are cancelled (decision 57) — ignore them.
## Scope (in)
- `ScanSession` (id, target, status, startedUtc, duration, files/folders/bytes, result `SizeNode` ref) + `ScanSessionStore`: retains the last 3 completed trees in memory (constant, evict oldest), one active scan at a time (409 unchanged).
- `HistoryStore`: persists scan metadata to `%LOCALAPPDATA%\Ballast\history.json` (path, startedUtc, durationMs, status, files, folders, bytes; newest first, cap 100 entries), appended at scan completion and cancel.
- Endpoint rework (thin hand-written DTOs, decision 51):
  - `POST /api/scan` → 202 `{scanId}`; `GET /api/scan/{id}/progress` (SSE, events "progress"/"done" unchanged); `POST /api/scan/{id}/cancel`; 404 unknown session id.
  - `GET /api/tree/children?scanId=&path=` (slice-19 semantics, scoped to a session).
  - `GET /api/targets` gains a `history` array (metadata rows).
- New `GET /api/explorer/list?path=`: rows (name, path, isDir, size, modified, reparse flag) + current-folder quick stats (direct-child file count, direct-child folder count, aggregate direct-child size). Access-denied entries become `accessDenied` stub rows (still visible, no details); never a 500. 404 unknown path. Enumeration aborts on client disconnect. Testable service layer over `IFileSystem` like the existing services.
- `web/`: minimal patches only (scanId plumbing) so the slice-19 walkthrough stays green. No new screens.
- Tests in `tests/Ballast.WebApi.Tests`: session lifecycle (start/409/cancel/complete/404), retention eviction, history persistence round trip + cap, explorer listing + quick stats + access-denied + reparse rows, tree children per scanId.
## Out of scope
Sidebar/explorer/results UI (slices 21–22), queue and delete (23–24), full-tree persistence (26), any change to `Ballast.App` or Core scanning.
## Tasks (ordered, concrete)
1. `ScanSession`/`ScanSessionStore` + `ScanHost` rework to sessions; DTO updates.
2. `HistoryStore` + `history` in `/api/targets`.
3. `ExplorerService` + `GET /api/explorer/list` (fake-FS testable; disconnect abort).
4. `web/` scanId plumbing (SSE URL, tree calls).
5. Tests as listed.
6. Update `docs/repo-map.md` + `docs/architecture.md` (WebApi section), fill Done notes; `dotnet build`/`dotnet test` green Node-free; push, watch CI.
## Acceptance criteria (testable)
- Curl walk: start scan → id; SSE progress per id; children per scanId (404 bad id); `/api/explorer/list?path=C:\` returns rows + quick stats; a no-access folder yields `accessDenied` stub rows; `/api/targets` includes history; restart host → history intact (metadata), recents intact.
- Slice-19 browser walkthrough (home → scan → tree) still passes.
- `dotnet test` green; `dotnet build` Node-free; CI green.
## Tests required
Listed in scope (session lifecycle, retention, history store, explorer service).
## How to run / test it (exact commands, what the owner should see)
```powershell
dotnet run --project Ballast.WebApi   # http://127.0.0.1:5155 — prototype walkthrough still works
# in another shell: curl http://127.0.0.1:5155/api/explorer/list?path=C:%5C
dotnet test
```
## Risks / notes
- Retained trees eat memory (~tens of MB per large scan): keep the retention cap at 3, note measured size in Done notes.
- Quick stats must be one non-recursive enumeration — do NOT touch `Scanner` here.
- Path handling stays case-insensitive (decision 52).
## Done notes (left empty; the coding agent fills this in using the format in AGENTS.md)
- Changed:
- Deviations from slice:
- Run it:
- Known issues / shortcuts:
- Impacts later slices:
