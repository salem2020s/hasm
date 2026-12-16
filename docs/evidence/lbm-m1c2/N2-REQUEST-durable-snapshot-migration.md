# N-2 (M-REC-06): REQUEST for a durable recurring cycle-snapshot table. UNAUTHORIZED. NO MIGRATION FILE EXISTS.

Status: complete request for the owner's exact-hash authorization (D-254). This branch adds NO file under any `Migrations` directory, NO generator under `tools/schema`, NO change to `CompanyRuntimePrivileges` or to `CompanySchema*`. Everything below is proposal text. Owner-reserved: exact protected SQL migration (CLAUDE.md "Owner authorization is requested ONLY for").
Supersedes `origin/claude/lbm-n2n3:docs/evidence/lbm-n2n3/REQUEST-snapshot-persistence-migration.md` and `SPEC-snapshot-registry-sql.md` (their analysis is kept; the port name is corrected to Local's real port `IRecurringSnapshotRegistry.RecordOrVerifyAsync(templateId, cycleIndex, sha256, ct)` returning `RecurringSnapshotCheck { Recorded, Matches, Changed }`, `Recurring/MasterRecurringDraftWorkflow.cs`; the `IRecurringSnapshotLedger`/`DurableRecurringSnapshotRegistry` names of that branch do not exist on Local's head 065c7c27).

## 1. Why a new object is needed (verified against company 0073 and 0079)
* 0073 run row columns: id, template_id, cycle_index, cycle_date, status, document_type, document_id, failure_reason, attempt, claimed_by, claimed_at, completed_at, revision. CHECK `k_8917c1bb` forces `document_type`, `document_id`, `failure_reason` NULL while the status is Claimed, which is exactly when the hash must be written; `failure_reason` is bounded free text of a failure, cleared on retry; no existing column can carry a 64-hex hash without abusing its meaning.
* 0079 rows are per template (`RecurringTemplate`) or per skipped cycle (`RecurringRunSkip`, insert-only, skipped cycles only): not per cycle attempt.
* Hence one new insert-only table. Without it the workflow refuses every replay (`recurring_cycle_snapshot_not_durable`), which is the current fail-closed behaviour: nothing is unsafe today, M-REC-06 durability is simply unavailable.

## 2. Schema proposal (additive, forward-only, one table, one guard function, two triggers)
Logical names (physical names are generated deterministically, D-029; never hand-written):
```
CREATE TABLE {{RecurringCycleSnapshot}} (
    {{RecurringCycleSnapshot.TemplateId}}  uuid        NOT NULL,
    {{RecurringCycleSnapshot.CycleIndex}}  integer     NOT NULL,
    {{RecurringCycleSnapshot.Sha256}}      text        NOT NULL,
    {{RecurringCycleSnapshot.RecordedAtUtc}} timestamptz NOT NULL,
    CONSTRAINT {{RecurringCycleSnapshot.Pk}} PRIMARY KEY (TemplateId, CycleIndex),
    CONSTRAINT {{RecurringCycleSnapshot.CkValues}} CHECK (CycleIndex >= 0 AND char_length(Sha256) = 64 AND Sha256 ~ '^[0-9a-f]{64}$'),
    CONSTRAINT {{RecurringCycleSnapshot.FkTemplate}} FOREIGN KEY (TemplateId) REFERENCES [[RecurringTemplate.Table]] ([[RecurringTemplate.Id]])
);
CREATE FUNCTION {{RecurringCycleSnapshot.FnGuard}}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN RAISE EXCEPTION 'cycle snapshot rows are written once and never changed'; END; $$;
CREATE TRIGGER {{RecurringCycleSnapshot.TrRow}}      BEFORE UPDATE OR DELETE ON {{RecurringCycleSnapshot}} FOR EACH ROW       EXECUTE FUNCTION {{RecurringCycleSnapshot.FnGuard}}();
CREATE TRIGGER {{RecurringCycleSnapshot.TrTruncate}} BEFORE TRUNCATE         ON {{RecurringCycleSnapshot}} FOR EACH STATEMENT EXECUTE FUNCTION {{RecurringCycleSnapshot.FnGuard}}();
```
* `text` plus CHECK (not `char(64)`): no padding semantics. No FK to the 0073 run row: the run row may not exist for a template-only check and the draft hash is recorded AFTER the claim committed. FK to the 0079 template table is proposed (templates are never deleted; verify the 0079 trigger set before authorizing). Nothing is seeded; inert until the draft factory is registered. Same guard pattern as 0073/0079 (functions NOT SECURITY DEFINER, no `search_path`, as the runtime role holds no CREATE).
* Number: NOT allocated here. D-668 (supersedes the numbers of D-659 for the ready items) fixes company 0076-0082 as the ready, merged-order chain and leaves 0083 onward provisional for blocked items (cheque identity, cheque B, stage persistence, evidence retention, ...). The number of this table is a lead/owner allocation in `docs/INTEGRATION-STATUS.md` after those provisional items (migrations are contiguous and the loader refuses gaps); it is NOT 0083 by default. Placeholder in this text: `00NN`.

