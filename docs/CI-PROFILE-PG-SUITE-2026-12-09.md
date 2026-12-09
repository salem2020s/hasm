# PostgreSQL integration suite profile (backlog D-4, 2026-12-09)

Scope: measurement only. No test, workflow, path filter, registry or expected count was changed. Source: `docs/CI-BASELINE.md` section 2 (the suite is about 25 of the 27 minutes of a Backend PR run).

## 1. Evidence

- Command: `scripts/test-pg/run-isolated.sh <worktree> --build` on `origin/main` `cf8e93ca` (isolated cluster 127.0.0.1:5433 inside a private network namespace; never 5432). Result: 2809/2809 passed, per-class registry check "found 2753; expected 2753", exit 0. The gap of 56 is exactly the 56 `SafetyGateTests` results (pure logic, no database), which `tools/verify/pg-trx-check.js` ignores; theory rows count individually in both numbers.
- Machine: 4 cores, load average 8 to 11 during the run because other agent workers ran their own isolated suites at the same time. The absolute figures are therefore about 3.5 times slower than a quiet CI runner; the dotnet-reported wall run was 5267 s here against about 25 min on GitHub. Use the ratios, not the seconds.
- Report: per-test durations from `pg-integration.trx`, grouped by class (test name minus last segment). Sum of test durations 19046 s over 2809 tests and 475 classes; wall 5263 s (first test start to last test end in the .trx, 4 s less than the dotnet-reported 5267 s because of start-up and teardown; xunit runs classes in parallel; about 3.6 effective workers on 4 cores).
- Distribution of one test: median 5.05 s, p90 12.10 s, p99 23.88 s. The suite is wide, not deep: only 3 classes exceed 30 tests, and the top 30 classes are 31.3 percent of the total.

## 2. Top 30 classes by summed test duration

Columns: rank, class, tests, sum s, mean s, slowest test s, class wall span s, cumulative share.

| # | Class | Tests | Sum s | Mean s | Max s | Span s | Cum. |
|---|---|---|---|---|---|---|---|
| 1 | ApiInputHardeningTests | 3 | 756.3 | 252.08 | 486.9 | 758 | 4.0% |
| 2 | ExecutionInvariantPropertyTests | 1 | 633.2 | 633.24 | 633.2 | 634 | 7.3% |
| 3 | ExecutionInvariantPropertyExtendedTests | 1 | 408.6 | 408.63 | 408.6 | 409 | 9.4% |
| 4 | CommercialReconciliationFollowUpTests | 3 | 327.1 | 109.02 | 302.0 | 328 | 11.2% |
| 5 | CommercialReconciliationEffectTests | 18 | 281.8 | 15.66 | 31.1 | 284 | 12.6% |
| 6 | CostFlowSnapshotTests | 49 | 244.0 | 4.98 | 7.7 | 249 | 13.9% |
| 7 | StockPeriodGuardTests | 21 | 229.6 | 10.93 | 14.5 | 231 | 15.1% |
| 8 | AuthApiTests | 28 | 205.6 | 7.34 | 12.3 | 207 | 16.2% |
| 9 | PlanExecutionEpochTests | 28 | 196.2 | 7.01 | 11.5 | 199 | 17.2% |
| 10 | CostSourceEvidenceTests | 40 | 193.0 | 4.83 | 7.9 | 196 | 18.2% |
| 11 | CashAccountTests | 11 | 169.7 | 15.43 | 20.0 | 173 | 19.1% |
| 12 | AccessApiTests | 18 | 160.8 | 8.93 | 12.0 | 162 | 20.0% |
| 13 | NegativeStockTests | 16 | 148.4 | 9.28 | 17.4 | 150 | 20.8% |
| 14 | InventoryCostingTests | 28 | 140.4 | 5.01 | 16.0 | 144 | 21.5% |
| 15 | CommercialRevenueEffectTests | 17 | 136.7 | 8.04 | 10.9 | 138 | 22.2% |
| 16 | TrackedIssueTransferTests | 16 | 135.2 | 8.45 | 11.9 | 137 | 22.9% |
| 17 | AttachmentApiTests | 9 | 133.4 | 14.82 | 19.0 | 134 | 23.6% |
| 18 | CompanyConfigurationApiTests | 11 | 131.6 | 11.96 | 15.6 | 133 | 24.3% |
| 19 | StockTrackingApiTests | 6 | 125.2 | 20.87 | 24.8 | 129 | 25.0% |
| 20 | ExecutionIntegritySchemaTests | 17 | 120.0 | 7.06 | 9.3 | 122 | 25.6% |
| 21 | CashAccountSensitiveTests | 9 | 117.5 | 13.05 | 14.7 | 118 | 26.2% |
| 22 | CommercialInboundTests | 15 | 116.2 | 7.75 | 12.9 | 118 | 26.8% |
| 23 | ClassificationEvidenceTests | 17 | 111.1 | 6.54 | 11.5 | 113 | 27.4% |
| 24 | TrackedReceiptTests | 20 | 110.7 | 5.53 | 13.6 | 112 | 28.0% |
| 25 | FiscalApiTests | 6 | 109.2 | 18.21 | 23.7 | 110 | 28.6% |
| 26 | CommercialDirectOutboundAtomicityTests | 15 | 108.7 | 7.24 | 8.4 | 110 | 29.1% |
| 27 | CashVoucherValidationTests | 7 | 106.4 | 15.20 | 18.0 | 107 | 29.7% |
| 28 | EndpointPermissionMatrixTests | 5 | 102.5 | 20.49 | 32.4 | 103 | 30.2% |
| 29 | CommercialPolicyTests | 13 | 102.4 | 7.88 | 19.8 | 104 | 30.8% |
| 30 | CompensationPlanApprovalTests | 9 | 101.9 | 11.32 | 14.1 | 103 | 31.3% |

