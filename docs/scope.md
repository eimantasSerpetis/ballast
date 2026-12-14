# Scope

## Goals
- Show people exactly where their disk space went, then safely help them reclaim it.
- Fast scans, UI never freezes; every suggestion explainable (rule, evidence, confidence).
- Private: no telemetry; AI features opt-in, metadata only.
- Windows-first portable single-file executable; no installer, no admin for basic use.

## Audience & licensing
- Public release, free, open source (MIT).
- Primary platform: Windows 10+. Linux/macOS: same codebase, best-effort, not owner-tested.

## MVP (first usable release, priority order)
- UI is React over the loopback WebApi (decisions 57/58); see `docs/ui-design.md`.
1. Select drive/folder via sidebar + custom explorer; scan with progress + cancel (read-only)
2. Size tree (folders/files sorted by size)
3. Largest files / largest folders views (user-selectable top-N)
4. Rule-based cleanup suggestions (risk levels + explanations)
5. Cross-scan cleanup queue: review, dry-run, final review screen, delete to Recycle Bin/trash — per-item delete AND delete-all behind risk-summary confirmation (decision 58)
6. Action log with undo where the OS allows
7. Simple treemap visualization (**deferred until after the cutover skeleton** — decision 58)
8. Basic filters: extension, size, age
9. Scan history: persisted metadata + in-session reopenable results; full-tree persistence decided by measurement (slice 26)
- External drives: supported (scanned as ordinary volumes).

## Later (candidates, unordered)
- Duplicate finder (size → partial hash → full hash)
- Fast NTFS MFT scan (optional, admin mode) — **owner-requested: scheduled as a proper implementation slice (slice 11); executes after the React cutover (slices 20–28) and release v0.2.0 (decisions 50, 57)**
- Scan snapshots and diff ("what grew since last week")
- AI verification of suggestions; AI-originated suggestions
- Custom user rules (import/export)
- Scheduled scans; report export (CSV/JSON/HTML)
- Localization
- Network drives; cloud-synced placeholder-aware scanning

## Non-goals
Registry cleaning, malware scanning, "optimization" claims, cloud backend, telemetry, installers.
Admin rights required for basic use. Any deletion without explicit confirmation.

## Open questions
- Full-tree scan-history persistence: gated on measured size numbers (slice 26 records the verdict in `decisions.md`)
- Auto-update mechanism for the portable build (park; revisit after MVP)
- CLI `ballast clean --execute` — a sandboxed real-delete mode for manual end-to-end runs without the GUI
  (would amend decision 39; requires printed dry-run review + explicit `--yes`, trash-only, root-restricted).
  **Planner recommendation: not needed for MVP** — the gated `BALLAST_TEST_TRASH` integration tests (slice 14,
  also on in CI) already give agents a headless real-delete harness; revisit only if the owner wants scripted
  real cleanups.
