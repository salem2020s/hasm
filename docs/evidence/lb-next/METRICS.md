# METRICS (LOCAL EVIDENCE)

Unit project Hasm.Infrastructure.Tests, full run at the final commit: 7637 passed, 0 failed, 0 skipped. No PostgreSQL test was run (N-1); nothing here is PG evidence.

| phase | new test class | tests |
|---|---|---|
| P-REC | MasterRecurringDraftWorkflowTests / ReadServiceTests / EditClaimTests / LifecycleTests | 10 / 6 / 7 / 7 |
| P-RPT | MasterReportAuthorizationFlowTests / PortableServiceTests / FormulaFlowTests / ExportFlowTests | 7 / 6 / 8 / 7 |
| P-RES | MasterReservationReadModelTests / QueryFlowTests / LifecycleTests / AuditFlowTests | 6 / 5 / 7 / 4 |
| P-FXS | MasterFxClosingRateReadTests / ClassificationFlowTests | 7 / 6 |
| P-PUR | MasterSupplierClearingApplicationTests / GrniReadServiceTests / PurchaseReturnApplicationTests / LandedCostApplicationTests / PurchaseModeFlowTests | 5 / 4 / 5 / 5 / 4 |
| P-SAL | DraftWorkflow / FulfilmentService / InvoiceBoundFlow / ReturnApplication / TrackingFlow / ManagementFlow / ApprovalPreparation | see n6 (Sales namespace total 147) |

Namespace totals: Recurring 233, Reporting 206, Reservations 229, FxRates 133, Purchasing 140, Sales 147 (each includes pre-existing tests), 0 skipped.
Mutation proofs: not run (the new refusals are covered by focused negative tests; no safe in-scope mutation harness was exercised).
