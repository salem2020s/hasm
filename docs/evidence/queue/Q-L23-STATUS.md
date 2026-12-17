# Q-L23 STATUS (backend side of the C2 contract requests R-1, R-2, R-3, R-4, R-9)

- Work item: Q-L23 (CLEARANCE-C2 section 13 contract requests)
- Implementation owner: Claude Local (CLI)
- Responsible agent: Local agent B
- Working branch: local/q-l23-c2-backend
- Start commit: see `git log` first commit of the branch (integration head at claim time)
- Status: ACTIVE
- Rules: no migration, no schema change, no new permission code; amounts exact decimals from persisted data only

## Expected PG counts (written BEFORE the runs)
- New class `ReconciliationC2ContractTests` (tests/integration/Hasm.Database.IntegrationTests/Lw14/): 6 PostgresFact (R4 x2, R1 x2, R9 x1, R2 x1) via `--expect ReconciliationC2ContractTests=6`.
- Existing classes re-run to prove no regression: counts from `local-pg-test.sh --list` (registry): ReconciliationReportEndpointTests, BankReconciliationEndpointTests, ReconciliationSessionManagerIntegrationTests, Lw14RouteHardeningTests, B6DraftMigrationTests (expected = the listed counts, skipped 0).
- Unit (no PG): new `ReconciliationReportMatchLinesTests` 4 facts in Hasm.Infrastructure.Tests.
