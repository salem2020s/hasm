# REQUEST (owner-authorization process, D-254): durable cycle snapshot hash table

NO migration is written by this branch. Finding: the authorized 0073 run row cannot carry the hash. Its columns are id, template_id, cycle_index, cycle_date, status, document_type (1..64, only set when Produced), document_id (only Produced), failure_reason (1..200, only Failed), attempt, claimed_by, claimed_at, completed_at, revision. CK k_8917c1bb forces document_type/document_id/failure_reason NULL while Claimed, which is exactly when the hash must be written (a draft attempt of the cycle), and failure_reason is free text of a failure (cleared on retry), not a hash. (The guard f_4c6f886a does not refuse every other column change, e.g. claimed_by may change on a retry, but the CHECK alone already rules the existing columns out.) 0079 template/skip rows are per-template or per-skipped-cycle, not per cycle attempt, and the skip row is insert-only for skipped cycles only. Hence a new object is required.

## Proposal (next free company migration number per docs/INTEGRATION-STATUS.md; additive, one table, one guard function, two triggers (row UPDATE/DELETE, statement TRUNCATE))
```
CREATE TABLE <t_snapshot> (
  <c_template_id> uuid NOT NULL,
  <c_cycle_index> integer NOT NULL,
  <c_sha256>      text NOT NULL,   -- with the CHECK below (text + CHECK instead of char(64): no padding semantics)
  <c_recorded_at> timestamptz NOT NULL,
  CONSTRAINT <pk> PRIMARY KEY (<c_template_id>, <c_cycle_index>),
  CONSTRAINT <ck> CHECK (<c_cycle_index> >= 0 AND char_length(<c_sha256>) = 64 AND <c_sha256> ~ '^[0-9a-f]{64}$')
);
```
Guards: BEFORE UPDATE OR DELETE row trigger and BEFORE TRUNCATE statement trigger raise ("cycle snapshot rows are written once and never changed"), same pattern as f_72f91726/r_f4714f48/r_3981d10f. The hash is recorded at DRAFT time by `EligibleRecurringDocumentFactory` (after the claim committed), not in the claim transaction; `IRecurringSnapshotLedger` has no transaction parameter. Payload edits are refused while a cycle is Claimed or Failed, so recording at draft time is sufficient. No FK to the run row (it may not exist for template-only checks); a FOREIGN KEY (<c_template_id>) to the 0079 template table is proposed (templates are never deleted).
Privileges: CompanyRuntimePrivileges SELECT, INSERT only (no UPDATE/DELETE/TRUNCATE). Nothing seeded; inert until the draft factory is registered.
Generator impact: new tools/schema/company-NNNN-recurring-cycle-snapshot.cjs with deterministic opaque names (D-029), new CompanySchema.RecurringCycleSnapshot.cs, migration count pin and PG registry line (Cloud/owner process). Protected: needs the owner's exact-hash authorization.
