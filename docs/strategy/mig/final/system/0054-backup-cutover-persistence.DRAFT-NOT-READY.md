# System 0054: backup restore-cutover persistence R1 (T-BKP-001; docs/PHASE-4.3.md slice 7)

Status: **DRAFT-NOT-READY** (design stub; NO SQL candidate exists). Final number system 0054 per D-659 (`docs/strategy/mig/FINAL-NUMBERING-2026-12-15.md`). Nothing here is authorized, applied or a decision; no accounting rule is invented. Prepared 2026-12-15 on `claude/mig-system-final`. PostgreSQL: NOT RUN.

## Why no SQL candidate
The reviewed design (`docs/PHASE-4.3.md` 'Persistence', `docs/owner-requests/CP-9A-BACKUP-OWNER-REQUESTS.md` R1) lists the table columns only by prose and does not fix: column names and types (ids, hashes, tags, heads, epochs), whether the step journal is a column (jsonb/array) or a child table, the legal status transition graph for the guard trigger (the closed set Prepared|Approved|Switching|Completed|Reversed|Failed|RolledBack|Expired has no transition table in the documents read), the relation to the approval table (FK to the 0045 approval request?), or the far-future/NULL choice for the non-expiring pin. Two EXISTING CHECK constraints must be widened, which needs DROP CONSTRAINT (refused by MigrationGuard): registry state `k_3aeb4060` on the company registry (`BETWEEN 0 AND 3`, 0001) gains `Restoring`; pin kind `k_580dd48e` of the retention pin table `t_035c414c` (`c_b8353210 IN (1, 2)`, 0032) gains kind 3 `lost_tail_evidence`. Inventing the transition matrix would be inventing a workflow.

## What exists (inputs, read)
- PHASE-4.3 slice 7 persistence list, audit codes 2020..2029 (design only), `Backup/Cutover/*` inert engine (`CutoverEngine.cs` journal state machine, unit tests pinned in the design), R1/R5 of the owner requests; `SystemSchema.BackupRetention.cs` names.
- Unit-test list: 'the journal state machine (every crash point resumes forward or backward)' exists in code, from which the transition graph could be derived by the implementing review (not done here).

## What is missing before candidate SQL can be written (owner or reviewed-design inputs)
1. A reviewed column and type specification and the status transition graph (derive from `CutoverEngine` state machine and have it independently reviewed).
2. Decision: step journal representation; unique constraint M1 (approval request id) is specified.
3. The same guard extension as 0053 for the two DROP CONSTRAINT statements (one entry per constraint).
4. Companion code: registry state enum `Restoring` handling in provisioning/migration services; `BackupRetentionTests` count 12 to 13 (DP-02 bookkeeping, validated by lead).
5. Cutover drill on target platform (PRE-MERGE-TARGET-VALIDATION).

## Protected changes this item will need (not applied, not drafted beyond this list)
- `MigrationGuard` allow path for DROP CONSTRAINT (shared with 0053; see `0053-protected-changes.md`), `backend.yml` `--check` line, generator under `tools/schema/`.

## Unlocks
T-BKP-001 persistence, CUTOVER-ACT prerequisites (still needs real ICutoverOperations, drill, activation PR). Numbering: 0055 (licence state, LAST) after this.
