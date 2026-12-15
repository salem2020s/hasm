# Validation addendum after management's resume ruling (2026-12-15)

Every row below is output I saw; nothing else is claimed. LOCAL EVIDENCE only.

| step | command | result |
|---|---|---|
| 1 | unit `--filter FullyQualifiedName~Lw21` (D-637 correction) | Passed 11/11 |
| 2 | Api `--filter FullyQualifiedName~Lw21` | Passed 3/3 |
| 3 | PG `--class AllocationWriteSeamTests --expect AllocationWriteSeamTests=1` | PASS 1/1, 0 skipped (first run failed on a wrong assertion: the shared mapper's 403 body is generic `forbidden`; assertion corrected, not the code) |
| 4 | unit `--filter FullyQualifiedName~Lw28` (cost-of-sales derivation) | Passed 5/5 |
| 5 | PG `--class CashPostingD214QaTests --expect CashPostingD214QaTests=2` (D-214 CashPosting gate opened by the supported helper, loopback 5433) | PASS 2/2, 0 skipped (two earlier runs failed on my wrong expectations: the balance moves only when the journal entry posts; a same-approver replay is idempotent; both fixed in the test) |
| 6 | unit `--filter FullyQualifiedName~RealizedFxSettlementPlannerTests` | Passed 6/6 |
| 7 | `npm --prefix src/frontend run build` (tsc and vite build) | succeeded, built in 736 ms; chunk-size warning only |

Not run: Playwright, geometry, screenshots, `scripts/linux/tests/test-linux-package.sh` (bash refused; owner /run requested), Windows, hosted CI. D-214 results are not evidence that any gate may be opened outside a disposable cluster.
