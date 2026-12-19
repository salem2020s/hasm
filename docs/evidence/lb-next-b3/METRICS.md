# METRICS (LOCAL EVIDENCE)

Unit project Hasm.Infrastructure.Tests, full run, command `dotnet test tests/unit/Hasm.Infrastructure.Tests --no-restore` (no filter), commit 2a60dc7e1e897e57b85e95b41fd1730c3bafa00a: Total 7705, Passed 7702, Failed 3, Skipped 0 (the 3 are the N-6 protected guard tests). Evidence level: LOCAL EVIDENCE.
LATEST (after the Phase A delta corrections), command `dotnet test tests/unit/Hasm.Infrastructure.Tests --no-restore` (no filter), commit 3e73b7d816dc6da896a9b5b4c6bb99aa647bcbca: Total 7710, Passed 7707, Failed 3 (N-6 guard tests), Skipped 0. PG `--class MasterSupplierClearingSqlTests --expect MasterSupplierClearingSqlTests=7` at that commit: 7 passed, 0 skipped. Filtered single runs at the delta commits: `~Sales` 191, `~FxRates` 167, `~MasterGrniReadServiceTests` 6, `~MasterSalesReturnApplicationTests` 9, `~Purchasing` 147 run / 146 passed / 1 N-6 failure (not summed with the full run).
Previous report (superseded): 7705 total / 7702 passed at commit 2a60dc7e1.
Historical (superseded, different commit): 7684 total / 7680 passed / 4 failed.
Single-filter runs at the same commit (each its own run, not summed): `--filter "FullyQualifiedName~Sales"` 188 passed; `~FxRates` 166 passed; `~MasterGrniReadServiceTests` 6 passed; `~MasterReservationQueryFlowTests` 7 passed; `~MasterReportPortableServiceTests` 8 passed; `~MasterRecurringReadServiceTests` 7 passed; `~MasterRecurringDraftWorkflowTests` 11 passed.
PostgreSQL: `bash scripts/test-pg/local-pg-test.sh --class MasterSupplierClearingSqlTests --expect MasterSupplierClearingSqlTests=7` -> 7 passed, 0 skipped, 0 failed (run at commit a416f5bad+; no later PG-relevant source change).

| phase | PostgreSQL class (real PG, strict) | tests |
|---|---|---|
| P-RPT | MasterReportDesignerSqlTests | 7 |
| P-RES | MasterReservationSqlStoreTests / MasterReservationResolutionSqlTests | 7 / 4 |
| P-FXS | MasterFxRateSourceSqlTests | 6 |
| P-PUR | MasterSupplierClearingSqlTests | 7 |
| P-QA | Master{Report,Reservation,Fx,SupplierClearing}*InvariantTests | 3 / 4 / 3 / 3 |

New unit classes since the last report: MasterFxSettlementPreparationTests 5, MasterFxRemeasurementPreparationTests 6, MasterReportStoreContractTests 3, MasterReservationStoreContractTests 15, MasterFxStoreContractTests 18.
Earlier unit classes unchanged (see n1..n6). Mutation proofs: settlement residual branch (2 tests failed, reverted); disposable-database trigger mutants in the report, reservation and FX PG classes.
