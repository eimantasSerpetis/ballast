# Slice 24: Safe delete — dry-run, per-item + delete-all, confirmation, undo
Effort: high (destructive surface: Brief §6 applies in full; ported test coverage is the gate for removing the Avalonia app)
## Goal
The destructive chain behind the queue, with the loopback confirmation guard, porting the Avalonia app's tested review/undo flow to the Web API: dry-run → confirmation → delete (trash or gated permanent) → per-item results → action log → undo.
## Depends on
Slice 23.
## Scope (in)
- Session confirm guard (Brief §6 transport): startup-generated random token embedded in the served app; destructive routes require header `X-Ballast-Confirm: <token>` AND an explicit `confirmed=true` payload; anything else → 400. No CORS anywhere. Token never logged.
- Endpoints (all orchestrate Core `CleanupExecutor` — no deletion logic leaves Core):
  - `POST /api/queue/dry-run` — quota-aware (`TrashQuotaEvaluator`); flags oversized items for the permanent gate; returns totals + per-risk breakdown + missing report.
  - `POST /api/queue/delete` `{paths[]}` and `POST /api/queue/delete-all` — protected re-check → existence re-verify (missing = reported result, not fatal) → trash or gated permanent → per-item results → action log entries; removes successful entries from the queue.
  - `POST /api/queue/undo` — best-effort restore of the last batch.
  - `GET /api/queue/log` — tail of `actions.jsonl`.
- UI (queue page):
  - [Delete all] opens the confirmation dialog: risk-summary totals + permanent-gate items + missing report + explicit confirm button.
  - Per-item [Delete] with the same guard.
  - Dry-run review step (as in the Avalonia app): quota totals, per-risk breakdown, oversized/permanent flags.
  - Results view: recycled / permanent / failed / missing rows; [Undo last batch]; [Open log].
- Tests in `tests/Ballast.WebApi.Tests`:
  - **Port the queue-flow coverage from `tests/Ballast.App.Tests`** (review flow, permanent gate, undo, log) — this is the precondition for removing the Avalonia app (slice 25).
  - Guard: requests without header/confirm → 400; no CORS routes (grep-test or route-listing test).
  - Staleness: queued path missing at delete time → reported, batch continues.
