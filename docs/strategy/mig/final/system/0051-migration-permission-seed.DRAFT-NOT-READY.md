# System 0051: migration permission seed (T-MIG-002 slice M4b, D-578)

Status: **DRAFT-NOT-READY** (design stub; NO SQL candidate exists). Final number system 0051 per D-659 (`docs/strategy/mig/FINAL-NUMBERING-2026-12-15.md`). Nothing here is authorized, applied or a decision; no accounting rule is invented. Prepared 2026-12-15 on `claude/mig-system-final`. PostgreSQL: NOT RUN.

## Why no SQL candidate
The permission CODES exist (D-642: `company.migration.prepare`, `.approve`, `.apply`, `.accept`, `company.migration.profile.request`, `.approve`; all privileged, in no preset, excluded from Company Administrator). What a 'seed' means is NOT specified anywhere: `docs/PHASE-3.27-DATA-MIGRATION-DESIGN.md` row M4 says only 'company SQL + system permission seed' and 'needs exact-SQL authorization'; D-578 says 'the setting store and permission seed (slice M4, separate exact-SQL authorization)'. No document names the role(s) that receive these codes. Under D-578 TwoPerson/FourPerson the four duties are performed by DIFFERENT users, so the assignment is a segregation-of-duties policy, not a technical detail. Inventing roles or grants is forbidden (D-254, Q-MIG-002 option A analogy: dedicated privileged presets, no auto-grant).

## What exists (inputs, read)
- D-578 and D-642 (codes); design section 4.1 duty matrix and acceptance tests AT-327-DUTY-01..18; 0049 candidate (analyst preset, `company.migration.analyze`) as the pattern.
- `MigrationStageMachine` / `MigrationDutyProfileRules` pure rules in code.

## What is missing before candidate SQL can be written (owner or reviewed-design inputs)
1. Owner/lead decision: which presets hold prepare/approve/apply/accept (one dedicated role per duty, or one 'migration-operator' role per duty profile) and the profile request/approve codes; whether a role may hold two duties (TwoPerson allows preparer=applier, approver=accepter only at USER level, not role level).
2. Whether the seed is only role + permission rows (like 0046/0049) or also seeds anything else.
3. Independent SoD review.

## Protected changes this item will need (not applied, not drafted beyond this list)
- `ApprovedTriggerSwitches` entry (both triggers paused as in 0049); `backend.yml` `--check` line; generator in `tools/schema/`; PresetRoles/parity tests (companion).

## Unlocks
T-MIG-002 / T-MIG-009 M4b activation path (with company 0084 stage persistence); numbering: 0052..0055 wait for this number.
