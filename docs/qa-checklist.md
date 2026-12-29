# Ballast QA checklist

Release-gate walkthrough for a Ballast build. Run every item on the **published exe** unless an item says otherwise; where noted, also run on the local `dotnet run` build. Record pass/fail next to each item (or in the sign-off table at the bottom) and file any failure with the item number.

Commands assume the repository root as the current directory and PowerShell. Replace `<QA>` with the fixture folder created in A5.

## 0. Safety rules for the walkthrough

- Only perform destructive actions on the self-created fixture folder `<QA>` under `%TEMP%`. Never delete, queue-delete, or permanently delete anything outside `<QA>`.
- Scanning is read-only; it is safe to scan real folders for progress/cancel checks (e.g. `C:\Windows\System32`), but never queue or delete anything from them.
- Never commit `%LOCALAPPDATA%\Ballast` files or any secrets.

## A. Build, publish, fixture

- [ ] **A1. Tests and build are clean.** Steps: `dotnet build` then `dotnet test`. Expected: build succeeds with zero warnings; all tests pass (real-drive integration tests show skipped unless `BALLAST_TEST_REALPATH` is set).
- [ ] **A2. Web UI builds.** Steps: `cd web; npm install; npm run build; cd ..`. Expected: TypeScript/Vite build succeeds and `web/dist` is produced with no errors.
- [ ] **A3. Publish the desktop exe.** Steps: `dotnet publish Ballast.Desktop -c Release -r win-x64`. Expected: succeeds and produces one self-contained exe at `Ballast.Desktop\bin\Release\net10.0\win-x64\publish\Ballast.Desktop.exe`.
- [ ] **A4. Published exe smoke scan.** Steps: create a tiny folder with a file (e.g. inside `<QA>`), then run `& ".\Ballast.Desktop\bin\Release\net10.0\win-x64\publish\Ballast.Desktop.exe" --smoke-scan "<QA>"`. Expected: exits with code `0` (check `$LASTEXITCODE` is `0`); no window opens; no error output.
- [ ] **A5. Create the QA fixture.** Steps: run this PowerShell block. Expected: prints the fixture path; the folder contains `Docs`, `Downloads` (with an old `.exe` and old `.txt`), `logs\old.log`, `Dumps\BatchA` (1 larger + 12 small `.dmp` files), `Dumps\BatchB` (45 small `.dmp` files), `Temp`, `App\bin`, `App\obj`, `empty`, `locked`, and a `junction` directory link to `Dumps`.
  ```powershell
  $qa = Join-Path $env:TEMP ("BallastQA-" + (Get-Date -Format "yyyyMMdd-HHmmss"))
  New-Item -ItemType Directory -Path $qa | Out-Null
  New-Item -ItemType Directory "$qa\Docs" | Out-Null
  Set-Content "$qa\Docs\readme.txt" "qa"
  Set-Content "$qa\Docs\notes.md" "qa"
  New-Item -ItemType Directory "$qa\Downloads" | Out-Null
  Set-Content "$qa\Downloads\setup.exe" "qa"
  Set-Content "$qa\Downloads\old-doc.txt" "qa"
  (Get-Item "$qa\Downloads\setup.exe").LastWriteTime = (Get-Date).AddDays(-40)
  (Get-Item "$qa\Downloads\old-doc.txt").LastWriteTime = (Get-Date).AddDays(-100)
  New-Item -ItemType Directory "$qa\logs" | Out-Null
  Set-Content "$qa\logs\old.log" "qa"
  (Get-Item "$qa\logs\old.log").LastWriteTime = (Get-Date).AddDays(-40)
  New-Item -ItemType Directory "$qa\Dumps\BatchA","$qa\Dumps\BatchB" | Out-Null
  [IO.File]::WriteAllBytes("$qa\Dumps\BatchA\big.dmp", (New-Object byte[] 5000))
  1..12 | ForEach-Object { [IO.File]::WriteAllBytes(("$qa\Dumps\BatchA\a{0:00}.dmp" -f $_), (New-Object byte[] 100)) }
  1..45 | ForEach-Object { [IO.File]::WriteAllBytes(("$qa\Dumps\BatchB\b{0:00}.dmp" -f $_), (New-Object byte[] 200)) }
  New-Item -ItemType Directory "$qa\Temp","$qa\empty","$qa\locked" | Out-Null
  Set-Content "$qa\Temp\tmp.dat" "qa"
  New-Item -ItemType Directory "$qa\App\bin","$qa\App\obj" | Out-Null
  Set-Content "$qa\App\bin\out.dll" "qa"
  Set-Content "$qa\App\obj\o.obj" "qa"
  Set-Content "$qa\locked\secret.txt" "qa"
  Set-Content "$qa\gate.bin" "qa"
  New-Item -ItemType Junction -Path "$qa\junction" -Target "$qa\Dumps" | Out-Null
  icacls "$qa\locked" /deny "$($env:USERNAME):(R)" | Out-Null
  Write-Host "QA fixture: $qa"
  ```
  (If your account cannot use `icacls /deny`, skip the locked-folder items E5 and F4 and note them as skipped.)

