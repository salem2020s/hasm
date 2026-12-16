# Metrics (LOCAL EVIDENCE)

All PostgreSQL results: `bash scripts/test-pg/local-pg-test.sh --class <Class> --expect <Class>=<N>`, strict gate (executed == expected, 0 skipped, 0 failed), disposable cluster 127.0.0.1:5433.

| class | expected = executed | skipped |
|---|---|---|
| MasterRecurringTemplateSqlTests (runtime role) | 15 | 0 |
| MasterRecurringLifecyclePgTests | 7 | 0 |
| MasterRecurringPersistenceInvariantTests | 4 | 0 |
| Master2ReportDesignerAuthorizationPgTests | 8 | 0 |
| Master2ReportDesignerPackagePgTests | 5 | 0 |
| Master2ReservationAvailabilityPgTests | 6 | 0 |
| Master2ReservationWarehouseBoundaryPgTests | 5 | 0 |
| Master2FxRateCompositionPgTests | 7 | 0 |
| Master2RecurringLifecyclePgTests | 6 | 0 |
| Master2RecurringRestartIsolationPgTests | 4 | 0 |
| Master2RecurringAlertProjectionPgTests | 5 | 0 |
| Master2GrniClearingCompositionPgTests | 6 | 0 |
| Master2PurchaseReturnFactsPgTests | 6 | 0 |
| Master2SalesWorkflowPgTests | 5 | 0 |
| Master2SalesReturnSealedPgTests | 6 | 0 |
| Master2CompanyIsolationInvariantTests | 3 | 0 |
| Master2NonPostingInvariantTests | 2 | 0 |
| Master2IdempotentDraftInvariantTests | 3 | 0 |
| Master2RollbackCancellationInvariantTests | 4 | 0 |
| Master2RuntimeRoleInvariantTests | 4 | 0 |
| Master2PersistedFactConsistencyInvariantTests | 2 | 0 |
| Master2ArtifactRedactionInvariantTests | 2 | 0 |

Totals of the 19 NEW classes: 89 tests = Stage 2 classes 69 (RPT 13, RES 11, FXS 7, REC 15, PUR 12, SAL 11) + QA classes 20 (3+2+3+4+4+2+2).

Unit: full Hasm.Infrastructure.Tests, run once at the end: `dotnet build tests/unit/Hasm.Infrastructure.Tests --no-restore -v q` then `dotnet test tests/unit/Hasm.Infrastructure.Tests --no-restore --no-build -v q`: Passed 7920, Failed 0, Skipped 0, Total 7920 (2 m 43 s; base 7821).

Console cost is not visible to Local. Wrapper durations were 11 s to 51 s per class after a 35 s to 90 s build.
