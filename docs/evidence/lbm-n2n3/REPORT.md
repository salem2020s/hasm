# LB-MASTER-01 N-2 / N-3 report (Cloud, claude/lbm-n2n3)

## N-3 (done in memory)
- `IRecurringTemplateUnit.ReplaceAsync(next, expectedRevision, ct)` added; `InMemoryRecurringTemplateStore` implements it under the held template lock (shared `ReplaceLocked`); unit rollback now also restores the template row.
- `RecurringTemplateService.UpdateAsync(actor, companyId, ...)` now does validate, boundary check (`PlanLockedAsync`) and `unit.ReplaceAsync` in ONE `WithTemplateLockAsync`. Legacy company-less overload unchanged (still unguarded, documented).
- SqlRecurringTemplateStore does not exist on this base and is Local's file (owner decision): spec in SPEC-atomic-replace-sql.md.
## N-2
- Authorized 0073/0079 cannot carry the hash (analysis in REQUEST-snapshot-persistence-migration.md); NO migration written. Delivered port `IRecurringSnapshotLedger`, fail-closed `DurableRecurringSnapshotRegistry`, in-memory ledger, SPEC-snapshot-registry-sql.md.
## Tests (in-memory only, no PostgreSQL)
`dotnet test Hasm.Infrastructure.Tests --filter FullyQualifiedName~Hasm.Infrastructure.Tests.Recurring`: 247 passed, 0 failed, 0 skipped (was 233 before: +4 MasterRecurringEditClaimTests, +10 DurableRecurringSnapshotRegistryTests). Only the Recurring namespace was run, not the whole project.
## Mutation evidence
Replaced the atomic path by "plan under lock, store-level replace after release": test `A_claim_that_wins_in_the_old_check_to_replace_gap_can_no_longer_coexist_with_an_applied_payload_edit` FAILED (246 pass / 1 fail); guard restored: 247 pass. Note `A_claim_that_arrives_between...` (blocking-hook test) did NOT fail under that mutation, so it is a complementary lock-blocking test, not the discriminating one.
## Risks
SQL stores unimplemented (Local); PG facts for Local to add are listed in the specs (no PG run here). Snapshot persistence blocked on owner migration authorization.

## Review round 1 (Opus, 23486256: changes requested) - fixes
- H-1: port now takes an explicit `RecurringTemplateLockMode` (Edit: edit/skip/plan, SQL FIRST statement FOR NO KEY UPDATE before the ledger read; Claim: claim/retry, no conflicting lock, ledger's own FOR SHARE serialises). Claim-mode units refuse ReplaceAsync/AddSkipAsync. Ledger does not join the unit transaction (IRecurringRunStore cannot express it). SPEC rewritten, labelled UNVERIFIED-ON-PG, with the 7 PG facts. In-memory serialises both modes with one semaphore (stricter, sound).
- M-1: company-less UpdateAsync removed; tests moved to the company overload.
- L-1: vacuous HookRunStore test deleted (GapStore test is the discriminating one, re-verified below). L-2: revision compared first. L-3: non-reentrancy documented on the port. L-4: REQUEST/spec/doc text corrected (draft-time write, two triggers, claimed_by on retry, text+CHECK, FK to template table).
- New tests: Claim_mode_unit_cannot_replace_or_skip..., Service_claim_retry_use_claim_mode_and_edit_skip_use_edit_mode, A_stale_revision_is_a_precondition_failure....
## Tests (after merging origin/local/lb-next 053becf)
Recurring namespace: 249 passed, 0 failed, 0 skipped. Whole Hasm.Infrastructure.Tests: 7666 passed, 1 failed, 0 skipped: `ReportDesignerFormulaTests.No_floating_point_and_no_io_surface_in_the_designer_sources` ("SqlReportDesignStore.cs contains Npgsql"), caused by Local's file arriving with the merge of 053becf, not by this branch (no file of it touched); Local/lead to resolve.
Mutation (round 1) not re-run on the changed code: the GapStore test still guards the same path (store-level replace after the lock is never called by the company overload).

## Delta review round 2 (c6f55c3c) - fixes
- H-2: Claim-mode SQL unit takes FOR SHARE on the template row as its first statement (port doc and SPEC updated, lock-queue reasoning and PG facts 4a-4c added; UNVERIFIED-ON-PG). New in-memory model test `An_edit_cannot_commit_while_a_claim_unit_that_already_read_the_template_is_open` (edit may not reach its ledger read while a claim unit that read the template is open).
- M-2: `A_claim_that_arrives_between_the_boundary_check_and_the_replace_waits_for_the_edit_and_is_not_lost` and HookRunStore restored; the 300 ms window is replaced by an ordering assertion (the template revision the claim sees when it reaches the ledger must be 2), (no timing window; round 3: the claim is started synchronously inside the edit's ledger read and the test asserts after 50 bounded yields that it has not reached the ledger; the earlier Task.Run version was weak under MUT-B). GapStore test kept.
- L-5: the guarded retry path is covered in the mode-per-operation test.
Tests at this round: Recurring namespace 251 passed, 0 failed, 0 skipped; whole Hasm.Infrastructure.Tests 7668 passed, 1 failed (known unrelated ReportDesignerFormulaTests, Local's SqlReportDesignStore.cs), 0 skipped.
Mutation evidence: (a) guarded-retry mode Claim->Edit plus (b) in-memory Claim mode takes no lock: 2 failed (`Service_claim_retry_use_claim_mode_and_edit_skip_use_edit_mode`, `An_edit_cannot_commit_while_a_claim_unit_that_already_read_the_template_is_open`), 249 passed; reverted, 251 pass.

## Round 3 (M-3, L-6)
- M-3: the test now starts the claim synchronously inside the edit's ledger read, yields 50 bounded steps and asserts the claim has not reached the ledger (the earlier Task.Run version was weak; the word "deterministic" is withdrawn: the guarantee is a bounded-yield check, strong for a non-excluding lock because the claim then reaches the ledger synchronously). MUT-B (Edit-mode unit takes no lock): test run 10 times on the mutant, 10 of 10 failed; reverted, Recurring namespace 251 passed, 0 failed, 0 skipped.
- L-6: SPEC states READ COMMITTED (REPEATABLE READ would raise 40001) and that the template read is a statement after the lock statement; PG facts 4a-4c now follow 4.