## B. Window mode (`dotnet run --project Ballast.Desktop` / published exe)

- [ ] **B1. Window mode opens.** Steps: run `dotnet run --project Ballast.Desktop` (or double-click the published exe). Expected: a native window opens showing the Ballast sidebar and explorer; no browser tab is opened by the app.
- [ ] **B2. Published exe opens the same window.** Steps: launch `Ballast.Desktop\bin\Release\net10.0\win-x64\publish\Ballast.Desktop.exe` with no arguments. Expected: same window/UI as B1; loads the bundled UI even when `web/dist` is not next to the exe.
- [ ] **B3. Window minimum size is clamped.** Steps: drag the window corner smaller than 560×400. Expected: the window stops shrinking at 560×400; controls stay reachable (also see section M).
- [ ] **B4. Closing the window stops the host.** Steps: close the window, then relaunch once. Expected: process exits when the window closes; relaunch starts cleanly on the same port with persisted state (recents/history/queue/theme).

## C. Browser mode (`--web`)

- [ ] **C1. `--web` serves the UI.** Steps: run `dotnet run --project Ballast.Desktop -- --web` (or the published exe with `--web`). Expected: console prints `http://127.0.0.1:5155`; opening that URL in a browser shows the same app UI; only loopback is bound.
- [ ] **C2. Shared state across tabs.** Steps: open the URL in two browser tabs; add an item to the queue in tab 1, reload tab 2, open the Queue page. Expected: tab 2 shows the same queue/count; history/recents are shared.
- [ ] **C3. One active scan (409).** Steps: in tab 1 start a scan of `C:\Windows\System32`; while it runs, in tab 2 click `Scan this folder`. Expected: tab 2 shows `A scan is already running.` and no second scan starts; tab 1's scan continues.
- [ ] **C4. Browser close does not kill the host.** Steps: close the browser tab while `--web` runs, then reopen the URL. Expected: the host keeps serving; recents/history/queue are still there; stop it with `Ctrl+C` in the console.
- [ ] **C5. Confirm token is not exposed over JSON.** Steps: open `http://127.0.0.1:5155/api/queue` in a browser tab. Expected: JSON queue payload only; no confirm token field. View page source of `/` and confirm the token appears only as `window.__ballastConfirm` inside the served HTML.

## D. Sidebar / Home

