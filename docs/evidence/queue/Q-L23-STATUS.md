# Q-L23 STATUS (backend side of the C2 contract requests R-1, R-2, R-3, R-4, R-9)

- Work item: Q-L23 (CLEARANCE-C2 section 13 contract requests)
- Implementation owner: Claude Local (CLI)
- Responsible agent: Local agent B
- Working branch: local/q-l23-c2-backend
- Start commit: see `git log` first commit of the branch (integration head at claim time)
- Status: ACTIVE
- Rules: no migration, no schema change, no new permission code; amounts exact decimals from persisted data only

## Expected PG counts (written BEFORE the runs)
- New class `ReconciliationC2ContractTests` (tests/integration/Hasm.Database.IntegrationTests/): 6 PostgresFact (R4 x2, R1 x2, R9 x1, R2 x1) via `--expect ReconciliationC2ContractTests=6`.
- Existing classes re-run to prove no regression: counts from `local-pg-test.sh --list` (registry): ReconciliationReportEndpointTests, BankReconciliationEndpointTests, ReconciliationSessionManagerIntegrationTests, Lw14RouteHardeningTests, B6DraftMigrationTests (expected = the listed counts, skipped 0).
- Unit (no PG): new `ReconciliationReportMatchLinesTests` 4 facts in Hasm.Infrastructure.Tests.
Regression run expected: BankReconciliationEndpointTests=9 Lw14RouteHardeningTests=1 ReconciliationReportEndpointTests=3 ReconciliationSessionManagerIntegrationTests=5 ReconciliationReportIsolationTests (registry)

## RESULT (Q-L23)
- Implemented R-1, R-2, R-4, R-9 (no migration, no new permission); R-3 documented only (see CLOUD-REQUESTS Q-L23-1..3). The test class was moved out of `Lw14/` because `Lw14ReconciliationScanTests` pins 53 facts in 18 classes of that folder (not weakened).
- PG (LOCAL EVIDENCE) `ReconciliationC2ContractTests` 6/6 passed, skipped 0 (expected 6 written first). Regression run: BankReconciliationEndpointTests 9, Lw14RouteHardeningTests 1, ReconciliationReportEndpointTests 3, ReconciliationSessionManagerIntegrationTests 5: 18/18 passed.
- Mutation check: removing the bank-account filter of the import lookup and of the open-session lookup made R4 and R1 tests fail (2 failed, 4 passed). Mutation of the voided filter in `ListMatchLinesAsync` SURVIVED by design: details are looked up by match id from the already-filtered match list, so it is not observable; the voided exclusion is asserted via `matches[]`.
- Unit: `ReconciliationReportMatchLinesTests` 4 facts.
- Full Hasm.Infrastructure.Tests: 8339 passed, 2 failed (PhysicalEventSchemaDerivationTests = known pre-existing Q-L21; Lw14ReconciliationScanTests = caused by my new class in Lw14/, fixed by the move, re-run after the move: Lw14ReconciliationScanTests + new unit facts 9/9 passed). Full Hasm.Api.Tests 494/494 passed. Moved PG class re-run 6/6 passed. NOT RUN: hosted CI; Opus accounting review; optional adaptation of Q-L19 lw/** types (not done).
