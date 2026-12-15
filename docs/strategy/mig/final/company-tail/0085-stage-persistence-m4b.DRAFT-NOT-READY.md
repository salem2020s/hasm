> RENUMBERED 2026-12-15 (owner accepted in principle; D-671): in the authorization package r9 this item is company **0083** (was provisional 0085). Hashes of files in this directory are of the OLD numbering and are void for authorization; the final bytes are under `../tail1/` (`../OWNER-AUTHORIZATION-CONSOLIDATED-2026-12-15-r9.md`).

# Company 0085: migration stage persistence M4b (T-MIG-002; Q-MIG-009)

Status: **DRAFT-NOT-READY** (design stub; NO SQL candidate exists). Provisional number company 0085 (D-668; was 0084 per D-659) (`docs/strategy/mig/FINAL-NUMBERING-2026-12-15.md`). Nothing here is authorized, applied or a decision; no accounting rule is invented. Prepared 2026-12-15 on `claude/mig-system-final`. PostgreSQL: NOT RUN.

## Why no SQL candidate
`docs/PHASE-3.27-DATA-MIGRATION-DESIGN.md` row M4 names the records (stage, cutover, plan hash, actors, evidence digest records; the per-company duty profile setting, D-578) and the evidence digest definition (section 137: SHA-256 over plan hash, company-context fingerprint, canonical reconciliation report), but gives NO table or column list, no state set for the stage beyond the pure `MigrationStageMachine`, no keys/idempotency design and no append-only vs updatable rules. Profile rules known (D-578): stored per company; changeable only with independent approval and never while a stage is open; the profile in force is recorded in the evidence. Q-MIG-009 (M4b to M11) is listed in the owner consolidated request as 'stage persistence/M4b-M11'. A table design would invent workflow fields.

## What exists (inputs, read)
- D-578, D-642, design section 4.1 (duty matrix, AT-327-DUTY-01..18), section 137 (evidence digest), `B/DataMigration/MigrationStage.cs` (unwired pure code), `MigrationStageMachine`, `MigrationDutyProfileRules`.

## What is missing before candidate SQL can be written (owner or reviewed-design inputs)
1. A reviewed persistence design: tables, columns/types, keys, idempotency, which fields are immutable after Prepare (plan hash, evidence digest), actor columns per duty, profile setting table with its approval linkage, guard triggers (no apply without approval bound to digest).
2. Q-MIG-009 owner answer; runtime grants list (companion `CompanyRuntimePrivileges`).

## Protected changes this item will need (not applied, not drafted beyond this list)
- generator `--check` line in `backend.yml`; `CompanyRuntimePrivileges` and count pins; registry bookkeeping (DP-02).

## Unlocks
T-MIG-002, T-MIG-009 apply path (still gated by D-214 and `ApplyAuthorized=false`). Numbering: 0086..0087 wait on it.