## 3. Fixture and database-creation cost

- Every test class derives from `PostgresTestBase` (`PostgresFactAttribute.cs`), which only allocates a database name per test (xunit creates one instance per test) and drops it on dispose. Provisioning happens only in classes derived from `CompanyRuntimeTestBase` / `IdentityTestBase` (through `ConfigurationTestBase.Prepare` / `StartCompanies`), which run `SystemDatabaseInitializer.InitializeAsync` (all system migrations) plus a company provision (all company migrations, currently 63), then role, fiscal year, units, items and so on in `StockTestBase.Prepare` / `CostingTestBase.PrepareCosting`. Classes that do not provision (for example bare provisioning, preflight or pure-database tests) cost about 0.4 s per test. On dispose every database is dropped through the product helper.
- Measured on the same loaded machine (separate run of `CompanyProvisioningTests` and `StockDocumentCostFlowSnapshotTests`, 24 tests, 44 s): a bare provisioning test, one system database plus one company, takes 0.4 to 1.7 s; a test that only calls `Prepare()` then a few assertions takes 4.4 to 6.4 s. So the fixed cost (system init, company migrations, seed) is about 4 s of the 5 s median test, roughly 80 percent of the suite time. The classes in the table above are mostly "many tests times one full Prepare", for example CostFlowSnapshotTests 49 x 5.0 s and CostSourceEvidenceTests 40 x 4.8 s.
- Outliers that are NOT fixture cost: ApiInputHardeningTests (3 tests, 487 s slowest), ExecutionInvariantPropertyTests (1 test, 633 s) and ExecutionInvariantPropertyExtendedTests (1 test, 409 s), CommercialReconciliationFollowUpTests (3 tests, 302 s slowest). These are property or sweep tests and together are about 11 percent (2125 of 19046 s) of the whole sum; each is a single serial test that bounds the wall time from below (the longest, 633 s here, runs while three workers drain the rest), so the tail of the run is partly one worker alone.

## 4. Conclusion and options (not done in this PR)

No change to the test code was made: no clear and safe win exists inside test code only.

1. Template database: provision the system schema and one blank migrated company once per run and clone it with `CREATE DATABASE ... TEMPLATE`. This would remove most of the 80 percent, but it replaces the product provisioning path in tests with a clone, so what the tests exercise (migration application per test, provisioning markers, role and credential steps) changes, and the cluster's restricted accounts and the migration-loader tests need their own handling. That alters test semantics and the safety chain, so it needs its own reviewed design; recommended as a follow-up (estimate: the largest single reduction available, up to about 60 to 70 percent of suite time, NOT VERIFIED).
2. Shared per-class fixture (IClassFixture) for the read-only classes (the Prepare state is not mutated by the test): safe per class but needs a per-class audit of which tests mutate; each converted class changes isolation guarantees. Worth doing for the largest read-only classes only after (1) is decided.
3. Tail: split the three single-test sweeps (633 s, 409 s, 487 s here) into several tests or start them first so they overlap the bulk; this changes test structure and per-class registry counts, so it is a registry (protected) change and needs the owner instruction.
4. xunit parallelism is the default (collection per class); the runner has 4 cores, so more workers do not help on 4 cores; a larger runner is a CI change (protected).

## 5. Reproduce

`scripts/test-pg/run-isolated.sh <worktree> --build` and then group the `pg-integration.trx` results per class (the script that produced the table is a 20-line reduction over `testName`, `duration`, `startTime`, `endTime`); `scripts/ops/test-summary.js` gives only pass/fail totals, not per-class durations.
