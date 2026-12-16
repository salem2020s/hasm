# METRICS (LOCAL EVIDENCE)

Unit project Hasm.Infrastructure.Tests, full run: 7684 total, 7680 passed, 0 skipped, 4 failed (protected guard tests, N-6; one since fixed and re-run green with the Reservation filter: 67 passed).

| phase | PostgreSQL class (real PG, strict) | tests |
|---|---|---|
| P-RPT | MasterReportDesignerSqlTests | 7 |
| P-RES | MasterReservationSqlStoreTests / MasterReservationResolutionSqlTests | 7 / 4 |
| P-FXS | MasterFxRateSourceSqlTests | 6 |
| P-PUR | MasterSupplierClearingSqlTests | 7 |
| P-QA | Master{Report,Reservation,Fx,SupplierClearing}*InvariantTests | 3 / 4 / 3 / 3 |

New unit classes since the last report: MasterFxSettlementPreparationTests 5, MasterFxRemeasurementPreparationTests 6, MasterReportStoreContractTests 3, MasterReservationStoreContractTests 15, MasterFxStoreContractTests 18.
Earlier unit classes unchanged (see n1..n6). Mutation proofs: settlement residual branch (2 tests failed, reverted); disposable-database trigger mutants in the report, reservation and FX PG classes.
