# Independent review record

* **Pull request:** #238 (Draft; Phase 3.8D threat T2, slice A3: commit-time grant checks and the epoch text rebuilt from the rows, company migration 0043; inert, activation CLOSED)
* **Head SHA reviewed (full 40 characters):** a935c00bc6e67dff607e6b9710c9a0fbee4961fa
* **Reviewer context:** independent security reviewer, a separate agent with no prior context; it did not write or prepare this PR. Model: Claude Opus 5.5 (claude-opus-5-5). The author and the preparer of the PR were Sonnet-family agents. Prompt summary: an adversarial security review of the FULL diff of PR 238 against origin/main (base 5b7b58c), against design v5 sections 4.3 "At commit", 4.4, 4.5 and 16. The prompt also asked: try to commit a replay execution without a valid grant (rows changed after the grant, extra or missing rows, multi-execution transactions, UPDATE, DELETE, TRUNCATE, ON CONFLICT, SET CONSTRAINTS, session_replication_role, DISABLE TRIGGER, deferred trigger order); check the coverage of the 15 row triggers against everything the builders read; check SQL against .NET text parity, session independence and name resolution; check the renumbering 0039 to 0043 and the rename TrCommitMemberRows to TrCommitMemberRowsRecheck; check the test-base automatic grant; spot-check mutations; recount the registry; check protected files and the runtime effect. This is the first RECORDED review of this head. An earlier reviewer's approval at 58fdc55, given in notes only, was not relied on. The earlier record `PR-238-t2-a3-review.md` (OSEC, at 135a29e, request changes for H1) was read for context.
* **Scope read:** the full diff origin/main...a935c00 (29 files, +1064/-101), read in full:
  * `0043_company_replay_epoch_commit.sql`: `f_ed7de326` FnRowsText, `f_1b420f88` FnCheckExecution, `f_1d4e7d62` FnRecheck, and 15 DEFERRABLE INITIALLY DEFERRED constraint triggers AFTER INSERT OR UPDATE OR DELETE;
  * its generator `tools/schema/company-0043-replay-epoch-commit.cjs` and `CompanySchema.ReplayEpoch.cs`;
  * `Costing/EpochText.cs` (the P group), `PlanExecutionTestBase.cs`, `ReplayEpochCommitTests.cs` and every other test edit;
  * `backend.yml` and the earlier review record.

  For context: 0036 (the execution BEFORE INSERT trigger that sets `c_fbd0bc4b := pg_current_xact_id()`, the append-only and TRUNCATE guards, the completeness trigger `r_cb401ad1`, the member, entry, plan and approval deferred triggers, and the closure and line insert guard), 0037 and 0038 (`f_b91ccdde`, `f_d1f54594`, `f_0d106e4a`, `f_71bbfd33`, `f_327807fe`), 0020 (the deferred triggers on positions and operations), `CompanyRuntimePrivileges.cs`, and every CONSTRAINT TRIGGER of company migrations 0001 to 0043.