## 3. Generator and application needs (Cloud, after authorization)
1. `tools/schema/company-00NN-recurring-cycle-snapshot.cjs` on `lib-b6-generator.cjs` (`defaultNumber`, `slug`, `csName: RecurringCycleSnapshot`, `seed: hasm.company.recurring-cycle-snapshot.v1:`), `--write` then `--check`; generates `Migrations/00NN_company_recurring_cycle_snapshot.sql` and `CompanySchema.RecurringCycleSnapshot.cs`, and adds `RecurringCycleSnapshotMap` to the concatenation in `CompanySchema.cs`. (Protected paths: `tools/schema/**`, `Migrations/**`.)
2. `CompanyRuntimePrivileges`: `(CompanySchema.RecurringCycleSnapshot.Table, ["SELECT", "INSERT"])` only (never UPDATE, DELETE, TRUNCATE). Add the generator `--check` step to `.github/workflows/backend.yml` like the 0082 step (protected workflow: owner instruction required).
3. Pins that change with a new migration (find with `grep` at authorization time): `CompanyProvisioningTests` (migration list and the retry expectation `AppliedMigrations`), tests that enumerate migration versions, the PG expected-count registry (DP-02 bookkeeping, section 5), migration directory contiguity tests.
4. Application adapter (Local's or Cloud's file, by assignment): `SqlRecurringSnapshotRegistry : IRecurringSnapshotRegistry` on the company connection: `INSERT INTO {snapshot} (...) VALUES (@t, @c, @h, @now) ON CONFLICT (template_id, cycle_index) DO NOTHING RETURNING sha256`; a returned row = `Recorded`; otherwise `SELECT sha256` for the key: equal = `Matches`, different = `Changed` (stored value untouched). Database exceptions PROPAGATE (the factory fails the cycle; an error is never read as a match). The hash is validated as 64 lowercase hex in the adapter before any statement (the CHECK repeats it). Recorded at draft time after the claim committed; the port has no transaction parameter (add one only if the draft insert must share the transaction).

## 4. Tests to write (PostgreSQL class `MasterRecurringSnapshotPgTests`, strict wrapper, zero skipped)
1. first insert is `Recorded`; same hash `Matches`; different hash `Changed` and the stored value is unchanged (re-read).
2. two concurrent first writers with the SAME key: exactly one `Recorded`, the other `Matches`; with DIFFERENT hashes: exactly one `Recorded`, the other `Changed`.
3. UPDATE, DELETE and TRUNCATE are refused (as the runtime role; mutant proof: trigger switched off on the disposable DB makes the test fail).
4. CHECK refusals: upper-case hex, 63 and 65 characters, negative cycle index, non-hex; FK refusal for an unknown template.
5. isolation: another company's database cannot see the row (company database isolation).
6. runtime role privileges: SELECT and INSERT granted, UPDATE/DELETE/TRUNCATE not.
7. unit (no PG): adapter maps outcomes; exception propagates; invalid hash refused before SQL; `EligibleRecurringDocumentFactory` replay refusals unchanged.

## 5. Registry lines (DP-02 request text; `.github/workflows/backend.yml` is NOT edited here)
`MasterRecurringSnapshotPgTests = <N>` where N is the real discovered `[PostgresFact]` count (expected 7 per section 4 items 1-6 plus a theory counted by its rows: recompute from discovery, never from this text) and the registry header total recomputed; plus the generator `--check` step. A bookkeeping line may be added only after the class exists and its count is verified (DP-02 limits).

## 6. Alternatives considered
* Carry the hash in `RecurringRun.failure_reason`: rejected (meaning abuse, CHECK forbids it while Claimed).
* Add a column to the 0073 run table: rejected (the run row does not exist before the claim for template-level checks; it would be a table change to an authorized object; a second object is additive).
* Store the hash in the audit detail: rejected (no unique key, not a lookup).
* Keep in-memory only: leaves replay refused (fail closed); acceptable until the owner authorizes this request.

## 7. What the owner must authorize
The exact bytes (generated SQL + dictionary + privileges entry + workflow step) once Cloud generates them from this text, the allocated number, and the DP-02 registry line. Until then M-REC-06 durability stays unavailable and the factory stays fail closed.
