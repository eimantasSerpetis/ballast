# Slice 14: Fix TrashInterop GUIDs + real-shell delete test harness
Effort: high (real deletion path: COM interop, error honesty, tests that move real files into the bin)

> Owner-requested after the slice-08 App flow failed on first real use. Runs **before** slice 09 (treemap):
> the core product promise (safe delete + undo) is broken without it. Diagnosed by the planner
> 2026-12-11 — see decisions.md #41 for the full evidence.

## Goal
Make real-shell deletion actually work (it never has — three wrong COM GUIDs), stop masking the real
error behind a generic "Not recycled" row, and give agents a CI-visible way to test the whole
delete chain without the GUI.

## Depends on
- Slice 08 (queue → review → delete → log → undo chain, delivered but broken on real OS).

## Scope (in)
1. **Fix the three wrong GUIDs** in `Ballast.Platform/TrashInterop.cs` (verified against SDK 10.0.14393.0
   headers `ShObjIdl.h` / `ShObjIdl_core.h` and a live STA round trip on the owner's machine):
   - `FileOperationClass` coclass: `{3AD05575-8857-4850-9277-11B85BDB8E9C}` →
     `3ad05575-8857-4850-9277-11b85bdb8e09` (registered → `%SystemRoot%\system32\windows.storage.dll`, ThreadingModel Apartment)
   - `IShellItem` interface GUID **and** the `IID_IShellItem` static used by
     `SHCreateItemFromParsingName`: `{43826D3E-EF8D-4757-9F6B-436560900288}` →
     `43826d1e-e718-42ee-bc55-a1e261c37bfe`
   - `IFileOperationProgressSink` interface GUID: `{9477C0F2-1A89-405C-8A23-A0D6B111696C}` →
     `04b0f1a7-9490-44bc-96e1-4296a31252e2`
   - `IFileOperation` `{947AAB5F-0A5C-4C13-B4D6-4BF7836FC9F8}` is **correct** — leave it.
   - Add a comment naming the SDK header each GUID was verified against, so future agents don't "fix" them back.
2. **Stop masking the real HRESULT**: `DeleteSink.Complete(operationHResult, …)` currently ignores its
   first parameter — make it store the HRESULT so the `catch` path in `MoveToTrash` reports the actual
   failure (e.g. `REGDB_E_CLASSNOTREG`) instead of the generic "Not recycled — …" text.
3. **Fix the success check**: `ToResult` requires `_hrDelete == 0`; the shell returns **success-severity
   non-zero** (`0x00270008` was observed on a successful recycle). Success = `SUCCEEDED(_hrDelete)`
   (severity bit clear) && destination non-null && !aborted. Failure text should keep including the
   formatted HRESULT.
4. **Agent test harness (the owner's ask)**:
   - Extend `tests/Ballast.IntegrationTests/TrashRoundTripTests.cs` (already gated on
     `BALLAST_TEST_TRASH`, already reproduces this bug headlessly — it failed in 125 ms on the owner's
     machine) with an **executor-level** round trip: self-created temp fixture → build
     `CleanupEntry` queue → `CleanupExecutor.DeleteToTrash` over real `PlatformServices` → assert
     per-item `DeletedToTrash` + non-null destinations + source paths gone → action-log lines are
     `IsRestorable` → `CleanupExecutor.Undo` → assert paths restored. Self-created temp dir only,
     exactly like the existing platform-level test.
   - Also assert a failing op surfaces a *real* error (e.g. queue a nonexistent temp path → row must
     NOT say the generic "Not recycled" text; must contain a specific HRESULT/error).
   - **Turn the gate on in CI**: set `BALLAST_TEST_TRASH=1` in `.github/workflows/ci.yml`
     (`windows-latest`) for the test step. The trash round trip is destructive-safe (self-created
     temp dir only), so CI can run the real shell path on every push — that is the "better way for
     agents to test this": a red CI today would have caught slice 08's bug before it shipped.
     `BALLAST_TEST_REALPATH` stays off (read-only contract, needs a real drive).
   - README/AGENTS commands note: local agents can run `BALLAST_TEST_TRASH=1 dotnet test` — no GUI needed.
5. Manual verification of the App flow (owner): Suggestions → queue → Review → Delete → items in bin → Undo.

## Out of scope
- `ballast clean --execute` (a sandboxed real-delete CLI; would amend decision 39) — **open question
  for the owner**, parked in scope.md. Agents get the gated integration tests; the owner gets the App flow.
- Permanent-delete (`DeletePermanently`) changes beyond the GUID fix it already inherits.
- Treemap (slice 09), packaging, AI.
- Any change to quota evaluation (decision 35) — `SHQueryRecycleBinW`/registry path works.

## Tasks (ordered, concrete)
1. Fix the three GUIDs + source-header comments in `TrashInterop.cs`; keep `[SupportedOSPlatform("windows")]`.
2. `DeleteSink.Complete`: store `operationHResult` (use it in the catch path; happy path passes 0).
3. `ToResult`: success = severity-clear `_hrDelete` + destination + !aborted; format failures with the HRESULT.
4. Re-run `BALLAST_TEST_TRASH=1 dotnet test tests/Ballast.IntegrationTests` — the existing round-trip test must go green (it is red on main today).
5. Add the executor-level round-trip test + real-error assertion (self-created temp dirs only).
6. Add `BALLAST_TEST_TRASH: 1` env to the CI test step; watch a full `gh run`.
7. Owner runs the App flow manually (items land in the bin, Undo restores).

## Acceptance criteria (testable)
- `BALLAST_TEST_TRASH=1 dotnet test tests/Ballast.IntegrationTests` passes locally: platform-level AND
  executor-level round trips green (delete → bin destination recorded → undo → restored).
- A queued **nonexistent** path yields a specific real error (contains a HRESULT/format detail), never the
  generic "Not recycled — the shell deleted or could not move the item" text.
- CI (windows-latest, gate on) is green; the trash tests ran (not skipped) in the run log.
- Manual App flow: delete moves real files to the bin with visible destinations; Undo restores them; the
  action log records truth.
- `dotnet build` zero warnings.

## Tests required
- Existing `TrashRoundTripTests` (gated) — must flip red → green.
- New executor-level integration test + real-error assertion (gated the same way).
- Existing unit tests stay green (no fake contracts change).

## How to run / test it (exact commands, what the owner should see)
```
$env:BALLAST_TEST_TRASH="1"; dotnet test tests/Ballast.IntegrationTests
# all trash tests pass, none skipped
dotnet test          # full suite green (REALPATH tests still skip)
dotnet run --project Ballast.App
# Suggestions → add items to queue → Review & delete… → Delete to Recycle Bin
# → per-item rows show "ok"; files gone from disk, visible in Recycle Bin → Undo restores them
```
Check the action log (`%LOCALAPPDATA%\Ballast\actions.jsonl`): `Method:"trash"` lines with
`Success:true` and real `TrashDestination` paths (e.g. `C:\$Recycle.Bin\S-…\$R…`).

## Risks / notes
- `0x00270008` from `PostDeleteItem` is an empirical observation on one Windows 11 machine; severity-based
  success is the safe general rule. If a future machine returns failure HRESULTs with the severity bit clear
  (shouldn't happen), the destination-presence check still guards.
- The bin quota read path (`SHQueryRecycleBinW` + BitBucket registry) was never affected — no change there.
- CI runners wipe the bin between jobs; no cross-run state assumptions in the tests.
- Permanent delete (same CLSID fix) gets exercised only by unit fakes; its real-shell path is covered by the
  same CoCreate as trash — acceptable, it shares the code path.

## Done notes (left empty; the coding agent fills this in using the format in AGENTS.md)
- Changed: `Ballast.Platform/TrashInterop.cs` (three GUIDs fixed with SDK-header comments; `DeleteSink.Complete` stores the operation HRESULT in a separate `_hrOperation` field and `ToResult` succeeds only when !aborted && severity-clear `_hrDelete` && severity-clear `_hrOperation` && destination non-null — failures format the real HRESULT; the last-resort text now embeds the PostDeleteItem HRESULT so it is never fully generic); `Ballast.Platform/RecycleBinFile.cs` (three restore-layer fixes, see decision #42); `tests/Ballast.IntegrationTests/TrashRoundTripTests.cs` (new executor-level queue round trip incl. a directory entry + nonexistent-path real-error test); `.github/workflows/ci.yml` (`BALLAST_TEST_TRASH: 1` on the test step); README.md + AGENTS.md command notes; docs/decisions.md #42; docs/repo-map.md.
- Deviations from slice: (1) `Complete` stores the HRESULT in a separate `_hrOperation` field instead of overwriting `_hrDelete`, so a per-item PostDeleteItem failure HRESULT is never masked by the happy path's `Complete(0, …)` — strictly more honest, same acceptance behavior. (2) Slice scope said only GUIDs + HRESULT honesty, but the restore layer had never run against a real bin and was broken three ways (`$`-prefix in `MetadataPathOf`, v2 `$I` name length includes the null terminator, directory `$R` entries rejected) — fixed as part of this slice because the acceptance criteria ("undo restores them") are unmeetable without it; recorded as decision #42. (3) Verified live via a throwaway STA repro (deleted).
- Run it: `$env:BALLAST_TEST_TRASH="1"; dotnet test tests/Ballast.IntegrationTests` → 7 passed / 0 failed (3 REALPATH tests skip); `dotnet build` 0 warnings; `dotnet test` full suite green.
- Known issues / shortcuts: the executor-level queue test covers two files + one directory (inner file not queued separately); permanent delete's real-shell path is covered only via the shared CoCreate code path (per slice Risks). Owner manual App-flow verification (task 7) still pending — everything the flow uses is covered by the round-trip tests.
- Impacts later slices: none. No interface changes; `RecycleBinFile`/`TrashInterop` stay internal to Platform; CI now runs the trash gate on every push, so flaky shell behavior would surface as red CI.