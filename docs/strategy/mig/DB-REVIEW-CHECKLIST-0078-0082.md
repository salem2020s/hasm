# Independent database review checklist: company drafts 0080, 0078, 0082, 0079 (for the independent reviewer; NOTHING authorized)

Use with `DRAFT-NOTES-0078-0082.md` and the hashes of `OWNER-AUTHORIZATION-PACKAGE.md` section 8. The reviewer is a separate agent (Opus for 0082 accounting and 0079 stock), reads the GENERATOR OUTPUT (not only the logical template), and records the result in `docs/review-records/`. PostgreSQL work only through the sanctioned wrapper (`scripts/test-pg/cloud-validate.sh`, `docs/CLOUD-PG-VALIDATION.md`); nothing here was executed.

## A. Every draft
- [ ] Generator output is deterministic: `--write` then `--check` equal; physical names collision-free against `src/backend` (the library aborts on collision); no name reused from another migration; `[[...]]` references resolve to the intended existing objects (types match: e.g. 0008 exchange-rate id is bigint).
- [ ] Number: matches the lead's allocation in `docs/INTEGRATION-STATUS.md`, no gap below it, header text names the same number as the file; renumbering re-hashed.
- [ ] ADDITIVE only: no DROP, no ALTER of an existing object, no data change; the only touch of an existing table is a declared added trigger (0080) or an FK (0082, 0079); migration guard (`docs/MIGRATION-GUARD.md`) accepts it without an exception.
- [ ] Every new table: DELETE and TRUNCATE refused where the draft claims it (row trigger AND statement trigger for TRUNCATE); append-only tables refuse UPDATE; the guard functions are not SECURITY DEFINER and use no unqualified object the runtime role could shadow (runtime holds no CREATE/TEMP).
- [ ] Guards: immutable columns are exactly those named; revision advances by one; state transitions allow only the listed ones and the final states are final; check constraints agree with the guards (no state the guard can never reach, no state a CHECK forbids that the guard allows).
- [ ] Idempotence and concurrency: unique keys give the idempotency the header claims; each lock is the minimum that serialises the intended pair (state the lock mode and the order, no lock-order inversion with the existing position/row locks); two-session tests exist for each race claimed.
- [ ] Grants: runtime privileges are NOT in the migration; the same PR adds exact rows to `CompanyRuntimePrivileges` (table SELECT/INSERT, column-level UPDATE only for the listed columns, never DELETE/TRUNCATE) and the completeness test passes; compare with DRAFT-NOTES.
- [ ] Company scope: no company-id column needed (database per company); a two-company PostgreSQL isolation test exists; nothing is seeded and tables are empty after migration (test).
- [ ] Lock and duration: measured, not assumed (NOT MEASURED today): record the lock modes of the DDL on the referenced tables and the time on a representative company database; no long ACCESS EXCLUSIVE lock on a hot table.
- [ ] Count pins and the PostgreSQL expected-count registry updated only per DP-02 rules; test fact names of the notes exist; no test skipped.

## B. 0080 recurring template
- [ ] The trigger added to the 0073 run table does not change any 0073 behaviour: run rows of an ABSENT template are still accepted (existing engine tests unchanged); a paused template refuses a claim; a skipped cycle refuses a claim; a run refuses a skip; the retry UPDATE (status 3 to 1) is refused on a paused template; the FOR SHARE (claim) versus FOR NO KEY UPDATE (skip) pairing really serialises (two-session test) and cannot deadlock with the engine's claim/complete paths.
- [ ] Rule columns immutable (A1); pause columns consistent; end date >= start date; unit and every domain equal `RecurrenceRule.IsValid`; time zone text length only (validity is application).
- [ ] Nothing depends on N-321-1/2 or AR-34 (no approval or retry column).

## C. 0078 report designer
- [ ] Deferred constraint trigger: header current version equals the highest version at COMMIT for header-first order (the only possible one: version-first is refused) AND fails when a version is inserted without a header update; a rollback leaves neither; the version guard refuses disabled designs (A1) and non-contiguous numbers under concurrency.
- [ ] sha256 recomputed in the database; JSON-object and 64 KiB limits; names change only with a version; owner and base definition immutable.

## D. 0082 FX rate sources (Opus accounting plus database safety; Class B)
- [ ] Posting table 0008 is untouched; only a confirmed SPOT rate carries `exchange_rate_id` (CkLink both directions), link unique, set only at the 1 to 2 transition, same transaction as the 0008 append (application test).
- [ ] The link names a 0008 row with the same currency, rate and date; superseded_by is not self, same currency/kind/date and confirmed at commit (deferred; old 2 to 3 first, then new 1 to 2).
- [ ] Partial unique index enforces one confirmed rate per currency, kind and date; supersede path replaces without a window of two active rows; decider differs from enterer in every non-proposed status; rejected needs a note; estimated needs note AND evidence; observed rates need source AND evidence.
- [ ] Classification table insert-only, approver differs from proposer, account FK; nothing infers monetary status from account type or number (code review of the consumer).
- [ ] No source, rate or classification seeded; no legal source invented (Q-FX-003/006 stay evidence limitations); FX-1, FX-4, FX-5 tables are NOT here (D-214 closed).

## E. 0079 stock reservations (Opus; protected costing is NOT in this migration)
- [ ] Quantity numeric(28,10) > 0; mandatory `expires_at` > creation; idempotency key unique; item must be an active goods item, not tracked; warehouse active at insert; status 4 unreachable; expired only when transaction_timestamp() >= expires_at (a forged released_at changes nothing); 30-day maximum CHECK; final states final; resolution release needs the reference (database cannot prove authorization: application test required).
- [ ] Partial index on active (item, warehouse) with INCLUDE is used by the position-sum query (plan check) and its predicate has no volatile function.
- [ ] Confirm NO posting/cost-ledger guard is in the SQL; the application guard (`stock_reserved`, full-enumeration test, two-session tests of contract section 10) is a separate protected-area PR; Q-R7 workflow (`RESERVATION-REVERSAL-RESOLUTION-DESIGN.md`) independently accounting-reviewed first.
- [ ] Review the DB-backstop question of Q-R8 (only if the application guard is found insufficient).
