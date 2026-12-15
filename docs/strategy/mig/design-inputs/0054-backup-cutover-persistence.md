# Design input: system 0054, backup restore-cutover persistence R1

Status: DESIGN INPUT (2026-12-15, Cloud, D-664). Documentation only: NOT a decision, NOT an authorization, no SQL, no hash issued, nothing applied or activated. Numbering per D-659/D-660 (`docs/strategy/mig/FINAL-NUMBERING-2026-12-15.md`). Sources are cited by id; where they are silent this document says so. PostgreSQL: NOT RUN. Answered questions are not reopened; "Undecided" lists only what the approved sources leave open, each once, with a proposed configurable default (a proposal, never an approval).

## 1. Approved (sources)
- Q-BKP-001 (ACCEPTED-CONDITIONAL, Owner): authorize exact bytes only after generation and database-safety review (D-081, D-143..D-153, D-229); exact-head independent review; no authorization asserted. Q-BKP-002: approval operations for destination retirement/attestation authorized only after a number is allocated and only if a data row is needed (D-264, D-265, D-096). Q-BKP-003: lost-tail events: no silent loss of posted accounting events (SRS 19.3), accounting review outstanding. Q-BKP-004: live activation deferred to Beta preparation.
- Design `docs/PHASE-4.3.md` "Persistence" (slice 7) and `docs/owner-requests/CP-9A-BACKUP-OWNER-REQUESTS.md` R1: table `restore_cutover`, append-only; request id, company id, set reference (run id, signed manifest hash), prepared copy tag, acknowledgement hash, approval request id; steps journal (step, state, at); old and new heads, V_old, epochs, safety-backup run id, retained database tag and folder name; status closed set Prepared|Approved|Switching|Completed|Reversed|Failed|RolledBack|Expired, transitions guarded by a trigger, nothing deleted; registry state CHECK gains `Restoring` (busy for provisioning/migration); retention-pin kind CHECK gains kind 3 `lost_tail_evidence` (non-expiring); UNIQUE on approval request id (M1); no company migration; audit codes 2020..2029 (detail carries database tags only).
- D-661: system 0053 and 0054 share ONE consolidated protected request for the DROP CONSTRAINT guard allow path; 0054 has no migration-free route.
- Silent: column names/types, journal representation, the transition graph, relation to the approval table, the far-future vs NULL pin expiry.

## 2. Semantics the approvals imply
- `restore_cutover`: one row per cutover request, append-only with only the status (and journal) advancing along guarded transitions; no DELETE ever; UNIQUE (approval_request_id).
- Status set exactly the eight values; the guard trigger permits only transitions that the inert `CutoverEngine` journal state machine can produce (derive and independently review; the unit test "every crash point resumes forward or backward" already exists in code). Terminal states: Completed, Reversed, Failed, RolledBack, Expired (a terminal row never leaves its state; to be confirmed against the engine).
- Registry state CHECK (`BETWEEN 0 AND 3`) widened to include Restoring; pin kind CHECK (`IN (1,2)`) widened to include 3. Both are CHECK replacements (DROP + ADD), which MigrationGuard refuses until the protected allow path exists; existing rows must satisfy the widened checks (pure widening).
- Detail fields store tags/ids/hashes only, never names or paths.
- Tests: transition matrix positive/negative; no delete; unique approval id; widened checks accept new values and old rows remain valid; count of `BackupRetentionTests` 12 to 13 (DP-02 bookkeeping validated by lead); cutover drill on the target platform (PRE-MERGE-TARGET-VALIDATION) before activation. The gate `CutoverAvailable == false` stays; the migration activates nothing.

## 3. Genuinely undecided (listed once)
| # | Item | Proposed configurable default | Decides |
|---|---|---|---|
| U1 | Column names and types | derived 1:1 from the prose list above by the generator; independently database-reviewed | Lead (D-048); Owner by exact hash |
| U2 | Steps journal: jsonb/array column vs child table | child table append-only (keeps the append-only rule enforceable per row) | Lead, DB review |
| U3 | Transition graph | exactly the engine's reachable transitions, reviewed | Lead + independent review |
| U4 | Approval link: FK to the 0045 approval request or an unconstrained id | FK where the approval table lives in the same database; otherwise unique id only | Lead |
| U5 | Non-expiring pin: NULL or far-future | NULL if the pin table and its guard (slice 6) accept it, else far-future constant | Lead (slice 6 guard) |

## 4. Dependencies and ordering
- Number 0054 per D-659: after 0053 (session-revoke widening, shares the DROP CONSTRAINT allow path), before 0055 (licence, LAST). Protected: `MigrationGuard` DROP CONSTRAINT allow path (one entry per constraint, owner-reserved, consolidated per D-661), `backend.yml` `--check` line, generator in `tools/schema/`. Unlocks T-BKP-001 persistence; CUTOVER-ACT still needs real `ICutoverOperations`, drill and activation PR.
