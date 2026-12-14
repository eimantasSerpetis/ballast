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
- Changed: `Ballast.WebApi` reworked to scan sessions — new `ScanSession.cs` (`ScanSession` + `ScanSessionStore`: all metadata kept, last 3 completed trees retained, oldest evicted), `ScanHost.cs` executes per-session (TryStart → session id, per-id Cancel/snapshot/summary, `onFinished` hook), new `HistoryStore.cs` (`%LOCALAPPDATA%\Ballast\history.json`, newest first, cap 100) wired in `Program.cs` for completion + cancel, new `ExplorerService.cs` (one non-recursive enumeration + direct-child quick stats, locked children probed one read deep → `accessDenied` stub rows, disconnect abort). `TreeService` now takes a session's `ScanResult`; `TargetsService`/`Dtos` gained `history`; endpoints reworked to `POST /api/scan` → 202 `{scanId}`, `/api/scan/{id}/progress` SSE, `/api/scan/{id}/cancel`, `/api/tree/children?scanId=`, `/api/explorer/list?path=`. `BallastPaths.HistoryPath` added (Platform). `web/` minimal scanId plumbing (api.ts, App.tsx, ProgressView, TreeView); no new screens. Tests: `HistoryStoreTests`, `ExplorerServiceTests` added, `ScanHostTests`/`TreeServiceTests`/`TargetsServiceTests`/`FakeFs` updated (27 tests). `docs/repo-map.md` + `docs/architecture.md` updated.
- Deviations from slice: none in scope. Interpretation choices for the explorer contract (recorded in `docs/architecture.md`): "access-denied entries become stub rows" = locked *child* directories, detected by one cheap non-recursive `ReadDirectory` probe per directory row (still no size recursion, `Scanner` untouched); a locked *target* returns 200 with `accessDenied: true` + empty rows + zero stats instead of an error ("never a 500"). `/api/scan/{id}/cancel` on a non-running session → 409 (unknown id → 404). Failed scans fire the finished hook but are not appended to history (slice wording: completion and cancel).
- Run it: `cd web; npm install; npm run build; cd ..; dotnet run --project Ballast.WebApi` → http://127.0.0.1:5155. Verified walk: POST /api/scan → 202 `{scanId}`; SSE progress ticks live and terminal `done` carries the summary; children per scanId (404 bad id, 409 while that scan runs, 202-then-409 double start); `/api/explorer/list?path=C:\` rows + stats (10 files / 21 folders / ~15.6 GB direct-child size), `C:\System Volume Information` → `accessDenied: true`, locked rows visible in the parent listing (Documents and Settings, System Volume Information); unknown path 404; cancel 204 → done → history row `cancelled`, re-cancel 409; host restart → history + recents intact. `dotnet test` green (168 Core, 108 App, 27 WebApi, 4+6 skipped); `dotnet build` 0 warnings, Node-free.
- Known issues / shortcuts: the explorer's per-directory-child lock probe is O(directory children) reads — fine for normal folders, could add latency on folders with thousands of direct subfolders (client disconnect aborts it; park a cheaper probe in backlog if slice 21 shows it). Retained-tree memory not precisely measured — cap stays 3 per the slice constant; session metadata kept for the host lifetime (tiny records). Slice-19 quirk resolved as a side effect: terminal snapshots now freeze at the session summary numbers instead of zeroing.
- Impacts later slices: API contract for slices 21–28 settled — `scanId` addressing everywhere, `/api/explorer/list` shape (`ExplorerRowDto`: name/path/isDir/size/modifiedUtc/isReparsePoint/accessDenied + `Stats` fileCount/folderCount/totalSize), `/api/targets.history[]` metadata rows ready for the sidebar. Old `/api/scan/progress` and `/api/scan/cancel` (no id) are gone — UI uses per-id routes. Session metadata is host-lifetime only; a host restart loses active/completed sessions but not history/recents. Slice 26 must keep the history store shape when adding full-tree persistence.
