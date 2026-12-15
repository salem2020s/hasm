# LW-BATCH1 V2 handover (facts for ChatGPT-managed V3 planning)

Branch `local/LW-BATCH1`, base a7bcfa4ec3ca28f7569642cd5630ee0af75661b5, handover commit base d7797bc9c5c1439e3ccfd548ccee9b424043de45 (the commit holding this file follows it). Nothing pushed or merged. This file states facts only; it contains no V3 design and no recommendation. All test results are LOCAL EVIDENCE seen in this worker's own runs.

## 1. Delivered (commit, validation seen)
| milestone | item | commit(s) | result seen |
|---|---|---|---|
| LW-M15 | permission, error-code, CLI, route reference; ROUTE-INDEX (R-1); glossary (R-2, no human Arabic sign-off); request fields for all 39 group files (R-3) | many; R-3 08f9ffa38..d7797bc9c | ReferenceConformance 12/12 |
| LW-M16 | 12 of 12 report screens incl. document movement | 312388900 .. 7f97d5f4a | PG DocumentMovementEndpointTests 7/7; Lw16 vitest within 93/93 |
| LW-M17 | open-items export, negative-stock alert source (inert) | eb928238e, 9bf8a4812 | unit tests passed at that time |
| LW-M18 | M-A enumeration, M-B invariants matrix, M-C drills | 2db3b7b84, 7eae09c22, 5788e48f2 | InvariantMatrixConformanceTests 2/2 |
| LW-M19 | readers, fail-closed runner, closing-rate source, reservations model (inert) | 0e951e9c3, de67c13c3, b3cdc3854, 05192cb54 | PG ControlConfigurationReaderTests 3/3, MigrationReferenceDataReaderTests 2/2 |
| LW-M20 | M-A, M-B, M-C evidence; M-E/F Linux deploy files | bddc7dc68, 4102b1465 | pin tests 23/23, owner-run package test 27/27 (not a real Linux host) |
| LW-M21 | inert allocation write seam, D-637 correction, open-gate scenario | 923fc61d9, c776fc9aa, 0938a5188 | unit Lw21 11/11, Api Lw21 3/3, PG AllocationWriteSeamTests 1/1, AllocationOpenGateTests 1/1 |
| LW-M22 | sales return eligibility, tracked return rule (pure, inert) | 4512e11c3, 74ccb2f62 | unit 6/6, 5/5 |
| LW-M23 | cheque seam, allocation posting coordinator, realized FX planner (inert) | 6dbea6424, 99fe18ce9, bddea6b01 | unit 4, 6/6, 6/6; PG ChequeWriteSeamTests 1/1 |
| LW-M25 | scheduler sweep with in-memory lease | 664bfe0a4 | unit 9/9 |
| LW-M26 | read-only screens: allocation panel, print library, standard templates, recurring run ledger, report designs list, bank workbench | efa7e8da0, 7899cd7ea, aa7d849ee, 9b54d590a, a81229611, 11e4ef344 | Lw16+Lw26+Lw27+guards 93/93 in 17 files; typecheck clean; build succeeded once |
| LW-M27 | cheque-due alert view | 90a11b2ab | within 93/93 |
| LW-M28 | cost-of-sales derivation; D-214 test-composition scenarios (LOCAL EVIDENCE, not delivery) | 168562b5f, 34c55cdd0, 7f70478d3 | unit Lw28 5/5; PG CashPostingD214QaTests 4/4 |

## 2. Blocked or not delivered
See `CLOUD-DEPENDENCIES-CONSOLIDATED.md` section G for the exact missing artifact per milestone. Summary: M22 M-A/M-B (table 0077, T-TAX-001); M23 M-B/M-F (link storage, Q-ACC-010/011 review); M24 (schema and SQL authorization); M25 M-B..D (0078/0079, V-37/D-646, T-RPT-005); M26/M27 shell integration and write routes (Cloud files, print permission codes, design store); M28/M29 delivery (reviews, owner per-gate instruction, T-ACC chain, PA-3 guard; M29 also a named lead instruction). Local did not claim any of these delivered.

## 3. Open defects belonging to Cloud
- N-27: `CommercialPrintSourceTests` 4/5 (test helper `Why` parses a `%PDF` body).
- DF-04: geometry `en 960x600 journal` (23 of 24 pass).
Neither blocks Local.

## 4. Validation not performed
Windows, hosted CI, real Linux host, Playwright beyond the owner-run geometry, screenshots, whole-frontend suite after the LW-M26 screens, whole backend unit and Api suites after the last backend commits (last seen unit 6135/6135, Api 458/458 earlier on the branch), `cloud-validate.sh`. No human Arabic sign-off (Q-UI-001/002 OPEN).

## 5. Safeguards followed
No SQL, migration or schema change; no edit outside the write allow-list; no edit of Cloud-owned or protected files; no production gate opened; D-214 helper used only from tests with isolated hosts on loopback 5433 and one named gate per test; D-637 respected (allocate only prepares and requests, approval fail-closed); no journal shape invented; no push.

## 6. Open questions recorded elsewhere (not answered by Local)
PHASE-3.18-OPEN-QUESTIONS 1-5; reservations Q-R1..Q-R9; M2b OQ-1/OQ-2; DP-04 OQ-1 and DP-07 (receivable control mapping); D-109 retention basis; P-20, P-21, P-12, Q-LNX-001/002.

## 7. Where the records are
STATE.md (progress), NEEDS.md (N-1..N-27), VALIDATION.md and VALIDATION-RESUMED-2026-12-15.md (outputs seen), METRICS.md (per-milestone reconciliation), FINAL.md (status NOT COMPLETE for the blocked items), CLOUD-DEPENDENCIES-CONSOLIDATED.md (requests), `lw-m15..lw-m29` request files.
