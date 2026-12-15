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

| 8 | PG (registry-expected, executed == expected, 0 skipped): DocumentFlowEndpointTests 2/2, ReconciliationReportEndpointTests 3/3, DocumentMovementEndpointTests 7/7, Lw14RouteHardeningTests 1/1, DailyTransactionIsolationTests 2/2, DocumentMovementIsolationTests 2/2, AllocationReadEndpointTests 5/5, PrintSourcesEndpointTests 6/6 | PASS each |
| 9 | PG `CommercialPrintSourceTests` (expected 5) | FAIL 4/5: `Only_approved_documents_print_over_http_and_a_branch_the_user_cannot_view_answers_not_found` throws JsonReaderException `'%' is an invalid start of a value` at Lw14/CommercialPrintSourceTests.cs:173. Cause: `Assert.True(ok.Status == OK, Why("...", ok))` builds its message eagerly and `Why` reads `r.Error`, which JSON-parses a successful PDF body (`%PDF`). A defect of the test helper, not of the product; the file is Cloud's (Lw14 is outside Local's write paths): see NEEDS N-27 |

| 10 | owner-run `bash scripts/linux/tests/test-linux-package.sh` (output supplied by the owner via /run, not run by Local) | exit 0, passed=27 failed=0 (syntax, unit hardening, loopback bind, no secrets, builder/installer/check-postgres refusals). Not a real Linux host validation (P-11) |

| 11 | owner-run `npm --prefix src/frontend run test:geometry` | exit 1, 24 of 24 failed, none reached a page: `browserType.launch: Executable doesn't exist at /home/salem/.cache/ms-playwright/chromium-1194/chrome-linux/chrome` (Playwright Chromium not installed; the dev web server built). Environmental BLOCKER, no geometry result exists (needs `npx playwright install`, a network download: owner action) |

| 12 | owner-run `npm --prefix src/frontend run test:geometry` after Chromium was installed | exit 1: 23 passed, 1 failed (1.9 min). Failure: `geometry en 960x600 journal`, DF-04 `jrnLinesAboveBar` expected 1, received 0 in the `calc` and `combined` states (`e2e-geometry/geometry.spec.ts:45`). The suite covers only journal, accounts, commercial and settings; no Local page (Lw16/Lw26/Lw27) is in it, and Local touched no journal page, so the failure is not attributable to Local code. Whether it also fails on the base a7bcfa4e was NOT checked (no way to run it here): Cloud to triage as a journal layout item |

| 13 | PG `--class CashPostingD214QaTests` (LW-M28 M-B, commit 7f70478d3) | PASS 4/4, 0 skipped (LOCAL EVIDENCE under the D-214 test composition; no production gate opened) |
| 14 | PG `--class AllocationOpenGateTests` (LW-M21 T-QA-001, commit 0938a5188) | PASS 1/1, 0 skipped (test-only gate and authority) |
| 15 | vitest, new LW-M26 screens (print library 3, recurring runs 3, report designs 4, bank workbench 4, standard templates 4) | all passed in the files' own runs; combined run of `pages/Lw16`, `Lw26`, `Lw27` plus `contentLanguageGuard` and `messagesUnique`: 93/93 in 17 files after the standard-templates commit; `npm --prefix src/frontend run typecheck` clean |
| 16 | unit `--filter ReferenceConformance` after each R-3 group commit, last after attachments (commit d7797bc9c) | Passed 12/12 |

R-3 (request-field sections) is documentation only: 39 of 39 group files are done; unread rules are marked NOT re-verified in the files.

Not run (superseded for the Linux shell test by row 10): Playwright, geometry, screenshots, `scripts/linux/tests/test-linux-package.sh` (bash refused; owner /run requested), Windows, hosted CI. D-214 results are not evidence that any gate may be opened outside a disposable cluster.
