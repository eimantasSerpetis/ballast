# Slice 12: AI verification (opt-in)
Effort: medium (post-MVP)

## Goal
Layer 2 of the suggestion engine: optional AI verification of suggestions using metadata only, via Ollama (local) or any OpenAI-compatible endpoint with a BYO key. AI advice can only lower trust, never raise it.

## Depends on
Slice 07 (suggestions), 08 (queue shipped), 10 (release).

## Scope (in)
- `Ballast.Ai`: `IVerifierProvider` abstraction; two clients: Ollama (local HTTP, default model configurable) and generic OpenAI-compatible endpoint (BYO key, configurable base URL/model)
- Request builder from suggestion metadata only: path, name, extension, size, dates, matched rule, sibling names — **never file contents**
- Strict structured verdict parsing: `{verdict: delete_ok|keep|unsure, confidence, reason}`; parse failure / timeout / offline ⇒ `unsure`, never approval
- Trust-cap logic: AI may downgrade an item or mark unsure; it can never raise risk above the rule's assignment or auto-select anything
- UI: per-suggestion [Verify] button; advisory line rendering per `ui-design.md`; provider errors surfaced, app fully functional with AI off
- Settings (AI section, stored in `%LOCALAPPDATA%\Ballast`, never committed): enabled=false default, provider, endpoint, model, API key
- Local audit log of every AI request (metadata sent + verdict) for owner review

## Out of scope
AI-originated suggestions (Layer 3), batch verify-all (add later if used), fine-tuning, telemetry of any kind.

## Tasks (ordered, concrete)
1. Provider abstraction + Ollama client (integration-testable against a running local Ollama, skipped when absent)
2. OpenAI-compatible client with key handling
3. Request builder + privacy unit test (assert payload contains no file content fields)
4. Verdict parsing + trust-cap logic + failure-mode tests
5. Settings UI + storage
6. [Verify] button + advisory rendering in Suggestions tab
7. Audit log; Done notes

## Acceptance criteria (testable)
- With Ollama running locally: [Verify] returns a structured verdict rendered as an advisory line
- Malformed model output, timeout, and offline cases all render as `unsure` (unit tests with canned responses)
- A `keep` verdict never auto-unchecks or blocks; a `delete_ok` verdict never auto-checks (trust-cap test)
- Unit test proves request payloads contain metadata fields only
- App behavior without any AI config is identical to pre-slice

## Tests required
Payload-privacy assertion, verdict parsing (valid/invalid/timeout/offline), trust-cap logic, settings storage. Live-provider checks are opt-in integration tests.

## How to run / test it (exact commands)
```powershell
dotnet test
dotnet run --project Ballast.App   # Settings → AI: enable Ollama, then [Verify] on a suggestion
```

## Risks / notes
- Prompt injection via file *names* is a real (if small) vector: paths/siblings are attacker-influencable strings. Treat all model output as advisory-only data; never parse it into actions.
- Ollama model availability varies; expose a model-name field, no hardcoded model.

## Done notes
- Changed:
- Deviations from slice:
- Run it:
- Known issues / shortcuts:
- Impacts later slices:
