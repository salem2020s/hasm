# Owner-side handoff to unblock the EXISTING Claude Local session (LB-MASTER-01), 2026-12-16

Cloud cannot message or launch Local; the owner relays the prompt below. Do NOT restart Local from scratch: resume the existing session on `local/lb-next` (published head `f9a8bdc51a22c5ec3caa4409674dc1209b027a8d`). Nothing here authorizes a migration, a protected-file change or a merge into any shared branch.

## Cloud status behind this handoff
- N-3 (atomic template replace + durable snapshot port): branch `claude/lbm-n2n3` @ `10959d071e7255a39937c84ce13c8356d31f4241`, three Opus review rounds, round 3 APPROVED (records in `docs/review-records/lbm-n2n3-*` on `feature/batch-1-2-cloud`). `git merge-tree` of that head with `local/lb-next` @ `f9a8bdc5` is conflict-free (result tree `73eda47d838ec275ef012c79c69f82cc94c5af3c`). The contract is unproven on PostgreSQL: PG facts 4a-4c of `docs/evidence/lbm-n2n3/SPEC-atomic-replace-sql.md` must pass in Local's SQL store work.
- N-2 (durable snapshot persistence) needs a migration: NOT authorized, NOT implemented. Local must not wait for it (see task 2).
- N-6 (three failing guard tests): Cloud owns the correction on branch `claude/lbm-n6-guards` (based on `f9a8bdc5`). Local must not edit `ReportDesignerFormulaTests`, `PurchasingNoPostingScanTests`, `EngineCallerEnumerationTests`, or move `SqlReportDesignStore.cs`. Cloud will publish the result and a defect list, if any.

## Resume prompt (paste into the existing Local session)
```
LB-MASTER-01 RESUME. N-1 and N-4 are closed; N-3 is released; N-5 is released; N-6 is Cloud-owned. Do not restart; continue on local/lb-next.

1. Merge the reviewed recurring contract into your branch (merge, never rebase, keep all your newer commits):
   git fetch origin claude/lbm-n2n3
   git merge --no-ff origin/claude/lbm-n2n3     # expected clean; tree 73eda47d838ec275ef012c79c69f82cc94c5af3c at your head f9a8bdc5
   Contract head: 10959d071e7255a39937c84ce13c8356d31f4241. Do not edit the files of that contract other than the SQL store (below).

2. Implement the Local-owned SQL stores from docs/evidence/lbm-n2n3/SPEC-atomic-replace-sql.md: SqlRecurringTemplateStore with the unit-of-work (RecurringTemplateLockMode Edit/Claim, Claim-mode FOR SHARE first statement, READ COMMITTED, ReplaceAsync/AddSkipAsync refused in Claim mode) and real-PG tests for facts 1-4, 4a, 4b, 4c through scripts/test-pg/local-pg-test.sh (strict TRX gate; skipped must be zero). You do NOT need N-2 (snapshot persistence) first: IRecurringSnapshotLedger stays on the in-memory/DurableRecurringSnapshotRegistry port until a migration is authorized; do not invent persistence or columns.

3. Corrections from the independent review (docs/review-records/lb-master-01-local-delivery-review-2026-12-16.md, F1-F13; brief in docs/evidence/lbm-cloud/RESPONSE-N1-N4-2026-12-16.md). Report per finding: fixed / already fixed in <commit> / not fixed + why. Do not defer defects to LB-MASTER-02. In particular:
   - F1: satisfied by task 2 (atomic replace) once its PG facts pass.
   - F2: M-SAL-06 needs a behavioural real-PG test via local-pg-test.sh, not source-text grep.
   - F3: mutation evidence for the surviving mutants (4 of 23 survived); add tests that kill them or document each as an equivalent mutant.
   - F4: MasterSalesDraftWorkflow must compose the readers (no caller-supplied figures taken on trust).
   - F5: MasterSalesReturnApplication must carry the tracked flag; tracked-return expiry stays FAIL-CLOSED.
   - F8: the GRNI verdict must not be disclosed to supplier-scoped callers.
   - A missing approved tax source must never become a silent zero-tax transaction: unknown tax is a refusal. Add a test.
   - F6, F7, F9-F13 (Lows): fix or record per the review record.

4. Run the full unit project and report the exact counts. Expected remaining failures: none caused by you except as listed under N-6 (Cloud-owned). Push local/lb-next as usual and report the new head. No migrations, no protected files, no merges into shared branches.
```

## What the owner does
1. Paste the prompt above into the existing Local session (no new session).
2. When Local reports its new head, give Cloud the SHA; Cloud runs the independent delta review (Opus) before any of it is integrated, and the PostgreSQL validation of Local's SQL through `cloud-validate.sh`.
3. N-2 and any protected change remain pending the owner's exact-hash authorization request, which Cloud will present separately.
