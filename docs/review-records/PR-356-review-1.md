# Independent review record

* **Pull request:** #356
* **Head SHA reviewed (full 40 characters):** 8fb02d556a99fb31b36eeaf851e6a9695bf7f6ba
* **Reviewer context:** separate agent (Claude, Anthropic Opus model family, model id claude-opus-5-5), own detached worktree, not the author's context. Prompt: independent adversarial review (inventory accounting reports, authorization/isolation) of the FULL diff `git diff origin/main...origin/feature/phase-3-8e-movement-report` (merge base 53796ae6), read-only, PostgreSQL only on the isolated 5433 cluster.
* **Scope read:** full diff (9 files: backend.yml registry, DECISIONS.md D-319, StockBalanceEndpoints.cs, StockBalance.cs, StockBalances.tsx, messages.stockbal.ts, stockBalances.test.tsx, api-client index.ts, StockMovementReportTests.cs); context: REPORTING-REQUIREMENTS.md RR-1 (lines 22, 44, 61) and section 5, existing BalancesAsync/LedgerAsync/VisibleAsync, cost-entry DDL (migration 0014: direction IN (1,-1), quantity > 0, amount >= 0; indexes), errorText, Shell remount on shellEpoch, X8 rows of INTEGRATION-STATUS.md (X8 concerns Trial transaction counting, not reports).
* **Checks run (commands and results):**
  * `scripts/test-pg/run-isolated.sh <wt> --build --filter StockMovementReport|ZzReviewMovement` (isolated 5433 namespace cluster): 5/5 passed (author's 4 + my uncommitted adversarial test: receipt, warehouse transfer W1->W2, issue and its reversal; W1 opening 10/100, in 2/20 (reversal), out 6/60, closing 6/60; W2 in 4/40; totals in = out = 6; each row equals the item ledger of the same range; W1-only user sees 1 row and asking for W2 returns 0 rows, 0 groups, 0 totals). Test file removed afterwards.
  * Three own mutations, author's 4 tests: M1 drop `warehouse = ANY(@vis)` -> killed (2 tests); M2 opening filter `< @from` -> `<= @from` -> killed; M3 grand-total query without the non-zero filter -> killed.
  * Merge simulation `git merge-tree HEAD origin/main` (bc6c359e): no conflict; merged backend.yml carries main's GITHUB_TOKEN step-scoping plus registry 2186. Main is still at 2182 (PR 353 not merged); whichever of #353/#356 merges second must re-count.
  * Hosted check-runs of the head (REST): backend-build-test, ci-guard, dependency-scan, desktop-build, docs-traceability, frontend-build-test, guard-selftest, picomatch-policy-validation, secret-scan success; pg-shard 1-4, e2e-smoke, e2e-fullstack, picomatch-artifact-inspection in progress at review time.
* **Findings:** one Medium (M-1, documentation) and five Lows, listed below.
  * **M-1 (Medium, traceability/scope)** `docs/DECISIONS.md` D-319: RR-1 (REPORTING-REQUIREMENTS.md lines 44 and 61) also requires subtotals by item and by warehouse, selection of several warehouses, the item-group filter (API only, not in the UI), and a detailed view with movement type and source document; D-319 lists only export, RR-2 and RR-10 as not in this slice. Fix: record these as remaining 3.8E work (or implement), so the slice is not read as complete RR-1.
  * **L-1 (Low)** `StockBalance.cs` MovementAsync: count/totals, groups and rows are three autocommit READ COMMITTED statements; a concurrent posting between them can make the grand total disagree with the rows in one response. Same pattern as the existing BalancesAsync. Follow-up: one READ ONLY REPEATABLE READ transaction.
  * **L-2 (Low, performance)** no index on cost entries by effective date or item/warehouse (only (position, seq), operation, reverses); each run scans the ledger three times. EXPLAIN not executed. Follow-up when volumes grow (CTE once, or index).
  * **L-3 (Low, UI)** `StockBalances.tsx` runMovement: Previous/Next re-run with the CURRENT (possibly edited) filters rather than those of the displayed report, and late responses are not sequence-guarded. Sign-out/company switch are safe (Shell remounts on shellEpoch).
  * **L-4 (Low)** reversals are shown gross (a reversed issue appears as both out and in) and transfers count in and out at company level; consistent with the item ledger and D-319 "by entry direction", but not stated in the screen hint. Future 3.8D replay entries (execution disabled) will need the same decision.
  * **L-5 (Low)** `invalid_range` is checked before authorization (400 instead of 403 for a caller without stockbalance.view); reveals nothing.
* **Blocker or High findings open:** none
* **NOT VERIFIED:** EXPLAIN of the main query; full PostgreSQL suite and registry check (subset run only); hosted pg-shard/e2e results (in progress); manual RTL visual review.
* **Verdict:** request changes

Approve once M-1 is recorded in D-319 (documentation only).

## Resolution (author, validated against reviewed head 8fb02d556a99fb31b36eeaf851e6a9695bf7f6ba)

* **M-1 fixed (documentation):** D-319 now says RR-1 is PARTIAL and lists ALL remaining 3.8E work: several-warehouse selection, the item-group filter in the UI, item and warehouse subtotals, the detailed view with movement type and source document inside the report, and export (plus RR-2 and RR-10 as before). Decided by effort: each needs API or UI design beyond a cheap change, so none was added to this slice.
* **L-3 fixed:** Previous and Next use the filters of the report on screen (a ref set only by "Show report"); a request ticket drops any response that is not the latest. New component test (paging with edited-but-unapplied filters, and a slower older response arriving after a newer run); mutation-checked: removing the ticket increment and using the live form filters each make it fail.
* **L-4 fixed:** the screen hint (AR and EN) and D-319 state that reversals and transfers are counted gross by direction exactly like the item ledger; the future 3.8D replay entries need the same decision.
* **L-1, L-2, L-5 recorded as follow-ups in D-319.** EXPLAIN was run once on the isolated 5433 test database (one costing row): Seq Scan on the costing entries, Sort, GroupAggregate, cost 14.82..14.86; it says nothing about volume, so the index decision waits for realistic data.
* Frontend after the fix: typecheck, web tests, production build and mock Playwright re-run (see the PR report).
