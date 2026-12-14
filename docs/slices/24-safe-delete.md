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
## Done notes (left empty; the coding agent fills this in using the format in AGENTS.md)
- Changed:
- Deviations from slice:
- Run it:
- Known issues / shortcuts:
- Impacts later slices:
