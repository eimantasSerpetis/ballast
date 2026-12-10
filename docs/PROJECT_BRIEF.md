# Ballast: Project Brief

> Working name. Disk analyzer + cleanup suggestion app. Status: **pre-planning**. This brief is the input to the planner agent; it is not the final spec.

## 1. Vision
Show people exactly where their disk space went, then safely help them reclaim it. Fast scan, clear visualization, trustworthy cleanup suggestions. Optional AI verification of suggestions.

## 2. Principles
1. **Safety over cleverness.** Never delete anything the user hasn't explicitly confirmed. Reversible by default.
2. **Fast.** Scanning feels instant-ish; UI never freezes.
3. **Portable.** Windows first, as a single portable executable (no installer, no admin required for basic use). Linux and macOS supported from the same codebase.
4. **Explainable.** Every suggestion states *why* (rule name, evidence, confidence).
5. **Private.** No telemetry. AI features are opt-in and send metadata only (never file contents).
6. **Always runnable.** Every development slice ends with an artifact the owner can run and test.

## 3. Tech direction (proposed, planner should confirm or challenge)
- .NET (latest LTS), C#
- UI: **Avalonia UI** (modern, cross-platform). Theming: dark/light, fluent style.
- Solution layout:
  - `Ballast.Core`: scanning, data model, rules, suggestion engine (no UI deps)
  - `Ballast.Platform`: OS-specific bits (trash/recycle bin, protected paths, drive info, optional NTFS fast scan)
  - `Ballast.Ai`: AI provider abstraction + verification
  - `Ballast.Cli`: headless CLI over Core (scan, report, suggest); main tool for agent testing
  - `Ballast.App`: Avalonia UI
  - `tests/*`: unit tests using an in-memory fake filesystem
- Distribution: self-contained, single-file publish per RID (win-x64, linux-x64, osx-arm64/x64). CI produces artifacts.

## 4. Capabilities

### MVP candidates (planner to prioritize and slice)
- Select drive/folder, scan with progress, cancel
- Size tree (folders and files sorted by size)
- Visualization (treemap and/or sunburst; planner to decide)
- Largest files / largest folders views
- Filters: type, age, size, extension
- Rule-based cleanup suggestions (temp, caches, logs, old downloads, build artifacts, etc.)
- Cleanup queue: review, select, delete to Recycle Bin/trash
- Action log with undo where the OS allows

### Later candidates
- Duplicate finder (size, then partial hash, then full hash)
- Fast NTFS MFT scan (admin mode, optional)
- Scan snapshots and diff ("what grew since last week")
- AI verification of suggestions; AI-generated suggestions from metadata
- Custom user rules (import/export)
- Scheduled scans, reports export (CSV/JSON/HTML)
- Localization

## 5. Suggestion engine
**Layer 1: deterministic rules.** Each rule has: id, description, matching criteria (path patterns, name patterns, size, age, extension, app context), risk level (safe / review / risky), and an explanation string. Rules are data-driven where possible so they can be extended without code changes.

**Layer 2: AI verification (opt-in, per user action or setting).** Input: metadata only (path, name, extension, size, dates, rule that matched, sibling context). Output: structured verdict `{verdict: delete_ok | keep | unsure, confidence, reason}`. AI **never** executes deletion and cannot raise a risk level above what the safety layer allows. Providers: bring-your-own API key and/or local (e.g. Ollama); planner to decide the initial set.

**Layer 3 (later): AI-originated suggestions** for files no rule matches, shown with clearly lower trust labelling.

## 6. Non-negotiable safety rules
- Default delete = move to Recycle Bin/trash; permanent delete requires explicit extra confirmation.
- Hard-coded protected-path denylist per OS (Windows dir, Program Files, user profile roots, `/usr`, `/System`, etc.). Not overridable by rules or AI.
- Dry-run mode and a final review screen showing total size and item count before any delete.
- Everything deleted is written to a local action log.
- Never follow symlinks/junctions blindly during scan (avoid loops and double counting).
- Scanning is read-only.

## 7. Delivery approach
- Planning is done in a dedicated **planner session** (see `.kilocodemodes`). Output goes to `docs/`.
- Implementation happens in separate coding sessions, **one slice per session**.
- Each slice has acceptance criteria, a "how to run/test it" section, and results in a runnable artifact.
- Likely slice order (planner to refine): solution skeleton + CI → core scanner + CLI → basic UI shell with tree → visualization → rules + suggestions → cleanup queue + safe delete → polish/packaging → AI verification.

## 8. Open questions for the planner (ask the owner)
- Target audience: personal use only, or public release? Open source? License?
- Windows versions to support; Linux distros; macOS minimum version?
- Is admin elevation acceptable for an optional fast mode?
- Visualization preference (treemap, sunburst, both)? Any reference apps the owner likes (WinDirStat, WizTree, SpaceSniffer, DaisyDisk)?
- AI providers to support first; budget/privacy stance; offline-only option needed?
- Extra scope: network drives, external drives, cloud-synced folders (OneDrive placeholders)?
- Auto-update needed for the portable build?
- UI style references, branding, app icon?

## 9. Out of scope (for now)
Registry cleaning, malware scanning, system "optimization" claims, cloud backend, telemetry.
