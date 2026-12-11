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
- Changed: `Ballast.Core/Cleanup/` (new: `CleanupQueue.cs` — `CleanupEntry`/`CleanupTotals`/`CleanupQueueBuilder`; `TrashQuotaEvaluator.cs` — `TrashVolume.RootOf` + quota pre-check; `CleanupExecutor.cs` — the safe-delete chain with gated permanent path and best-effort undo; `ActionLog.cs` — JSONL log with "trash"/"permanent"/"restore" methods); `Ballast.Core/Platform/IPlatformServices.cs` gained the trash contract (`SupportsTrash`, `GetTrashQuota`, `MoveToTrash`, `RestoreFromTrash`, `PermanentDelete`); `Ballast.Platform` (new `TrashInterop.cs` — `IFileOperation` interop + quota; `RecycleBinFile.cs` — `$I`/`$R` strict restore; `BallastPaths.cs`; `PlatformServices.cs` wired, `StaRunner`); `Ballast.Cli/Program.cs` (`clean <report.json> --dry-run`, real delete refused); `Ballast.App` (new `QueueTabViewModel.cs` with `ReviewViewModel` + `CleanupPhase.cs`, `Views/QueueTabView.axaml(.cs)`, `MainView.axaml` wired, Suggestions AddToQueue real, `MainViewModel` queue hand-off, `App.axaml.cs` open-log); tests: Core `CleanupQueueBuilderTests`, `TrashQuotaEvaluatorTests`, `ActionLogTests` + `CleanupExecutorTests`, App `QueueTabViewModelTests` (+ upgraded `FakePlatformServices`), Integration `TrashRoundTripTests`.
- Deviations from slice: (1) `IFileOperation` exact usage (slice asked to record it): `IFileOperation::DeleteItem` on a dedicated STA thread, flags `FOF_ALLOWUNDO | FOFX_RECYCLEONDELETE | FOF_SILENT | FOF_NOCONFIRMATION | FOF_NOERRORUI | FOF_WANTNUKEWARNING`, per-item `IFileOperationProgressSink.PostDeleteItem` reports the real bin destination; permanent delete = same shell path without undo flags + `FOFX_EARLYFAILURE` (decisions 35–37). (2) Restore is a strict `$I`/`$R` metadata parse, not shell verbs (decision 36). (3) `TrashVolume.RootOf` normalizes UNC roots with a trailing separator (`Path.GetPathRoot` returns `\\server\share` bare; callers compare roots as dict keys). (4) `ReviewViewModel.Confirmed/Cancelled` are subscribed in `QueueTabViewModel.BuildReview` (they were unreachable before this session — confirm buttons would have been dead UI). (5) A 3rd integration gate, `BALLAST_TEST_TRASH`, exists because the round-trip test is destructive-safe (self-created temp dir only) while `BALLAST_TEST_REALPATH` is read-only by contract.
- Run it: `dotnet test` (all green: Core 131, App 67, Integration 8 with 4 skipped); `dotnet run --project Ballast.Cli -- clean <report.json> --dry-run`; `dotnet run --project Ballast.App` → Suggestions → select → Add to queue → Review → Delete → Undo; opt-in real trash round trip: `$env:BALLAST_TEST_TRASH="1"; dotnet test tests/Ballast.IntegrationTests`.
- Known issues / shortcuts: quota cap is an approximation (BitBucket `MaxCapacity` HKCU→HKLM per volume GUID, else 10% of volume size; usage from `SHQueryRecycleBinW`) — unknown quota keeps items in the normal trash section (decision 35); undo is best-effort with per-item failure reporting; restore refuses entries whose original path is occupied (reported, not overwritten); the owner's first real deletion test (App flow) is still pending; CLI real delete intentionally refused (decision 39).
- Follow-up defect (owner's manual test) — fixed: "Add selected to queue" left the queue empty with the selection consumed. Root cause was NOT the tab switch (the diagnosis lead about `QueueTabIndex=4` vs "4 tabs" was stale: `MainView.axaml` has 5 tabs — the Treemap placeholder already sits at index 1 since slice 04 — so index 4 is valid and was kept unchanged). Real cause: `CleanupQueueBuilder.Build` enumerated its source twice, and the hand-off passes a lazy `Select` projection, so the second enumeration created fresh `CleanupEntry` instances that the reference-equality final filter silently dropped → `AddEntries` stored nothing. Fix: `Build` materializes its input once (Core), `SuggestionsTabViewModel.AddToQueue` now hands off before unchecking and keeps the selection + shows the error in the tab if a handler throws (decision 40); stale button tooltip updated. Regression tests: `MainViewModelTests.AddToQueue_HandsCheckedSuggestionsToQueue_AndSwitchesToTheQueueTab` (failed before the fix), `SuggestionsTabViewModelTests.AddToQueue_WhenHandlerThrows_KeepsSelectionAndReports`, `CleanupQueueBuilderTests.Lazy_Projection_Input_Is_Kept`.
- Impacts later slices: `IPlatformServices` now has 5 trash methods — any new `IPlatformServices` fake must implement them (App.Tests `FakePlatformServices` is the pattern); `ActionLog` format (JSONL, 9 fields, `IsRestorable` rule) is the audit-trail contract for slice 10's log viewer and any future "restore from log" feature; `CleanupEntry.ModifiedUtc` is populated from suggestion evidence for future sort orders; `CleanupQueueBuilder.Build` is now safe for lazy/non-re-enumerable inputs (do not reintroduce multi-pass enumeration over the raw parameter); `MainViewModel.QueueTabIndex = 4` is coupled to the Treemap placeholder staying at TabControl index 1 in `MainView.axaml` — slice 09 fills that existing placeholder and must not move it (reminder also in backlog.md).
