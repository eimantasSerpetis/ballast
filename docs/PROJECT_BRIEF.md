# Ballast: Project Brief

Disk analyzer + cleanup suggestion app. Windows-first, portable, free, open source (MIT).

This brief holds the vision, principles and the non-negotiable safety rules. Everything else moved to its own doc: scope → `scope.md`, architecture → `architecture.md`, suggestion/safety design → `suggestion-engine.md`, UI → `ui-design.md`, settled decisions → `decisions.md`, structure → `repo-map.md`. Section 6 keeps its number — other docs reference "Brief §6".

## 1. Vision
Show people exactly where their disk space went, then safely help them reclaim it. Fast scan, clear visualization, trustworthy cleanup suggestions. Optional AI verification of suggestions.

## 2. Principles
1. **Safety over cleverness.** Never delete anything the user hasn't explicitly confirmed. Reversible by default.
2. **Fast.** Scanning feels instant-ish; UI never freezes.
3. **Portable.** Windows first, as a single portable executable (no installer, no admin required for basic use). Linux and macOS supported from the same codebase.
4. **Explainable.** Every suggestion states *why* (rule name, evidence, confidence).
5. **Private.** No telemetry. AI features are opt-in and send metadata only (never file contents).
6. **Always runnable.** Every development slice ends with an artifact the owner can run and test.

## 6. Non-negotiable safety rules
- Default delete = move to Recycle Bin/trash; permanent delete requires explicit extra confirmation.
- Hard-coded protected-path denylist per OS (Windows dir, Program Files, user profile roots, `/usr`, `/System`, etc.). Not overridable by rules or AI.
- Dry-run mode and a final review screen showing total size and item count before any delete.
- Everything deleted is written to a local action log.
- Never follow symlinks/junctions blindly during scan (avoid loops and double counting).
- Scanning is read-only.