- [ ] **D1. Drives list.** Steps: look at the Drives section. Expected: fixed/removable drives listed with volume label, used %, and threshold-colored bar (green <70%, amber 70–90%, red ≥90%); hover shows exact used/total; clicking a drive navigates the explorer to that drive root.
- [ ] **D2. Quick targets.** Steps: inspect the Quick targets chips. Expected: only known folders that exist are shown (Downloads/Documents/Desktop/Profile); clicking a chip navigates the explorer there.
- [ ] **D3. Recents.** Steps: scan `<QA>`; then scan a second different folder; restart the app. Expected: Recents shows scanned targets newest first, capped at 5; clicking a chip navigates the explorer to it; list survives restart.
- [ ] **D4. History list.** Steps: after completing at least one scan and cancelling at least one scan, look at History. Expected: rows newest first with path, relative time, file count, size; cancelled rows are visibly marked; rows survive restart.
- [ ] **D5. Queue entry badge.** Steps: add an item to the queue, then remove it. Expected: bottom-pinned Queue button shows live count badge (updates after add/remove/delete); clicking opens the Queue page.

## E. Explorer

- [ ] **E1. Navigate to the fixture.** Steps: use the Explorer (e.g. `C:` → `Users` → your username → `AppData` → `Local` → `Temp` → the `BallastQA-...` folder) or a Recents chip. Expected: breadcrumb shows the current path with clickable segments; clicking an earlier segment navigates back; the folder listing loads without a full-page reload.
- [ ] **E2. Row order and selection.** Steps: inspect rows in `<QA>`. Expected: folders first, then files, each group name-sorted; folder rows show a folder glyph; file rows show size and modified date; clicking a folder navigates into it; clicking a file only selects it (does not navigate or scan).
- [ ] **E3. Quick stats are non-recursive.** Steps: open `<QA>\Dumps`. Expected: quick stats show `0 files · 2 folders · 0 B in this folder` (BatchA/BatchB contents are not counted); open `BatchA` and see its direct files counted there.
- [ ] **E4. Empty folder.** Steps: open `<QA>\empty`. Expected: stats show 0 files/0 folders/0 B and the body shows `This folder is empty.`
- [ ] **E5. Locked folder stub.** Steps: open `<QA>`. Expected: the `locked` row shows a lock glyph, is not navigable (no folder glyph/click does not navigate), has an expand chevron; expanding it shows `Access denied — Windows protects this folder; it is skipped by scans.`; sibling rows remain usable.
- [ ] **E6. Reparse point row.** Steps: open `<QA>`. Expected: `junction` shows the `reparse` badge; clicking it still lists its target contents; scanning `<QA>` later reports it as a link and does not double-count the Dumps files.
- [ ] **E7. Missing path is a clean error.** Steps: in `--web` mode open `http://127.0.0.1:5155/api/explorer/list?path=C:\does-not-exist-qa`. Expected: HTTP 404 JSON `{"error":"unknown path"}` (no stack trace, no 500).

## F. Scan, progress, cancel

- [ ] **F1. Folder scan progress.** Steps: from `<QA>` click `Scan this folder`. Expected: button changes to `Cancel`; inline progress shows counters (files, bytes, elapsed, current directory) and an indeterminate bar (no fake percent for folder scans); on completion the results view opens for `<QA>`.
- [ ] **F2. Drive-root scan shows real percent.** Steps: navigate to `C:\` and click `Scan this folder`; watch briefly, then click `Cancel`. Expected: a real percent appears for the drive root (capped at 99% until done); counters/current directory update live; `Cancel` stops promptly and returns to the explorer with `Scan this folder` restored; History records a cancelled row.
- [ ] **F3. Browsing stays enabled during a scan; cancel mid-scan then rescan.** Steps: start a scan of `C:\Windows\System32`, navigate the Explorer to `<QA>` while it runs, click `Cancel`, wait for explorer state, then click `Scan this folder` on `<QA>`. Expected: explorer navigation works during the scan; cancel returns cleanly; rescanning the same/other target immediately succeeds.
- [ ] **F4. Skipped items on `<QA>`.** Steps: scan `<QA>`. Expected: header/bottom bar shows a skipped badge (`⚠ N skipped`, at least 1 for the locked folder); the summary lists errors; expanding the skipped badge explains items could not be read; the Tree marks the locked entry with a warning badge.
- [ ] **F5. Scan a locked folder as target (API-driven).** Steps: ensure the app is running on `http://127.0.0.1:5155`, then run:
  ```powershell
  $body = @{ path = "<QA>\locked" } | ConvertTo-Json
  Invoke-RestMethod -Method Post -Uri "http://127.0.0.1:5155/api/scan" -ContentType "application/json" -Body $body
  ```
  Wait 2 seconds, reload the page, and click the newest History row. Expected: no crash; the result opens with a skipped/error count (⚠ 1 skipped) and an empty tree rather than hanging.

