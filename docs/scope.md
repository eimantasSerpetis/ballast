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
- Fast NTFS MFT scan (optional, admin mode) — **owner-requested: scheduled as a proper implementation slice after core scanning + UI are complete, not vague backlog**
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
