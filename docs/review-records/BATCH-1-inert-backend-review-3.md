# Independent review record

* **Pull request:** none yet (final internal pre-PR review of branch `batch/inert-backend-1` for the consolidated batch PR, `docs/SESSION-ROTATION.md` section 18 item 2(d)); delta confirmation after `BATCH-1-inert-backend-review-2.md` (head fdfa4fa0), which holds the full-diff review this record adds to.
* **Head SHA reviewed (full 40 characters):** 8c54385168c52d80b7c1c3ef11798069156dd6d4
* **Reviewer context:** separate subagent session (Claude, Opus model family, `claude-opus-5-5`), NOT the author's context; same reviewer as the earlier records. Brief from the lead (session 6c46f296-130f-5b7e-a928-4b3438fff4f3): "batch head is now 8c543851; verify everything yourself; rerun the M-1r mutation (it must now FAIL a test), check that the L-8/L-9 tests are non-vacuous, recompute the registry header by script plus ci-guard, run the touched PG classes on 5433 and the build/unit tests, check that main has not moved past fc8d3c85, update the record bound to 8c543851, say whether the batch may be submitted as the consolidated PR". Fresh detached worktree `/home/user/rv-final` at origin/batch/inert-backend-1.
* **Scope read:** origin/main is still fc8d3c85 and an ancestor of 8c543851, so the merge base and the full diff `origin/main...8c543851` are the ones reviewed in full in record 2, plus one commit (8c543851, 4 files, +47/-3) that I read line by line. The four files are the `backend.yml` registry (TaxReportTests 2->3, DimensionSummaryTests 2->3, header 3013->3015), `INTEGRATION-STATUS.md` (OWNER-2026-12-10-CHECKPOINTING row now quotes the owner's words), `TaxReportTests.cs` (+1 test) and `DimensionSummaryTests.cs` (+1 test). No production source changed in the delta.
* **Checks run (commands and results):** the commands below, each actually executed on 8c543851.
  - `git merge-base --is-ancestor origin/main HEAD`: true; origin/main = fc8d3c85f7a031cd77ed38b543ed030eb39dcfd1.
  - `dotnet build src/backend/Hasm.slnx`: build succeeded, 0 errors.
  - `dotnet test tests/unit/Hasm.Infrastructure.Tests` with the same touched-area filter as record 2: 218/218 passed.
  - `scripts/test-pg/run-oneshot.sh --force-shared --build --filter` (DimensionSummaryTests, TaxReportTests, RecoveryRecheck*, UpdateLiveFactsReaderTests, StockMovementReport*, ExchangeRate*, CogsReclassPostGuardConcurrencyTests) on a disposable 127.0.0.1:5433 cluster: 48/48 passed (46 before plus the 2 new tests). Exit 4 means a subset passed.
  - M-1r mutation (in my worktree, reverted with `git checkout`, the worktree is clean): `d.BranchId = ANY(@pbranches)` changed to `cardinality(@pbranches) > 0` in `TaxReport.cs`. TaxReportTests then gave 1 FAILED of 3 (`Purchasing_view_on_one_branch_only_limits_purchase_documents_to_that_branch_while_sales_stay_company_wide`), so the mutation is KILLED.
  - L-9 mutation (reverted): I removed the `ccs is not null && allowed is { Count: 0 }` refusal in `LedgerReportService.cs` line 437. DimensionSummaryTests then gave 1 FAILED of 3 (`Partial_scope_is_detected_and_the_branch_summary_is_refused_to_cost_centre_only_viewers`), so the mutation is KILLED.
  - Registry recomputed by a script that sums every `"Class": n` of the EXPECTED block in `backend.yml`: 3015, equal to the header. The test files have 3 PostgresFact each in TaxReportTests and DimensionSummaryTests, which matches the raised counts.
  - `node tools/verify/ci-guard.js --base origin/main`: "5 classes added, 1 counts raised, header 2989->3015, registry total 2989->3015 ... no weakening of verification found".
* **Findings:** none open at Critical, High or Medium. Closure per finding:
  - M-1r (Medium): CLOSED. The new test uses company-wide tax and commercial view plus purchasing view only on branch A, and asserts 3 documents (saleA, saleB, purA) with a net total that excludes purB. The mutation above proves it isolates the purchasing-branch restriction.
  - L-8 (Low): CLOSED. `IsPartialScopeAsync` is now tested against real grants: company-wide gives false, branch-limited and cost-centre-limited give true, and no ledger permission gives false. The four cases are distinct, so the test is non-vacuous (a constant result fails at least two of them).
  - L-9 (Low): CLOSED. The test shows the branch summary is refused for a cost-centre-only viewer and allowed for company-wide and branch viewers, and that the cost-centre summary is still allowed for the cost-centre viewer; the mutation above proves it. The refusal assertion checks only `IsOk == false`, not the status code; acceptable.
  - L-10 (Low, new, record only): no test covers a MIXED viewer (branch and cost-centre grants together), the remaining half of my L-9 suggestion. The code path (`allowed` non-empty) is the one the branch viewer already exercises, so the risk is low.
  - M-2 (protected-file change): the register row now quotes the owner's words ("Record this policy permanently in CLAUDE.md and session handover documentation without interrupting existing productive work.") and limits the authorization to exactly the `CLAUDE.md` pointer bullet and `SESSION-ROTATION.md` section 18 item 3. The text is consistent with that scope. I still cannot verify from the repository that the quote is the owner's own message; that check stays with the lead (see NOT VERIFIED).
  - Every other finding of records 1 and 2 stays CLOSED; the delta does not touch the files they concern.
* **Blocker or High findings open:** none. Approval is for submission as the consolidated PR; the merge gates still need hosted exact-head CI and the lead's confirmation of the owner instruction for the protected files.
* **NOT VERIFIED:** the items below.
  - The full PostgreSQL suite and the `pg-shard` discovery/verify of the registry on this head (subset only).
  - Hosted CI (no PR yet).
  - Frontend build, Playwright and Tauri build (the only frontend change in the batch is message strings).
  - That the quoted owner words of OWNER-2026-12-10-CHECKPOINTING exist in the owner's own session message; required before the protected `CLAUDE.md` part may be self-merged.
  - Behaviour of the recheck under real concurrent approval, posting or period close beyond the single lock-timeout test.
* **Verdict:** approve

## Design fidelity (required for every PR that changes a visible screen, layout, component, token, workspace tool or UI string; otherwise write "no UI effect" and why)
* **References inspected (path or image name; the reviewer opened each personally):** none; the only frontend change in the batch is five AR/EN error-message strings (unchanged since record 1); no screen, layout, component or token changed.
* **Requirement checklist (ID, requirement, measured value vs target, DONE / DEFERRED with tracker row / OPEN):** not applicable.
* **Side-by-side image paths (reference vs production, per screen, locale, viewport, tool state):** not applicable.
* **Measured values (gates G1 to G8 of `docs/DESIGN-FIDELITY-DOD.md`, rechecked by the reviewer):** not applicable.
* **Evidence layers (source / browser mock / real backend / native Windows/Tauri), each stated separately:** source and real PostgreSQL (disposable cluster); no UI layer.
* **Design verdict:** no UI effect beyond error-message strings; functional-only review, no design gate applies.