- Trash round trip stays as-is: `$env:BALLAST_TEST_TRASH="1"; dotnet test tests/Ballast.IntegrationTests`.
## Out of scope
Removing `Ballast.App` (25 — this slice only ports coverage), suggestions changes, AI, Ballast.App UI fixes.
## Tasks (ordered, concrete)
1. Confirm-token plumbing (host startup → served app → request header) + guard tests.
2. Dry-run endpoint + review UI.
3. Delete endpoints (per-item + delete-all) + results view.
4. Undo + log view.
5. Confirmation dialog with risk breakdown.
6. Port App.Tests queue-flow coverage; full dotnet test + trash round trip.
7. Walkthrough on self-created temp data, repo-map/Done notes, CI.
## Acceptance criteria (testable)
- End-to-end on a self-created temp tree: queue temp files from a scan → dry-run → confirm dialog shows breakdown → delete-all → per-item results → undo → files restored; queue emptied of successful items.
- A queued path deleted behind the app's back shows up as "missing" in dry-run and results; the rest of the batch succeeds.
- `curl` POST to any destructive route without the confirm header → 400.
- `$env:BALLAST_TEST_TRASH="1"; dotnet test tests/Ballast.IntegrationTests` green; full `dotnet test` green.
## Tests required
Listed in scope. No destructive operation ever runs outside Core's executor + gated integration tests.
## How to run / test it (exact commands, what the owner should see)
```powershell
cd web; npm install; npm run build; cd ..
dotnet run --project Ballast.WebApi   # queue temp files → dry-run → confirm → delete → undo
$env:BALLAST_TEST_TRASH="1"; dotnet test tests/Ballast.IntegrationTests
dotnet test
```
## Risks / notes
- This slice defines the API surface other local processes could reach: loopback-only binding, no CORS, confirm header, explicit confirm payload — all four, tested.
- Keep the confirmation dialog's numbers sourced from the same dry-run DTO the server used — never client-recomputed totals.
- Never weaken Brief §6. If something can't be done safely in one session, cut it into the next slice rather than shortcutting.
## Done notes
- Changed: `Ballast.WebApi/ConfirmGuard.cs` (new — per-startup random token, `X-Ballast-Confirm` header + `confirmed=true` payload required on delete/delete-all/undo, token injected into served HTML via a response middleware in `Program.cs`, never logged/never over a JSON route), `Ballast.WebApi/QueueCleanupService.cs` (new — all deletion orchestrated through Core `CleanupExecutor`: quota-aware dry-run, guarded trash/permanent batches, missing = reported result, successful entries removed from the queue, one-shot in-memory undo, log tail), `QueueService.cs` (+`ListWithFlags`), `Dtos.cs` (slice-24 DTOs), queue endpoints in `Program.cs` (+ `public partial class Program` test anchor); Web: `QueueView.tsx` (dry-run review panel, confirmation dialog with server-dry-run numbers — risk totals, permanent gate with explicit checkbox, missing report — per-item [Delete] + [Delete all…], results rows, [Undo last batch], [Open log]), `api.ts` (confirm-header client + DTOs), `index.css`. Tests: `QueueCleanupServiceTests` (12, queue-flow coverage ported from App.Tests incl. permanent gate, protected re-check, undo failures, log contract), `ConfirmGuardTests` (hosted: 400s + no-CORS + token-in-HTML; unit: guard truth table), `FakePlatform.cs` (new). `Directory.Packages.props` + `docs/decisions.md` (61, 62) + `docs/repo-map.md` updated.
- Deviations from slice: (1) dry-run is a POST but intentionally NOT guarded — it is read-only, matching the unguarded GET /api/queue from slice 23; the guard covers delete/delete-all/undo; (2) quota-gated (oversized) items in trash mode are reported as `failed` with a "permanent confirmation required" error and stay queued, keeping the slice's four result statuses (recycled/permanent/failed/missing) — recorded as decision 62; (3) entries deleted permanently while `confirmed=false` produce logged failed rows via the executor (defense in depth) — the endpoint guard already refuses such requests with 400; (4) undo is guarded like the destructive routes (it manipulates the trash); (5) a new test-only package `Microsoft.AspNetCore.Mvc.Testing` hosts the guard tests (justified in decision 61).
- Run it: `cd web; npm install; npm run build; cd ..; dotnet run --project Ballast.WebApi` → queue items → [Dry run] / [Delete all…] → confirm dialog → delete → results → [Undo last batch] / [Open log]. Verified live on self-created temp files: queue → dry-run → per-item delete → missing reported for a path deleted behind the app's back (batch continued) → recycled to the real recycle bin → undo restored the file with content intact; `curl` without header/unconfirmed/wrong-token → 400 on all three destructive routes; preflight carries no CORS headers. Tests: `dotnet test` (366 passed; WebApi.Tests 80 incl. the ported coverage), `$env:BALLAST_TEST_TRASH="1"; dotnet test tests/Ballast.IntegrationTests` green (7 passed incl. the executor-level trash round trip).
- Known issues / shortcuts: `CleanupEntry.ModifiedUtc` is the record default in action-log lines (QueueEntry carries no modified time — queue.json schema left untouched; harmless, the log's own timestamp is authoritative); undo is one-shot and held only in host memory (a restart clears undoability; entries were already removed from the queue); undo does not re-queue restored items (matches the App's flow); walkthrough ran against the real `%LOCALAPPDATA%\Ballast` app-data (`Environment.GetFolderPath` ignores a LOCALAPPDATA env override), so only per-item deletes on self-created temp paths were exercised live — delete-all + permanent gate covered by unit tests.
- Impacts later slices: slice 25 can delete `Ballast.App` + `tests/Ballast.App.Tests` — the queue-flow coverage now lives in `tests/Ballast.WebApi.Tests/QueueCleanupServiceTests.cs` (also remove the `--smoke-scan` release path in `Ballast.App/Program.cs` or re-home it, and drop the App publish profiles/release workflow RID sources with it); the confirm-guard header must be added to any new destructive route (pattern: `Guarded(request, confirmed, …)` in `Program.cs`); slice 28's release should bump to v0.2.0 as planned.
