# Company 0085: migration evidence retention, encrypted originals, legal hold (T-MIG-006 slice M8)

Status: **DRAFT-NOT-READY** (design stub; NO SQL candidate exists). Final number company 0085 per D-660 (renumbered from 0086; D-659) (`docs/strategy/mig/FINAL-NUMBERING-2026-12-15.md`). Nothing here is authorized, applied or a decision; no accounting rule is invented. Prepared 2026-12-15 on `claude/mig-system-final`. PostgreSQL: NOT RUN.

## Why no SQL candidate
`docs/PHASE-3.27-DATA-MIGRATION-DESIGN.md` (lines 20, 153, 167) says only: retain encrypted originals and immutable reconciliation evidence under 'reviewed retention/legal hold, no automatic purge'; M8 'needs exact-SQL authorization + retention review'; 'attachments/evidence store; key custody' and 'evidence retention periods per jurisdiction' are open (line 198). No retention design is reviewed, no storage model (DB bytea vs the attachment store with its own retention 0031/0072), no key-custody decision, no legal-hold semantics. Candidate SQL would invent retention and custody policy.

## What exists (inputs, read)
- Design section 10 'Evidence' and the evidence digest (SHA-256 over exact bytes, deterministic digest); existing attachment storage with retention (company 0024/0031/0072) as a possible reuse; `SpreadsheetSafe.Neutralize` requirement for exports.

## What is missing before candidate SQL can be written (owner or reviewed-design inputs)
1. Reviewed retention design (storage, encryption and key custody, retention period policy per jurisdiction, legal hold, immutability triggers, no purge path).
2. Dependency on 0084 (stage/evidence record ids) and an owner decision on custody.
3. Independent security and database review.

## Protected changes this item will need (not applied, not drafted beyond this list)
- generator `--check` line; runtime grants (`CompanyRuntimePrivileges`); possibly attachment-store registry changes.

## Unlocks
T-MIG-006 (M8) and the full evidence trail before any apply stage (still gated by D-214).
