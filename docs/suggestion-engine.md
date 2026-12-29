# Suggestion Engine

## Layer 1: deterministic rules
- Rules = JSON embedded resources, one file per category, schema-versioned (decision 11).
- Rule fields: `id`, `category`, `description`, `risk` (safe|review|risky), `explanationTemplate`, `criteria`.
- Criteria (MVP): path globs (anchored), name globs, extension list, min/max size, min age (last write).
- Evaluation runs over the SizeTree after scan; folder rules match subtrees with per-file evidence; every suggestion carries: matched rule, matched paths, total size, human explanation.
- MVP rule set (each rule needs one positive + one negative unit test):
  - Windows temp (`%TEMP%`, `C:\Windows\Temp`) — safe
  - Browser caches (Chrome/Edge/Firefox cache dirs) — safe
  - Package manager caches (npm-cache, pip cache, NuGet packages-cache) — safe
  - Build artifacts (`bin/`, `obj/` subtrees under source trees) — safe
  - Crash dumps (`*.dmp`) — safe
  - Old log files (`*.log` > 30 days) — review
  - Old installers in Downloads (`*.exe`, `*.msi` > 30 days) — review
  - Downloads > 90 days — review
- Rules dropping to backlog if they get complicated: Windows Update cache (admin), recycle-bin size itself.

## Presentation of matches (UI contract — decisions 72–74)
- The engine still emits one flat item list per rule (files as items, folder-subtree matches as one folder item with capped evidence). How the UI folds that list into folder rows, pages it and filters it is presentation design in `docs/ui-design.md` (slice 31: `SuggestionGrouper` in Core + the suggestions rows API). Nothing here changes which paths a rule matches or the risk it assigns.

## Risk levels
- `safe`: re-creatable data (temp, caches); OS/apps rebuild it.
- `review`: plausibly wanted (old downloads, installers); user must judge.
- `risky`: plausible data loss if wrong; always inline warning; never bulk-selectable.
- Queue defaults (decision 12): **all unchecked**; "Select all safe" button checks only `safe`; `risky` shows per-item warnings.

## Protected paths (non-negotiable)
- Hard-coded per-OS denylist in `Ballast.Platform`: Windows dir, Program Files, user-profile roots, `/usr`, `/bin`, `/System`, `/Library`, `/home`.
- Not overridable by rules or AI. Any suggestion intersecting a protected path is dropped at generation time; unit-tested.

## Layer 2: AI verification (post-MVP, opt-in, off by default)
- Providers: Ollama (local/offline) + any OpenAI-compatible endpoint with BYO key (decision).
- Input: metadata only — path, name, extension, size, dates, matched rule, sibling names. **Never file contents.**
- Output: strict structured verdict `{verdict: delete_ok|keep|unsure, confidence, reason}`.
- AI can only *lower* trust: it may downgrade an item or mark it `unsure`; it can **never** raise an item above its rule-assigned risk level or make anything auto-deletable.
- Failure modes: parse error / timeout / offline → verdict treated as `unsure`, never as approval; UI shows provider errors, app works fully without AI.
- All AI requests are logged locally (metadata sent + verdict) so the owner can audit what left the machine.

## Deletion pipeline (safety chain)
1. Suggestions → queue (all unchecked)
2. Selection → final review screen: total size, item count, per-risk breakdown, dry-run list
3. Platform pre-delete checks:
   - protected-path re-check (defense in depth)
   - **Recycle Bin quota check:** items too large for the drive's bin are flagged "will be permanently deleted" and require a separate, explicit confirmation step — permanent deletion never happens silently
4. Delete: `MoveToTrash` per item; items may be skipped on error, partial results reported
5. Action log (JSONL, `%LOCALAPPDATA%\Ballast`): path, size, dates, method (`trash`|`permanent`), trash destination, result, timestamp
6. Undo: per-entry restore from trash (best effort); `permanent` entries shown as non-restorable

## Undo caveats (by design)
- Recycle Bin has a per-drive quota; oversized files never reach the bin → flagged pre-delete (see pipeline step 3).
- Restore fails if the original path now holds a same-named file or the target is locked → honest per-item failure reporting.
- Restore order matters when recreating folder structure; best-effort, reported per item.
