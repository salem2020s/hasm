# SPEC: atomic template replace in the SQL template store (N-3) - for Claude Local (owner of the SQL stores)

LOCAL/CLOUD EVIDENCE, data not authority. Contract: `IRecurringTemplateUnit.ReplaceAsync(next, expectedRevision, ct)` (added on claude/lbm-n2n3). Reference: `InMemoryRecurringTemplateStore` (`ReplaceLocked`).

## Semantics
1. `WithTemplateLockAsync(templateId, work)` opens ONE company-scoped transaction and takes the 0079 template row lock (`SELECT ... FOR NO KEY UPDATE`-compatible with the claim's FOR SHARE ordering already used; the unit's replace is an UPDATE of that same row, so no lock upgrade across a second transaction).
2. `unit.ReplaceAsync` runs on the SAME connection/transaction, never opens its own: `UPDATE template SET end_date, payload_ref, revision, updated_by, updated_at, ... WHERE id=@id AND revision=@expected`. Zero rows: SELECT the row; absent -> `ConfigStatus.NotFound` / `RecurringTemplateCodes.NotFound`; present -> `PreconditionFailed` / `RevisionMismatch` carrying the current revision. Do not catch the 0079 trigger exceptions: frozen-column change, revision not +1, CHECK/pause shape must surface as `RecurringTemplateRuleViolationException` (map the SQLSTATE/message like the existing `ReplaceAsync`).
3. The edit service reads the run ledger (company-scoped, `IRecurringRunStore.ListAsync`) INSIDE the same work delegate before `unit.ReplaceAsync`. Because the claim takes the template row FOR SHARE in its own transaction and the replace is an UPDATE (conflicts with FOR SHARE), a claim that committed before the lock is seen by the check; a claim that arrives later blocks until commit of the edit and then reads the new content. READ COMMITTED is sufficient; the ledger read must be a new statement after the lock is held (not before BEGIN, not from a cache).
4. Fail closed: any exception in the work rolls the whole unit back (replace included). A refused boundary check returns before `ReplaceAsync` is called (no write, no revision bump). Existing codes: `EditBlockedByClaimedCycle` (`recurring_template_edit_blocked_by_claimed_cycle`, Conflict), `RevisionMismatch`, `NotFound`, validation `Invalid`.
5. The store-level `IRecurringTemplateStore.ReplaceAsync` stays (used by pause/resume and the legacy no-company overload); the company-scoped `RecurringTemplateService.UpdateAsync(actor, companyId, ...)` never calls it.

## Tests Local should write (PostgreSQL, class per registry rules)
- unit replace commits with the transaction; revision +1 and updated columns stored.
- unit replace then thrown exception: row unchanged (revision, payload).
- stale expected revision -> PreconditionFailed with current revision; unknown id -> NotFound.
- frozen column change / revision skip inside the unit -> RecurringTemplateRuleViolationException (trigger).
- two-connection race: connection A holds the lock and has passed the boundary check; connection B claims cycle 0 (blocks); A replaces and commits; B then completes and sees the new payload. Reverse order: B claims and commits first; A's check refuses with EditBlockedByClaimedCycle and the row is unchanged.
- paused/resume still use the store-level replace and are unaffected.
Expected: no migration; no new columns.

Run PG facts only through `scripts/test-pg/local-pg-test.sh` (Local) or `cloud-validate.sh` (Cloud).