## G. Results tabs

- [ ] **G1. Results shell.** Steps: scan `<QA>` and inspect the results header and tabs. Expected: header shows target path, total size, file count, folder count, duration, skipped badge; tabs are `Tree`, `Stats`, `Filters`, `Suggestions`; `New scan` returns the explorer to the scanned root.
- [ ] **G2. Tree tab is lazy and marked.** Steps: open `Tree`; expand `Dumps` then `BatchA`. Expected: initially only the root level is listed; each expand loads one level; row sizes/counts are consistent; the `junction` row has a `link` badge; the locked row has a warning badge; breadcrumb tracks the focused folder and its crumbs navigate.
- [ ] **G3. Tree `[+]` queues as review risk.** Steps: click `[+]` on any fixture row. Expected: sidebar Queue badge increments; row shows queued feedback; the entry appears in the Queue page with a `review` risk badge.
- [ ] **G4. Stats tab.** Steps: open `Stats`. Expected: totals row matches the results header; `By file type` bars show category colors + sizes/file counts; the top-N selector (25/50/100/250/500/1000) changes the list length; `Files` / `Folders` toggle switches the largest list; each row has `[+]` and risk badge.
- [ ] **G5. Filters tab.** Steps: open `Filters`; select the `dmp` extension chip and click `Apply filter`; then set Min size and a Modified range and apply again; click `Reset`. Expected: result summary `N matches · size`; rows are capped/truncated message appears if over cap; no matches shows `Nothing matches this filter.`; Reset clears the form and results; each result row has `[+]`/risk badge.
- [ ] **G6. Empty scan suggestions.** Steps: scan `<QA>\empty` and open `Suggestions`. Expected: `No cleanup suggestions for this scan — the built-in rules found nothing to flag.`

## H. Suggestions

