# LW-BATCH1 METRICS

Figures are those observed in this worker's runs; "not run" means not run. Counts of commits are from `git log` of branch `local/LW-BATCH1`.

| milestone | status | new production files | new test classes (tests) | validation observed |
|---|---|---|---|---|
| LW-M15 | delivered, validated | 0 (documentation set + 4 conformance test classes) | 4 Api/unit conformance classes | solution build clean; full unit 5933/5933, Api 449/449; ReferenceConformance 5/5 (re-run after ROUTE-INDEX added) |
| LW-M16 | blocked-partial (audit only) | 0 | 0 | not applicable |
| LW-M17 | delivered, partial by N-2/N-4/N-5 | 4 (open-items documents, export service, endpoint, negative-obligation alert source) | 2 (9 tests) | full unit 5942, Api 449 |
| LW-M18 | partial (M-A enumeration, M-C drills); M-B blocked N-7 | 0 | 2 (10 tests) | full unit 5952/5952 |
| LW-M19 | delivered, inert; partial by N-8, N-10 | 6 (2 readers, runner, endpoint, rate confirmation, reservations) | 3 unit classes (18 tests) + 2 PG classes (5 facts) | full unit 5970/5970, Api 449/449; PG fixed entry: ControlConfigurationReaderTests 3/3, MigrationReferenceDataReaderTests 2/2 (executed==expected, 0 skipped) |
| LW-M20 | M-A, M-B, M-C delivered as evidence/procedure; M-D..G blocked N-9 | 0 | 1 unit class (8 tests) | RestoreDrillProcedurePinTests 8/8; CompanyRestoreIsolationTests 2/2, PhysicalNamingAcceptanceTests 3/3 (local PG gate, subset) |
| LW-M18 M-B | delivered as evidence (2026-12-15) | 0 | 1 unit class (2 tests) | InvariantMatrixConformanceTests 2/2 |
| LW-M16 (refreshed base) | 11 of 12 screens built (N-18 movement report blocked) | 11 pages + kit + 9 message catalogs (frontend) | 7 vitest files (50 tests in Lw16) | targeted vitest incl. Lw26/Lw27 71/71; typecheck clean; whole web suite 2975 passed, 4 failed (Cloud registration x3, timing x1) |
| LW-M20 M-E/M-F | delivered as files + pin tests | 12 deploy/script files | 1 unit class (23 tests) | 23/23; shell test NOT RUN |
| LW-M21 | partial: M-D inert seam, M-B check, M-C PG 13/13; M-A blocked | 2 (service seam, endpoints) | 1 unit (9) + 1 Api (3) + 1 PG class (1 fact) | 9/9, 3/3, AllocationWriteSeamTests 1/1; Lw14 classes 13/13 |
| LW-M23 M-C | inert cheque seam | 1 | 1 unit (4) + 1 PG class (1 fact) | 4/4; ChequeWriteSeamTests 1/1 |
| Final backend | | | | unit 6135/6135, Api 458/458 (0 skipped) |
| LW-M22, M23, M24 | NOT STARTED (N-15 schema absent for M22; M23/M24 deferred) | 0 | 0 | - |
| LW-M25 | partial: M-A scheduler + lease | 1 | 1 unit class (9) | 9/9 |
| LW-M26 | partial: allocation panel | 1 page | 4 vitest | part of 71/71; remainder N-20 |
| LW-M27 | partial: cheque-due alert view | 1 page | 6 vitest | part of 71/71; shell N-19 |
| LW-M28, M29 | BLOCKED N-21 (gates/evidence/instruction absent) | 0 | 0 | - |
| Backend whole projects (refreshed base, before M21/M25 code) | | | | unit 6113/6113, Api 455/455 |

## Reconciliation of 2026-12-15 (after the resume rulings; HEAD d7797bc9c)
Supersedes the rows above where they conflict (the rows above say M22/M23/M28 NOT STARTED or BLOCKED; those were stale).

| milestone | actual state | commits | observed validation |
|---|---|---|---|
| LW-M15 | reference set plus R-1 index, R-2 glossary, R-3 request fields 39 of 39 | 08f9ffa38..d7797bc9c | ReferenceConformance 12/12 |
| LW-M16 | 12 of 12 report screens (movement added) | 7f97d5f4a | PG DocumentMovementEndpointTests 7/7 plus the Lw16 vitest files |
| LW-M21 | M-D seam, D-637 correction, T-QA-001 open-gate scenario; M-A blocked | c776fc9aa, 0938a5188 | unit Lw21 11/11, AllocationWriteSeamTests 1/1, AllocationOpenGateTests 1/1 |
| LW-M22 | M-D sales return eligibility, M-F tracked return rule (pure, inert); M-A and M-B blocked | 4512e11c3, 74ccb2f62 | unit 6/6 and 5/5 |
| LW-M23 | M-C cheque seam, M-D posting coordinator, M-E FX planner; M-B and M-F blocked | 6dbea6424, 99fe18ce9, bddea6b01 | unit 4, 6, 6 |
| LW-M24 | blocked (schema/SQL) | none | none |
| LW-M25 | M-A only; M-B..D blocked | 664bfe0a4 | 9/9 |
| LW-M26 | allocation panel, print template library, standard templates, recurring run ledger, report designs list, bank workbench (read-only) | efa7e8da0, 7899cd7ea, aa7d849ee, 9b54d590a, a81229611, 11e4ef344 | Lw16+Lw26+Lw27+guards 93/93 (17 files), typecheck clean |
| LW-M27 | cheque-due alert view; shell remainder blocked | 90a11b2ab | part of the 93/93 |
| LW-M28 | M-A cost-of-sales derivation, M-B D-214 scenarios (LOCAL EVIDENCE, not delivery) | 168562b5f, 34c55cdd0, 7f70478d3 | unit Lw28 5/5, CashPostingD214QaTests 4/4 |
| LW-M29 | not started: needs a named lead instruction | none | none |

Not re-run in this reconciliation: whole backend unit/Api suites (last seen unit 6135/6135, Api 458/458 before the later commits), whole frontend suite, Playwright (geometry 23 pass, 1 fail, DF-04, Cloud).

PostgreSQL classes added by this batch are not in the expected-count registry (Local may not edit it): requests in `lw-m19/PG-REGISTRY-REQUEST.md`.
Not run by Local: Playwright, Tauri, Windows, Linux, hosted CI, `cloud-validate.sh`.
