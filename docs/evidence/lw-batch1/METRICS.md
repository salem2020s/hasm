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
| LW-M21..M25 | blocked N-11 | 0 | 0 | - |
| LW-M26, M27 | blocked N-12 | 0 | 0 | - |
| LW-M28, M29 | blocked N-13 | 0 | 0 | - |

PostgreSQL classes added by this batch are not in the expected-count registry (Local may not edit it): requests in `lw-m19/PG-REGISTRY-REQUEST.md`.
Not run by Local: Playwright, Tauri, Windows, Linux, hosted CI, `cloud-validate.sh`.