- [ ] **H1. Three-column risk layout.** Steps: scan `<QA>` and open `Suggestions` at a window width ≥1100px. Expected: `Safe` and `Review` columns sit side by side (a `Risky` column appears only if risky rules match); each column header shows risk badge, item count, total bytes; rule cards show badge, description, counts/size, explanation, and an `Add checked` button; nothing is checked by default and `Add checked` is disabled until something is checked.
- [ ] **H2. Flat small rule.** Steps: in the `Review` column find the `Old log files` rule (1 match). Expected: it lists the matched file row directly (no folder grouping) with risk badge; explanation mentions the rule.
- [ ] **H3. Folder grouping for >50 matches.** Steps: in the `Safe` column find the `Crash dump files` rule. Expected: it shows folder rows from the scan root (`Dumps` with 58 files); expand `Dumps` and see one further level (`BatchA`, `BatchB`); expand `BatchA` and see its files, largest first, with `big.dmp` first, plus a `… N more files · size — show more` row; clicking `show more` loads the next batch (up to 50). Row figures match the file count/size.
- [ ] **H4. Size filter — Matched files scope.** Steps: in the Safe column set `Size at least` to `Custom…` and enter `0.001` MB; keep view `Folders` and scope `Matched files`. Expected: column header shows `Showing X of Y`; only folders holding at least one matched file above the threshold remain (`BatchB` is excluded because its `.dmp` files are ~200 bytes each); filtered row figures reflect the filtered matches only.
- [ ] **H5. Size filter — Folder total scope.** Steps: with the same `0.001` MB filter, switch the scope to `Folder total`. Expected: `BatchB` now qualifies because its matched files total more than the threshold; row figures show the folder totals; `Dumps` shows its filtered total; header still shows `Showing X of Y`.
- [ ] **H6. Files view.** Steps: switch the Safe column to `Files` and clear the size filter (`Any size`). Expected: the card lists the largest matched files (top 10 + `… show more`) instead of folder rows; `big.dmp` is listed; expanding/grouping folder rows is not used in Files view.
- [ ] **H7. Checking a folder row queues matched files, never the folder.** Steps: in the Safe column with `Folders` view and `Any size`, check the `Dumps` folder row (or `BatchA`), then press `Add checked`. Expected: button shows the selected file count/size; after click the status message reports the added count; sidebar Queue badge increases by the matched file count; open the Queue page and confirm entries are individual `.dmp` file paths (no `Dumps` folder entry).
- [ ] **H8. Filter applies to group queueing.** Steps: repeat H7 with the `0.001` MB size filter active in `Matched files` scope on `BatchA` (check the folder row and `Add checked`). Expected: only filtered matched files are queued (e.g. only `big.dmp`), not the whole folder or excluded files.
- [ ] **H9. Folder-subtree rules queue the folder itself.** Steps: in the Safe column check the `Temp folders` rule row (`Temp`) and press `Add checked`. Expected: one folder entry `...\Temp` with `folder` badge is queued (this rule targets folders); different from file-rule group selection in H7.
- [ ] **H10. Protected rows cannot be queued.** Steps: if any row shows a lock glyph (e.g. scan a drive root containing a protected root), hover it. Expected: lock glyph is shown with explanation, row checkbox is disabled/unchecked, and it cannot be added to the queue.

## I. Explorer context menu

- [ ] **I1. Open folder in Explorer.** Steps: right-click (or press the Menu key / Shift+F10 / row `⋯` button) on a folder row in the `Tree` tab; choose `Open in File Explorer`. Expected: Windows File Explorer opens at that exact folder; a missing path would show the toast instead (see I6).
- [ ] **I2. Show file in Explorer.** Steps: open the context menu on a file row in `Tree`, `Stats`, `Filters`, `Suggestions` and `Queue`; choose `Show in File Explorer`. Expected: Explorer opens the parent folder with that file selected; menu label says `Show in File Explorer` for files and `Open in File Explorer` for folders.
- [ ] **I3. Keyboard operation.** Steps: focus a row with Tab/arrow keys; press the Menu key (or Shift+F10); use ArrowDown/ArrowUp/Home/End; press Enter to activate; press Escape to close; press Tab. Expected: menu opens at the row, focus moves inside, Escape/Tab closes without activating anything, Enter activates focused item; focus is visibly indicated.
- [ ] **I4. Row `⋯` trigger.** Steps: hover/focus rows in `Tree`, `Stats`, `Filters`, `Suggestions`, and `Queue`; click `⋯`. Expected: the `⋯` button appears on hover/focus, opens the same context menu with `Open/Show in File Explorer` and `Copy path`.
- [ ] **I5. Copy path.** Steps: choose `Copy path` from any row menu, then paste into Notepad. Expected: toast says `Path copied`; pasted text is the exact absolute path of the row.
- [ ] **I6. Missing path feedback.** Steps: queue a fixture file, remove that file externally from `<QA>`, reload the Queue page (missing badge should show), then use the row menu's `Show in File Explorer`. Expected: a visible toast `Could not open Explorer` appears (never a silent no-op); the app stays healthy.
- [ ] **I7. Menu works in both hosts.** Steps: repeat I1/I2 in window mode and in `--web` browser mode. Expected: Explorer opens the same way in both modes.

## J. Cleanup queue, delete flows, confirmation, undo

