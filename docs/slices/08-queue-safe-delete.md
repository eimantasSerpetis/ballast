# Slice 08: Cleanup queue + safe delete + undo
Effort: high (deletion, undo, protected paths — the only irreversible-danger slice)

## Goal
The full safe-cleanup chain: review → quota-aware delete to trash → action log → best-effort undo. Nothing is ever deleted silently or permanently without its own explicit confirmation.

## Depends on
Slice 07.

## Scope (in)
- Queue model: selected suggestions collected (path, size, rule, risk); totals
- Final review screen: item count, total size, per-risk breakdown, per-item list (dry-run view)
- Recycle-bin quota pre-check on Windows (per-volume capacity): oversized items flagged "will be **permanently** deleted" in a distinct section requiring a separate explicit confirm (checkbox + button); **permanent deletion never happens as a silent fallback**
- `IPlatformServices.MoveToTrash(paths)` — Windows via `IFileOperation` COM interop (verify exact API at implementation; record in Done notes); Linux/macOS: freedesktop trash stubs
- Protected-path re-check immediately before deletion (defense in depth)
- Action log (JSONL, `%LOCALAPPDATA%\Ballast`): path, size, dates, method (`trash`|`permanent`), trash destination, result, timestamp
- Undo: per-entry restore from trash, best effort, honest per-item failure reporting; `permanent` entries shown non-restorable
- Queue tab UI per `ui-design.md`: review dialog, deletion progress with per-item results, done summary ("Freed X GB"), Undo and Open-log actions
- CLI: `ballast clean report.json --dry-run` (preview only; real delete via CLI explicitly out of scope this slice)

## Out of scope
Real-drive deletion from CLI, scheduled cleanup, recycle-bin-emptying.

## Safety rules for the coding agent (mandatory)
- Destructive logic is tested ONLY against generated temp directories and the fake filesystem. Never run delete tests against real user directories (AGENTS.md rule).
- The owner personally performs the first real deletion test.

## Tasks (ordered, concrete)
1. Queue + review view models (dry-run, breakdowns)
2. Windows quota spike + `IFileOperation` interop spike; record findings in decisions.md
3. MoveToTrash + permanent path (gated) in Platform
4. Action log writer + restore
5. Queue tab UI flow end-to-end
6. Temp-dir integration tests (round-trip: trash → verify absent → restore → verify present)
7. CLI dry-run
8. Done notes

## Acceptance criteria (testable)
- Temp-dir integration test: files moved to bin, absent from origin, restorable; log entries match reality
- Oversized fixture (fake quota) is flagged permanent and requires the separate confirm; the normal confirm cannot delete it
- Protected-path re-check blocks a path injected into the queue post-review (unit test)
- Every deletion (success or failure) produces a log entry; failed restores report per-item reasons
- Owner's manual test: delete real temp files, see them in the bin, undo restores them

## Tests required
High coverage: quota flagging, gate logic, log write/read, restore round-trip, partial-failure handling — all on temp dirs / fake FS.

## How to run / test it (exact commands)
```powershell
dotnet test
dotnet run --project Ballast.Cli -- clean report.json --dry-run
dotnet run --project Ballast.App
# owner's manual real test: Suggestions → select temp items → Add to queue → Review → Delete → check bin → Undo
```

## Risks / notes
- `IFileOperation`/COM interop from .NET is the least-documented area; budget the spike first.
- Restore failures when the original path is occupied: surface, don't block the rest.
- If any part of the chain cannot be made provably safe, cut it from the slice rather than ship it half-safe — the queue can ship without undo.

## Done notes
- Changed:
- Deviations from slice:
- Run it:
- Known issues / shortcuts:
- Impacts later slices:
