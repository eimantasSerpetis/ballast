# Slice 31: Suggestions rework — folder grouping, risk columns, filters, list windowing
Effort: high (reworks the Suggestions data path and the queue add path; list performance work across every view; owner walkthrough at the end)
## Goal
Make it possible to pick what to clean from the Suggestions tab without scrolling through thousands of file rows, and make the theme toggle instant even with long lists on screen. Owner-reported 2026-12-29: the Suggestions list is overcrowded (rules like old downloads list thousands of files) and the theme switch is slow when many entries are displayed.
## Depends on
Slice 29 (visual baseline). Order per decision 77: this slice → 32 (Show in Explorer) → 30 (QA gate) → 28 (release).
## Scope (in)
Decisions 72–75 hold the settled behavior; this is the work order.

### Core: grouping (pure logic, testable with the fake FS)
- New `Ballast.Core/Rules/SuggestionGrouper.cs`: for a **file rule** (items are files), build folder rows relative to the scan root — the first path segment under the root is the top-level folder row (`(scan root)` when the file sits directly in the root); each row carries folder path, matched-file count, matched bytes. Children of a folder row = its subfolder rows that hold matches + its matched files. Rows sorted by bytes desc, ordinal path tie-break. All numbers are computed over the **full** match list (filtering happens on request, not by dropping data).
- Size filter, two scopes (decision 73): `MatchedFiles` (a folder qualifies with ≥1 matched file ≥ limit; shows only qualifying files and subfolders) and `FolderTotal` (a folder qualifies when its matched-byte sum ≥ limit; files listed in an expansion must be ≥ limit).
- Files view: the largest matched files of a column across its rules, bytes desc; a file matched by several rules carries the **highest** of those risks.
- Paging contract for every list: `offset`/`limit`; the UI asks for 10 first and 50 per "show more".
- Folder-subtree rules (`target: folders`) are passed through unchanged — one row per folder, the folder itself is queueable.

### WebApi
- `GET /api/scan/{id}/suggestions` returns group **summaries only** (rule, risk, explanation, itemCount, totalBytes, layout `files`|`folders`); the per-rule `items` array leaves this payload (it can reach tens of MB on a drive scan).
- `GET /api/scan/{id}/suggestions/{ruleId}/rows?path=&offset=&limit=&view=folders|files&minBytes=&scope=matchedFiles|folderTotal` → one page of rows (folder rows / file rows / "more" continuation: `remainingCount`, `remainingBytes`). Unknown scan/rule/path → 404; session without a retained tree → the existing "gone" semantics.
- `POST /api/queue/add-suggestion` body `{scanId, ruleId, folderPath, minBytes?, scope?}` (decision 74): queues every matched file under the folder with the rule's risk and the filter applied, **never the folder itself**; returns the existing `QueueAddResultDto` shape (added count + per-path outcomes, protected re-check included). Same session rules as `/api/queue/add`; non-destructive (adding to the queue), no confirm header.
- Existing flat DTOs used by tests stay reachable for Core/CLI; only the web payload changes.

### Web UI
- `SuggestionsTab.tsx`: three **columns** (Safe / Review / Risky) side by side above ~1100px, stacked below; column header = badge, item count, total bytes. Each rule is a card inside its column.
- Card with ≤50 matches: flat file list (10 largest + "… N more · size — show more"). Above 50: folder rows from the scan root (decisions 72).
- Folder row: chevron (expand), checkbox, folder name + relative path, `N files · size`; expansion loads one level (same 10 + "…" rule). File row: checkbox, file name, path from the scan root with the middle levels elided (`…\level\…\file.iso`), size, modified.
- "…" row is a real row: `… 4,170 more files · 9.1 GB — show more` → loads the next 50; stays while anything remains.
- Per column: "Show: Folders | Files" switch; "Size at least" input/presets (100 MB, 500 MB, 1 GB, custom) with the scope switch visible in Folders view only; when active the column header shows `Showing X of Y`.
- Row checkbox covers exactly what the row shows: file row → that file; folder row → every matched file under it with the column filter applied (decision 74). Checked count and bytes appear on [Add checked (n · size)].
- All unchecked by default (decision 12); protected rows show the lock and cannot be checked (server-side flag, decision 60).
- **List windowing everywhere** (decision 75): extract the Tree/Explorer scroll windowing into one shared hook (`web/src/useWindowedRows.ts` or equivalent) and apply it to Suggestions lists, Filters results, Stats top-N lists and the Queue list. Try `content-visibility: auto` on rows first and measure; keep windowing as the real fix if it is not enough.
- Queue page: windowed list; the dry-run/confirmation dialog shows the file **count** prominently (a folder group can mean thousands of entries); per-item results collapse to counts (recycled / permanent / failed / missing) with the failures listed.