- [ ] **J1. Empty queue state.** Steps: with an empty queue open the Queue page. Expected: `Nothing queued yet...` message; `Delete all…` and `Clear all` disabled; sidebar badge `0`.
- [ ] **J2. Cross-scan queue survives restart.** Steps: add items from two different scans/tabs; close and reopen the app. Expected: queue entries (path, folder/file badge, risk, size, source scan, added time) are still listed; sidebar badge matches count; queue survives rescans.
- [ ] **J3. Duplicate handling.** Steps: add the same fixture path twice (e.g. `[+]` twice). Expected: queue count does not increase on duplicate; no error is shown; response reports duplicate/no-op.
- [ ] **J4. Remove and Clear all never delete files.** Steps: note fixture files exist; click `✕` on one row, then `Clear all`. Expected: queue empties; the corresponding files still exist in `<QA>` on disk.
- [ ] **J5. Dry-run review is read-only.** Steps: queue a few fixture files and click `Dry run`. Expected: `Dry run — nothing deleted yet` section shows totals, per-risk breakdown (safe/review/risky counts and bytes), missing section when applicable, `To recycle bin (N)` list; nothing disappears from disk or the queue.
- [ ] **J6. Confirmation dialog content.** Steps: click `Delete all…`. Expected: dialog titled `Confirm deletion` shows prominent item count and total size, risk breakdown, missing report (if any), trash list, permanent gate section (if any) with the explicit checkbox; `Cancel` closes without deleting; confirm button stays disabled for an unconfirmed permanent gate.
- [ ] **J7. Per-item delete.** Steps: click `Delete` on one queued fixture file; review the dialog (shows only that item) and confirm `Move 1 to recycle bin`. Expected: results show `1 recycled`; freed bytes shown; the file is gone from `<QA>` (in Recycle Bin); the queue row disappeared; `Undo last batch` button appears.
- [ ] **J8. Delete all to trash and undo.** Steps: queue several fixture files; `Delete all…` → confirm `Move N to recycle bin`; verify the files disappear from `<QA>`; click `Undo last batch`. Expected: results report restored counts/per-item failures; files reappear at their original paths in `<QA>`; restored items are **not** re-added to the queue; the undo button disappears after the one-shot undo.
- [ ] **J9. Undo is honestly unavailable after restart.** Steps: queue and trash-delete a fixture file, close the app **before** undo, then reopen and open the Queue page. Expected: queue page hint states `Undo last batch` is available only until the app restarts; there is no stale undo button; the action log still records the deletion; the trashed file stays in the Recycle Bin (restore manually if desired).
- [ ] **J10. Missing at delete time.** Steps: queue a fixture file, delete it externally from `<QA>`, reload Queue (missing badge), open `Delete all…` and confirm the trash move. Expected: dry-run/confirm report it in the Missing section; delete results report `missing` for it while other items proceed; missing entry stays queued until removed with `✕`.
- [ ] **J11. Quota permanent gate (technical fixture).** Steps: ensure the app is running on `http://127.0.0.1:5155`, create `<QA>\gate.bin` if needed, then run:
  ```powershell
  $item = @(@{ path = "<QA>\gate.bin"; isDirectory = $false; bytes = 999999999999999; risk = "review"; sourceScanId = "qa" })
  Invoke-RestMethod -Method Post -Uri "http://127.0.0.1:5155/api/queue/add" -ContentType "application/json" -Body (ConvertTo-Json -InputObject $item -Depth 4)
  ```
  Reload the Queue page and click `Dry run`. Expected: `gate.bin` appears under `Permanent gate` with a reason about recycle-bin capacity; `Delete all…` shows the permanent-gate warning and checkbox; the permanent-delete button is disabled until the checkbox is checked. Choose the **trash** button with another normal fixture item queued: the normal item goes to the Recycle Bin while `gate.bin` is reported failed ("permanent confirmation required") and stays queued. Then reopen `Delete all…`, tick the checkbox, click `Delete N permanently`. Expected: `gate.bin` is permanently deleted (gone from `<QA>`), result is `permanent`, `Undo last batch` is not offered.
