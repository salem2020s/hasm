# CLOUD-NIGHT-FIN PG-REGISTRY-REQUEST (DP-02 bookkeeping; the lead runs `scripts/test-pg/cloud-validate.sh`; the author did NOT run PostgreSQL)

New class to register in the expected-count registry of `.github/workflows/backend.yml` (no existing count changes; not edited by this branch):

| Class | File | Expected (facts) | Skips allowed |
|---|---|---|---|
| FinanceWiringEndpointTests | tests/integration/Hasm.Database.IntegrationTests/CloudNightFin/FinanceWiringEndpointTests.cs | 3 | 0 |

Existing finance classes to run in the same validation (counts as in the registry today, verified by source count of `[PostgresFact]`; FIN-12 changed an assertion inside ReconciliationReportEndpointTests, no count change):
AllocationRecordTests 11, ChequeRegisterTests 14, ChequeReceivablesReadTests 6, ChequeReportEndpointTests 4, ReceivableCreditLimitEnforcementTests 3, ReceivablesStatementEndpointTests 3, StatementIndependentOracleTests 5,
BankReconciliationEndpointTests 9, ReconciliationSessionManagerIntegrationTests 5, ReconciliationIsolationTests 4, AllocationReadEndpointTests 5, AllocationReadIsolationTests 1, ReconciliationReportEndpointTests 3, ReconciliationReportIsolationTests 1,
AllocationOpenGateTests 1, AllocationWriteSeamTests 1, ChequeWriteSeamTests 1, plus the EndpointReadPermissionMatrixTests class (discovers the new GET `receivables/open-items/export` automatically: 401, 403 and non-member checks).