### Measurement (record in Done notes)
- Theme toggle latency with the old-downloads rule showing ≥5,000 rows before and after (e.g. `performance.now()` around the toggle to the next animation frame, or a screen recording at the owner's machine). Target: no perceptible delay.
## Out of scope
Context menu / Show in Explorer (slice 32); new rules (decision 71); treemap; per-rule filters; changing queue/delete semantics beyond the new add route; MFT.
## Tasks (ordered, concrete)
1. `SuggestionGrouper` + Core tests (grouping at root, `(scan root)` bucket, both filter scopes, files view ordering + highest-risk, paging, subtree rules pass-through).
2. WebApi summary/rows/add-suggestion endpoints + tests (payload has no item arrays; paging bounds; filter scopes; add-suggestion queues files only, never the folder; protected re-check; dedupe with existing entries; 404s).
3. Windowing hook + apply across views; measure the theme toggle; record numbers.
4. Suggestions tab UI: columns, cards, folder/file rows, "…" rows, filters, checkbox → [Add checked] over the new route.
5. Queue page count presentation.
6. Owner walkthrough (large Downloads folder, both themes, 560×400 and 1100px+ widths); docs (`ui-design.md`, `repo-map.md`, Done notes).
## Acceptance criteria (testable)
- A rule with >50 matches renders folder rows only (no file rows before expansion), ≤10 rows per level sorted by bytes desc, each followed by a "… more" row while matches remain.
- Expanding a folder row shows its subfolders and files one level deep with the same sorting/paging.
- "Size at least" in both scopes filters as described in decision 73; column header shows "Showing X of Y".
- Checking a folder row and pressing [Add checked] queues exactly the matched files under it (with filter applied); the folder itself is not in the queue; entries carry the rule's risk; a second add is a no-op for paths already queued.
- Three columns side by side at ≥1100px width, stacked at 560×400, with no clipped or overlapping text in either theme.
- Theme toggle with ≥5,000 rows displayed is not perceptibly delayed on the owner's machine (measured number in Done notes).
- `dotnet test` green with zero warnings; old flat-list tests replaced, not deleted silently.
## Tests required
Core grouper tests; WebApi endpoint tests (summary shape, paging, filters, add-suggestion); existing suites stay green.
## How to run / test it (exact commands, what the owner should see)
```powershell
cd web; npm run build; cd ..
dotnet run --project Ballast.Desktop
# scan a folder with a large Downloads tree → Results → Suggestions
# expected: three risk columns; "Old downloads" shows top-level folders (10 largest + "… more");
# expand a folder, set Size ≥ 500 MB with both scopes, check a folder row → [Add checked] → Queue shows files only
```
## Risks / notes
- Do not weaken the safety chain: protected files are dropped at generation (decision 33) so counts are queueable-only; the add route still goes through `QueueService`'s protected re-check. If a §6 rule blocks a scenario, that is a finding, not a bug.
- Group add can mean thousands of queue entries: verify the delete path handles a 1,000-entry batch in the fake-platform tests and the `BALLAST_TEST_TRASH` round trip; if it is too slow, report with numbers before changing anything.
- Keep the DTOs hand-written (decision 51); no new packages.
- If `content-visibility` alone makes the toggle instant, windowing can be limited to Suggestions + Queue — record the measurement either way.
## Done notes
- Changed: `Ballast.Core/Rules/SuggestionGrouper.cs` (new: folder grouping from scan root, `(scan root)` bucket, both size-filter scopes, flat files view + cross-rule highest-risk merge, paging, files-under-folder resolution); `Ballast.WebApi/ResultsService.cs` + `Dtos.cs` + `Program.cs` (summary-only `/suggestions`, new `/suggestions/{ruleId}/rows`, `POST /api/queue/add-suggestion`, cached rule evaluation per retained tree); `web/src/useWindowedRows.ts` (new shared hook) applied to Tree/Explorer/Stats/Filters/Suggestions/Queue; `web/src/SuggestionsTab.tsx` rewritten (3 risk columns, folder/file rows, expand + "… show more", per-column view + size filter/scope, folder-group checkboxes → add-suggestion); `web/src/QueueView.tsx` (windowed list, prominent confirmation count, results collapsed to counts + failures); `web/src/api.ts`, `web/src/index.css`, `web/src/ResultsView.tsx`; tests `SuggestionGrouperTests.cs`, `SuggestionApiTests.cs`; docs `repo-map.md`.
- Deviations from slice: Files view is served per rule (`/suggestions/{ruleId}/rows?view=files`) and rendered per rule card, matching the stated endpoint contract; the Core cross-rule highest-risk merge helper (`GetFilesAcrossRules`) is implemented and tested for a future column-level aggregation but not wired into a separate column endpoint. Filter active "Showing X of Y": X = matched files under qualifying rows in folder view (matched-files scope: files ≥ limit; folder-total scope: files in qualifying top-level folders), Y = all matched files of the column. Folder-total scope qualifies/figures folders by their full matched-byte sum while expansions hide files below the limit (decision 73 wording). Select-all/partial folder-check indicators not added (checking a folder row selects the row as one decision; checked label shows its file count/bytes).
- Run it: `cd web; npm run build; cd ..; dotnet run --project Ballast.Desktop` (or `-- --web`) → scan a Downloads-like tree → Results → Suggestions. `dotnet test` → 178 Core + 88 WebApi + 8 Desktop + 4 integration passed, 6 integration skipped, 0 warnings; `dotnet build` clean. Theme-toggle measurement (headless Edge `performance.now()` around theme-variable flip + forced layout/reflow, 5,000 synthetic rows, this machine): unwindowed 21.6 ms median (20.8–29.4) → `content-visibility: auto` only 11.5 ms median → windowed (~60 DOM rows + content-visibility) 0.2 ms median (0–0.3); windowing kept as the real fix.
- Known issues / shortcuts: owner visual walkthrough (large Downloads folder, both themes, 560×400 and ≥1100px widths) not run from the coding session — layout was verified by CSS rules/build only. UI checkboxes are per row/path; folder row selection and an expanded child file could both be checked (server dedupes by exact path, so no duplicate queue entries, just double-counted label bytes). Windowed lists use bounded inner scroll areas for Stats/Filters/Queue/Suggestions cards.
- Impacts later slices: slice 32 (Show in Explorer) has new suggestion row markup to hook context menus into (`SuggestionRowView`, folder/file rows). Slice 30 QA checklist should cover: ≤50 rule flat vs >50 folder rows, 10 + "show more" paging, both filter scopes + "Showing X of Y", folder-row add queues files only (never folder), protected lock, column stacking at 560×400, and theme toggle with a large suggestion rule. New API surface: `GET /api/scan/{id}/suggestions` (summaries only — no `items`), `GET /api/scan/{id}/suggestions/{ruleId}/rows`, `POST /api/queue/add-suggestion`. Old flat `ResultsService.GetSuggestions` DTOs remain for Core/CLI/tests.