- [ ] **J12. Protected path is refused.** Steps: with the app running, run:
  ```powershell
  $item = @(@{ path = "C:\Windows"; isDirectory = $false; bytes = 1; risk = "safe"; sourceScanId = "qa" })
  Invoke-RestMethod -Method Post -Uri "http://127.0.0.1:5155/api/queue/add" -ContentType "application/json" -Body (ConvertTo-Json -InputObject $item -Depth 4)
  ```
  Expected: response outcome is `protected` with reason `protected system path — never queued`; queue count unchanged.
- [ ] **J13. Action log shows every attempt.** Steps: after some trash/restore/permanent deletes click `Open log`. Expected: modal lists newest-last entries with timestamp, method (`trash`/`restore`/`permanent`), path, `ok`/failure reason; `Close` works; the file `%LOCALAPPDATA%\Ballast\actions.jsonl` exists and appends (never commit it). Undo attempts and failures are logged too.

## K. History and retention

- [ ] **K1. Retained results reopen.** Steps: scan `<QA>` (and one more folder) in the same session; click the matching History row. Expected: for a session still among the newest 3 retained trees, results open directly without rescanning.
- [ ] **K2. Metadata-only restart prompt.** Steps: restart the app and click any History row. Expected: dialog `Results not retained` offers `Not now` / `Scan again`; `Scan again` starts a fresh scan of that path; history remains metadata-only.
- [ ] **K3. Retention eviction prompts rescan.** Steps: in one session complete scans of 4 different folders, then click the oldest History row. Expected: its results are no longer retained, so the rescan prompt appears; the newest 3 still reopen directly.
- [ ] **K4. Cancelled history row.** Steps: cancel a scan, then click its History row (if still retained). Expected: results open with the `This scan was cancelled — results are partial.` note; otherwise the rescan prompt appears.

## L. Error and empty states

- [ ] **L1. Missing explorer path.** Steps: see E7; additionally in the UI try navigating to a folder that was removed externally (e.g. open a folder then delete/rename it externally, then click it in breadcrumb/refresh navigation). Expected: inline `Could not load this folder: ...` message, no crash or blank screen.
- [ ] **L2. Empty suggestions.** Steps: see G6. Expected exact empty-state message, no console errors.
- [ ] **L3. Empty queue / no matches.** Steps: see J1 and G5. Expected exact empty-state messages, buttons disabled appropriately.
- [ ] **L4. Reveal failure.** Steps: see I6. Expected visible toast `Could not open Explorer`.
- [ ] **L5. Host restart during results view.** Steps: in `--web` mode complete a scan, then stop and restart the host; in the still-open browser tab switch tabs/refetch results (or open a tab that references old scanId). Expected: the UI reports that results are no longer in memory and points to sidebar History/rescan; no unhandled error page or 500.

## M. Responsive widths

- [ ] **M1. Minimum size 560×400.** Steps: resize the window (or browser viewport) to 560×400. Expected: sidebar collapses to an icon rail (drive letters + queue badge); header wraps; tab strip scrolls horizontally if needed; dialogs scroll inside the viewport; no clipped or overlapping text; all controls remain reachable.
- [ ] **M2. Narrow/medium transition.** Steps: resize slowly from 560px to ≥1200px. Expected: below ~720px sidebar is an icon rail; above it is full sidebar; Suggestions columns stack below ~1100px and sit side by side at ≥1100px; queue/result tables drop optional columns on narrow widths without overlap.
- [ ] **M3. Long list windowing.** Steps: on a large scan (or fixture with many files) open Tree, Stats, Filters and Queue lists and scroll quickly. Expected: smooth scrolling, only visible rows plus overscan are rendered, no layout jump or scrollbar jitter.
- [ ] **M4. Both hosts at minimum size.** Steps: repeat M1 in window mode and `--web` browser mode. Expected: same readable layout; no horizontal page scroll.

