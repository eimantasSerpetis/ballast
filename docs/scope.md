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
1. Select drive/folder; scan with progress + cancel (read-only)
2. Size tree (folders/files sorted by size)
3. Largest files / largest folders views
4. Rule-based cleanup suggestions (risk levels + explanations)
5. Cleanup queue: review, select, dry-run, final review screen, delete to Recycle Bin/trash
6. Action log with undo where the OS allows
7. Simple treemap visualization
8. Basic filters: extension, size, age
- External drives: supported (scanned as ordinary volumes).

## Later (candidates, unordered)
- Duplicate finder (size → partial hash → full hash)
- Fast NTFS MFT scan (optional, admin mode) — **owner-requested: scheduled as a proper implementation slice (slice 11); executes after the UI-rework slices 15–18 and release v0.2.0 (decision 50)**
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
- Auto-update mechanism for the portable build (park; revisit after MVP)
- CLI `ballast clean --execute` — a sandboxed real-delete mode for manual end-to-end runs without the GUI
  (would amend decision 39; requires printed dry-run review + explicit `--yes`, trash-only, root-restricted).
  **Planner recommendation: not needed for MVP** — the gated `BALLAST_TEST_TRASH` integration tests (slice 14,
  also on in CI) already give agents a headless real-delete harness; revisit only if the owner wants scripted
  real cleanups.
