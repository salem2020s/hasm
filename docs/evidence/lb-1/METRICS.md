# METRICS (LOCAL EVIDENCE)

| slice | tests | result |
|---|---|---|
| g | UpdateDatabaseStepsTests (3 new) | passed |
| d | UpdateOpenMarkerGuardTests 6 | passed |
| c | UpdateWindowLocksTests 8 | passed |
| b | UpdatePreflightRunnerTests 7 | passed |
| a | UpdateTrialMigrationTests 9 (unit); UpdateTrialMigrationDatabaseTests 4 (PG, local-pg-test.sh strict gate) | passed |
| e | UpdateFullHealthCheckTests 10 | passed |
| f, h | UpdateDatabaseStepsTests 72 total (12 new) | 72/72 passed, 0 skipped |
| all Update* unit classes before f/h | 249 | 249 passed, 0 skipped |
| LB-2 | StatementSource unit 30 (store 19, pipeline 11); StatementSourceDatabaseTests 5 (PG); ReconciliationIsolationTests 4 and BankReconciliationEndpointTests 9 unchanged | all passed, 0 skipped |
| LB-3 | OfflineDraftTests 11 (unit); OfflineDraftEndpointsInertTests 3 (API host); OfflineDraftDatabaseTests 6 (PG, strict gate) | all passed, 0 skipped |