## N. Light and dark themes

- [ ] **N1. Follows OS by default.** Steps: with no pinned theme (clear `localStorage['ballast-theme']` or use a fresh browser profile), change Windows app theme between light/dark and reload. Expected: the app follows the OS theme before any manual toggle.
- [ ] **N2. Toggle and persistence.** Steps: click the sidebar footer theme toggle to switch light↔dark; reload the page; close/reopen the app window; reopen `--web`. Expected: theme switches immediately; the chosen theme persists across reload and app restart; label/icon update (`Dark theme` ↔ `Light theme`).
- [ ] **N3. No flash on first paint.** Steps: pin the dark theme, close the app completely, reopen (repeat with light pinned). Expected: the first painted frame is already the pinned theme (no white/dark flash).
- [ ] **N4. Theme toggle with a long list displayed.** Steps: open a large Tree/Stats/Queue list (e.g. fixture or `C:\Windows` scan) and toggle the theme several times. Expected: immediate switch with no lag/freeze (lists are windowed).
- [ ] **N5. Contrast sweep — light theme.** Steps: inspect sidebar drives/threshold bars, risk badges (safe/review/risky), suggestion column headers and rule cards, result table rows/hover/focus, primary/danger/disabled buttons, dialogs/overlays, toast, context menu, permanent-gate warning, action-log dialog. Expected: body and control text clearly readable (WCAG AA body text); color never the only signal (labels/badges accompany colors). Note any low-contrast pair with its location.
- [ ] **N6. Contrast sweep — dark theme.** Steps: repeat N5 in dark theme. Expected: same readability; dark variants for risk/category/threshold colors are distinguishable; no unreadable text or invisible borders/focus rings.
- [ ] **N7. Visible keyboard focus in both themes.** Steps: Tab through sidebar, bottom bar, tabs, rows, dialogs and context menu in both themes. Expected: a clearly visible focus indicator on every focusable control.

## O. Safety and transport invariants (technical spot checks)

- [ ] **O1. Scan is read-only.** Steps: set `$qa = "<QA>"`, record a file's size and `LastWriteTime` (e.g. `Get-Item "$qa\Docs\readme.txt"`), scan `<QA>`, compare again. Expected: file contents/timestamps unchanged; scan does not create or remove anything in `<QA>`.
- [ ] **O2. Destructive API needs header + confirmed payload.** Steps: with the app running, in a browser console at `http://127.0.0.1:5155` run `fetch('/api/queue/delete', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ paths: [], confirmed: true, permanent: false }) }).then(r => r.status)`. Expected: returns `400` (no `X-Ballast-Confirm` header); a request missing `confirmed: true` with the header also gets `400`.
- [ ] **O3. No CORS.** Steps: in devtools Network inspect API responses/preflight requests. Expected: no `Access-Control-Allow-Origin` / `Access-Control-Allow-Headers` headers; a cross-origin page cannot read or call the API.
- [ ] **O4. Queue survives corrupt file gracefully (optional).** Steps: close the app, back up `%LOCALAPPDATA%\Ballast\queue.json`, replace it with invalid text (never commit it), reopen. Expected: app starts without crashing, queue is empty; adding an item works and rewrites a valid queue file.
- [ ] **O5. Fixture cleanup.** Steps: after the walkthrough, remove the deny ACE and delete only the fixture folder:
  ```powershell
  icacls "<QA>\locked" /remove:d "$env:USERNAME"
  Remove-Item "<QA>" -Recurse -Force
  ```
  Expected: fixture is gone; no other files were touched by the QA run.

## Sign-off

| Field | Value |
|-------|-------|
| Build / commit | |
| Published exe path | |
| Date | |
| Walked by | |
| Items passed | / |
| Items failed / skipped (with item numbers and notes) | |
| Release blocker? (yes/no) | |
