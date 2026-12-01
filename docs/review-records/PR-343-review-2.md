# Independent review record

* **Pull request:** #343
* **Head SHA reviewed (full 40 characters):** 5d3c44597344a34a32272d561daa1d0d3373bcb7
* **Reviewer context:** separate agent (independent reviewer subagent, Claude Opus model family), own detached worktree; not the author's context. Prompt: independent critical re-review of PR 343, full diff against origin/main plus delta f647eef9..5d3c4459, mutation checks of review-1 M-1, L-1, L-3, registry counts, runtime, ci-guard, migrations, hosted checks.
* **Scope read:** full `git diff origin/main...origin/feature/phase-3-13-s3h-5-design-deferred` (backend.yml, DECISIONS.md D-312, PR-343-review-1.md, CommercialDirectOutboundEffect.cs, ExecutionApprovalTests.cs, ExecutionFollowUpTests.cs, ExecutionInvariantPropertyTests.cs) and delta f647eef9..5d3c4459; DocumentLinkService.cs refusal order (lines 121-156).
* **Checks run (commands and results):** isolated 5433 runs, four mutations, ci-guard, registry count, hosted check-runs (details below)
  * `scripts/test-pg/run-isolated.sh <wt> --build --filter "ExecutionInvariantProperty|ExecutionAccountPreLockTests"` (isolated 5433 namespace cluster): 5/5 passed, 184 s; standard property class 3 m 02 s, extended class 2 m 17 s.
  * Mutations (each its own worktree, extended class only, isolated 5433): (m1) DocumentLinkService.cs:122 `document_not_approved` renamed -> FAILED (Expected "document_not_approved"); (m2) test case-builder line for the cancelled order removed -> FAILED "document_not_approved was never exercised (link_exists=75, link_not_allowed=39, over_fulfilment=15, link_between_executing_documents=10)"; (m3) DocumentLinkService.cs:138 `link_between_executing_documents` -> `link_not_allowed` -> FAILED (Assert.Contains filter not matched); (m4) test prediction for the separate-invoice case flipped (link_exists <-> over_fulfilment) -> FAILED. All four mutants killed; all five codes hit and asserted against design-derived predictions.
  * Fact counts per class: ExecutionAccountPreLockTests 3, ExecutionInvariantPropertyExtendedTests 1, ExecutionInvariantPropertyTests 1, ExecutionFollowUpTests 6 = backend.yml registry; title 2159 (+4 vs 2155, matching the +3 +1 new facts).
  * `node tools/verify/ci-guard.js --base origin/main`: "no weakening of verification found".
  * No migration file in the diff; production diff is only the account FOR SHARE pre-lock in CommercialDirectOutboundEffect.cs; no type registration/activation changed.
  * Standard profile: base RunAsync(1, 200, 5, 8, extended:false); the extra roll is taken only when extended, so the standard random stream is unchanged.
  * Hosted check-runs of the head: backend-build-test, ci-guard, dependency-scan, docs-traceability, e2e-fullstack, guard-selftest, secret-scan success; postgres-integration in_progress at review time.
* **Findings:** no Critical, no High, no Medium; review-1 M-1 and L-3 fixed, L-1 recorded not implemented, L-4 open, one new Low (details below)
  * M-1 (review 1): FIXED in 5d3c4459 — every candidate case is tried per step and a per-code hit assertion added (ExecutionInvariantPropertyTests.cs:138-149, 238-243); verified by mutations m1-m4.
  * L-1 (review 1): reworded only, not implemented; D-312 (3) records the item-group chain pre-lock (RefuseIneligibleUnderLocksAsync, StockPosting.Negative.cs) as NOT DONE, required before activation and needing its own deadlock test. No lock code added, so no new lock-order risk. Accepted as recorded Low (activation stays forbidden).
  * L-3 (review 1): FIXED — ShortClosed event count asserted (ExecutionInvariantPropertyTests.cs:96); no-config test asserts an unrelated account stays free (ExecutionFollowUpTests.cs:223-229). Low (new, L-A): the no-config assertion only kills a mutant that locks unrelated accounts; it cannot distinguish "nothing resolved" from the catch-and-clear path. Accepted, test is real.
  * L-4: hosted runtime not yet recorded; local runtime above. Still open, recorded in D-312.
* **Blocker or High findings open:** none
* **NOT VERIFIED:** hosted postgres-integration result and hosted runtime of the extended class (job still in progress at review time); full 2159 registry run not repeated locally (only production change unchanged since review 1).
* **Verdict:** approve

* **Resolution (lead):** the one new Low (the no-config assertion only catches locks on unrelated accounts) and L-4 (hosted runtime to be recorded from the postgres-integration run) are accepted as recorded follow-ups; no Critical/High/Medium open.