* **Checks run (commands and results):**
  * Read-set enumeration:
    * FnRowsText reads the execution, member, entry, layer, consumption, lineage, operation and position tables.
    * FnCheckExecution reads the execution, grant-use, grant and key tables.
    * Through `f_b91ccdde` and `f_0d106e4a`, the message reads the plan, approval, identity and plan-line tables. The closure enters only through the plan column `c_f00fd9d5`, which is recomputed and guarded by 0036. Closure and line rows can only be written while the plan is in draft, in its creating transaction.
    * `f_327807fe` reads no table.

    The 15 tables match the 15 triggers exactly. All 15 are on INSERT, UPDATE and DELETE, and every relation is written `public.`.
  * Static review:
    * No SECURITY DEFINER, no SET search_path and no dynamic SQL in 0043.
    * The runtime role holds SELECT only on the grant, use, key, execution, journal, member and lineage tables (CompanyRuntimePrivileges.cs is unchanged by this PR).
    * TRUNCATE is refused by BEFORE TRUNCATE guards on the 0036 and 0037 tables. The runtime role holds no TRUNCATE on the ledger tables.
    * `c_fbd0bc4b` is set by 0036's BEFORE INSERT trigger and is never client-supplied, and execution rows are append-only.
    * SQL and .NET ordering compared group by group. uuid order equals the ordinal order of the lower-case text, NULL orig appears only for the single event operation, and `restores` sorts f before t on both sides. Formats compared: numeric at scale 10 and 6, to_char 'YYYY-MM-DD', bigint entry ids, and '' for no rows.
    * Trigger name order: each A3 trigger sorts after the 0036 deferred trigger of the same table (execution, entry, member, plan, approval). The guard logic in the generator compares the physical names and was not weakened, and the rename only changes the hash input.
  * `node tools/schema/<every generator>.cjs --check`: 21 of 21 match.
  * `dotnet build src/backend/Hasm.slnx -c Release`: 0 errors.
  * `dotnet test tests/unit/Hasm.Infrastructure.Tests -c Release --filter EpochTextTests|ReplayEpochSchemaDerivationTests|MigrationGuardTests|CompanySchemaTests`: 286 of 286 passed.
  * PostgreSQL, isolated cluster only (`scripts/test-pg/run-isolated.sh`, private namespace on 5433; queued behind another agent's run, one heavy suite at a time), filter ReplayEpochCommitTests|EpochContentEngineOracleTests|EpochTextColumnPinTests|ReplayGrantVerificationTests: all 26 PR tests passed, plus my temporary probe test.
  * Reviewer probe test: FIFO epoch with a valid automatic grant, then `SET CONSTRAINTS ALL IMMEDIATE`, then a change. Run as the owner with only the non-constraint guards of the touched table disabled. Results:
    * P1, an O line change (operation key): refused, epoch_differs_from_the_signed_epoch.
    * P2, the identity row of the message: refused, grant_signature_invalid_at_commit.
    * P3, a fully consumed pre-epoch layer of the same position re-opened, visible only to the P open-layer count: refused, epoch_differs.
    * P4, DELETE of an epoch consumption row: refused, epoch_differs.
    * P5, IMMEDIATE then DEFERRED again, then a layer change: refused, epoch_differs.
    * R1, as the runtime role, `SET LOCAL session_replication_role = replica`: 42501.
    * R2, as the runtime role, `ALTER TABLE ... DISABLE TRIGGER <A3 layer trigger>`: 42501, must be owner.
    * Control (early firing only): committed. No execution persisted after P1 to P5.

    The probe was then removed.
  * Mutation spot-checks (each applied to 0043, rebuilt, and run on ReplayEpochCommitTests and EpochContentEngineOracleTests, 17 tests, then reverted; each was caught):
    * M1, drop the layer recheck trigger: 2 failed (H1_a_session_that_fires... and the trigger catalog test).
    * M2, P open-layer count `> 0` changed to `>= 0`: 1 failed (The_sql_epoch_text_of_a_real_fifo_epoch...).
    * M3, drop the expiry rule: 1 failed (An_execution_without_a_grant_use_or_with_a_grant_that_expired...).
    * M4, the recheck runs only for events on the execution and use tables: 1 failed (H1_a_session_that_fires...).
  * Registry: backend.yml at the head sums to 1905 over 305 classes, matching its title. The only change is `"ReplayEpochCommitTests": 9`, and the file has 9 Postgres test attributes. No class count was lowered and no test was deleted. The other test edits are:
    * fixtures that add `SET CONSTRAINTS ALL IMMEDIATE` before re-enabling a guard (needed because ALTER TABLE refuses pending trigger events);
    * Script initialisers that add the grant fields;
    * the verifier-caller pin, which adds FnCheckExecution;
    * the column pin, extended to the position, member and lineage tables;
    * the 1888-byte vector `4329df10…`.
  * Protected files (CLAUDE.md, `.github/required-checks.json`, `secret-scan-allow.json`, CODEOWNERS, `verification.yml`, `tools/verify/**`): no diff. `MigrationGuardTests` gains one exact pin entry, 'Company:0043_company_replay_epoch_commit.sql:pg_current_xact_id'. The guard code itself is unchanged.
  * Renumbering: company migrations 0001 to 0043 are contiguous. Pins are company 43, system 42 and extra test migration 0044. The only stale "0039" mentions are in the historical record bound to 135a29e. Physical names include the migration number, so every name was regenerated. None was merged before, so no merged name is reused.
  * `git merge-tree origin/main a935c00` (main 3e75de8, docs-only since 5b7b58c): clean, and company 0043 is still free.
  * Hosted checks on a935c00, read by REST: backend-build-test, postgres-integration (completed 06:29Z), ci-guard, secret-scan, dependency-scan, guard-selftest and docs-traceability all completed success. The duplicate-event runs were skipped.
* **Findings:** no Critical, no High, no Medium. I did not find a way to commit an execution without exactly one use of a valid, unexpired, unrevoked grant whose signature verifies over the message rebuilt from the rows and whose digest equals the epoch text rebuilt from the rows.
  * L1 (Low, performance after activation), 0043 `f_1d4e7d62`: every row write to the 13 ledger, plan and identity tables now queues a deferred event. Today that is every stock posting in production, because the runtime role writes the cost tables. At commit, each event runs `SELECT … FROM t_5b1a018a WHERE c_fbd0bc4b = pg_current_xact_id()`, and `c_fbd0bc4b` has no index.
    * Today: a scan of an empty table, so negligible.
    * After activation: O(row events × executions) per posting transaction.
    * In an execution transaction: one full check, including the RSA verify, per queued event.

    Not measured by me. Follow-up before activation: an index on the execution xid column (a new migration), and possibly a per-transaction de-duplication.
  * L2 (Low, operational): because of the deferred events, `ALTER TABLE` on any of the 15 tables after a write to it in the same transaction now fails with "pending trigger events" (the PR's fixtures had to flush with SET CONSTRAINTS ALL IMMEDIATE). A future migration or maintenance script that writes and then alters one of these tables in one transaction must flush first. Record it in the migration-authoring notes.
  * L3 (Low, information), the generator ordering guard: it covers the five tables with a 0036 deferred trigger. 0020's deferred trigger on the operation table (`r_d621465c`) sorts after A3's `r_1297ff3a`, so on the same operation-insert event A3 may report first. Both are read-only checks and the commit fails closed either way, so this has no security effect. The header claim ("after the 0036 deferred trigger") is accurate as worded.
  * L4 (Low, documentation and tests):
    * The PR body says "4 functions"; the migration has 3 (FnRowsText, FnCheckExecution, FnRecheck).
    * The inertness test asserts SELECT-only for the grant, use and execution tables, but not for the member, lineage and journal tables (they are SELECT-only in CompanyRuntimePrivileges.cs).
  * Ruling, the test-base automatic grant: it does not affect production. It lives only in the test base, and the extra INSERT on the grant tables is granted only to the test database's role. The dry run runs in a transaction that always rolls back. A script that fails its dry run gets no grant. Refusal tests assert their specific reasons, so they still meet their own refusals.
  * Ruling, TrCommitMemberRowsRecheck: the rename is a token change only. The guard (`physical(mine) > ext(theirs)`, the same five pairs) is identical in logic, the physical order holds (`r_d4a48b03` > `r_885d49c2`), and the catalog test checks the same order in the database.
* **Blocker or High findings open:** none
* **NOT VERIFIED:** the following were not checked by me.
  * `node tools/verify/verify-head.js --pr 238 --expect-sha a935c00…`: not run (no gh CLI; GitHub only through the MCP tools in this session). The check states were read by REST instead.
  * The full PostgreSQL suite was not run locally; hosted postgres-integration on a935c00 is green.
  * The performance of L1 was not measured.
  * The no-TEMP/no-CREATE invariant of design 4.5 was not re-run (it belongs to A1).
  * I spot-checked 4 mutations of my own, not the 17 claimed.
  * Design test 4's journal part is slice A4 and out of scope.
  * My record commit changes the head, so the exact-head gates must be repeated on the new SHA.
* **Verdict:** approve
