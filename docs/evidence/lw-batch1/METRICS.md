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

PostgreSQL classes added by this batch are not in the expected-count registry (Local may not edit it): requests in `lw-m19/PG-REGISTRY-REQUEST.md`.
Not run by Local: Playwright, Tauri, Windows, Linux, hosted CI, `cloud-validate.sh`.
