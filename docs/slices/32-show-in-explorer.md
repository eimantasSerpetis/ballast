# Slice 32: "Show in File Explorer" context menu
Effort: medium (new OS launch surface behind an interface; small UI)
## Goal
Let the owner jump from any row in the app to the real item in the OS file manager: right-click a folder → open it; right-click a file → select it in its parent window. Owner-requested 2026-12-29; behavior settled in decision 76.
## Depends on
Slice 31 (rows/row components it adds). Order per decision 77: 31 → **this** → 30 → 28.
## Scope (in)
### Core
- `IPlatformServices.RevealInShell(string path)` → `bool` (true = handed to the OS). Declared in Core, no OS code there.
### Platform
- Windows: open the folder / select the file in Explorer. Verify the mechanism before coding: either `explorer.exe /select,<path>` through `ProcessStartInfo.ArgumentList` (never a concatenated command string) or the `SHOpenFolderAndSelectItems` API; record the choice in `decisions.md`. Linux: `xdg-open` on the parent folder; macOS: `open -R`. Best-effort off Windows (decision 2).
- Refuses relative paths, non-existent paths and reparse-point targets it cannot resolve; returns false instead of throwing.
### WebApi
- `POST /api/shell/reveal` with JSON body `{ path }` → 204 on success, 404 when the path does not exist, 400 for a relative/malformed path, 500-free (502-style failure result when the OS refuses — return a JSON error, never an unhandled exception).
- No confirm header (non-destructive — decision 76). The route **must** bind JSON only: a cross-site page can only send "simple" content types, which fail binding (415) — test it. No CORS anywhere (existing).
### Web UI
- Shared `ContextMenu` component (plain React, portal-free, closes on Escape/blur/outside click, keyboard navigable): opened by right-click, Menu key/Shift+F10, and a row ⋯ button visible on hover/focus (keyboard + touch path).
- Items: **Open in File Explorer** (folder) / **Show in File Explorer** (file), **Copy path**. Applied to rows in Tree, Stats, Filters, Suggestions (folder + file rows) and Queue.
- Failure feedback: inline toast/row note "Could not open Explorer" (never a silent no-op).
## Out of scope
Open-with-default-app, cut/copy/paste files, drag-out, shell extension (backlog).
## Tasks (ordered, concrete)
1. Platform mechanism check (spike on the owner's machine via the CLI or a test); record the decision.
2. `IPlatformServices.RevealInShell` + Platform impl + fake; CLI hook for manual check (`ballast reveal <path>` — optional but cheap).
3. `/api/shell/reveal` + hosted tests (204/404/400, text/plain body → not accepted, no CORS).
4. `ContextMenu` + wiring on every results/suggestions/queue row; a11y pass.
5. Owner walkthrough (window mode + `--web` mode); docs (`ui-design.md`, `repo-map.md`); Done notes.
## Acceptance criteria (testable)
- Right-click → Open opens Explorer at the folder; on a file it selects the file in its parent folder; works from every listed view in both window and `--web` modes.
- Menu is fully keyboard-operable (open, navigate, activate, Escape).
- Missing path → 404 + visible message; relative path → 400; text/plain body → rejected; no CORS headers.
- `dotnet test` green, zero warnings.
## Tests required
Hosted route tests; fake platform records the reveal call; CLI manual check by the owner.
## How to run / test it (exact commands, what the owner should see)
```powershell
cd web; npm run build; cd ..
dotnet run --project Ballast.Desktop
# scan a folder → right-click any row in Tree/Stats/Filters/Suggestions/Queue → "Open in File Explorer"
```
## Risks / notes
- Process launch with a user-controlled path: pass it as an argument, never through `cmd`/shell string interpolation; a path like `C:\x" & calc.exe` must stay one argument.
- Explorer may reuse an existing window — accepted OS behavior.
## Done notes
- Changed: `Ballast.Core/Platform/IPlatformServices.cs` (`RevealInShell`); `Ballast.Platform/PlatformServices.cs` (explorer.exe `/select,<path>` via `ProcessStartInfo.ArgumentList` for files, folder path for folders, `open -R` on macOS, `xdg-open` parent folder on Linux; false instead of throwing); `Ballast.WebApi/ShellService.cs` + `Dtos.RevealRequest` + `Program.cs` (`POST /api/shell/reveal` → 204/400/404/502, JSON-only binding, no confirm header); `Ballast.Cli/Program.cs` (`ballast reveal <path>`); `web/src/ContextMenu.tsx` + `web/src/Toast.tsx` (shared row menu, keyboard + ⋯ trigger, open/show in Explorer + copy path, inline toast); wired on Tree, Stats, Filters, Suggestions (folder + file rows) and Queue rows; `web/src/api.ts` (`api.reveal`), `web/src/App.tsx` (`ToastHost`), `web/src/index.css` (context menu, toast, row ⋯ button, action column widths); tests `tests/Ballast.WebApi.Tests/ShellApiTests.cs`; docs `decisions.md` (#78), `repo-map.md`.
- Deviations from slice: none material. Reveal mechanism = explorer.exe via ArgumentList (decision 78); spike check done with `ballast reveal` on a self-created temp file with spaces in the path (exit 0; relative and missing paths exit 1).
- Run it: `cd web; npm run build; cd ..; dotnet run --project Ballast.Desktop` (or `-- --web`) → scan a folder → right-click / Menu key / ⋯ on any Tree, Stats, Filters, Suggestions or Queue row → Open/Show in File Explorer or Copy path. CLI check: `dotnet run --project Ballast.Cli -- reveal <path>`. `dotnet test` → 178 Core + 99 WebApi (incl. 11 new ShellApiTests) + 8 Desktop + 4 integration passed, 6 integration skipped, 0 warnings; `dotnet build` clean.
- Known issues / shortcuts: owner walkthrough (window mode + `--web`, both themes, 560×400 and ≥1100px widths) not run from the coding session; UI verified by `npm run build` (tsc + vite) and code review only. `explorer.exe` reuse of an existing window is accepted OS behavior. Non-Windows reveal paths are best-effort (decision 2), not exercised.
- Impacts later slices: slice 30 QA checklist should cover the context menu on all five views (mouse right-click, Menu key / Shift+F10, row ⋯), file-vs-folder label/behavior, Copy path, and the toast on failure. New API surface: `POST /api/shell/reveal` (non-destructive, no confirm header).
