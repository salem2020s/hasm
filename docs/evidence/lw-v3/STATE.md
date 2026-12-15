# LW-V3 state

Statuses: NOT-STARTED, IN-PROGRESS, BLOCKED-PARTIAL, BLOCKED, DELIVERED-VALIDATED, DONE. Delivery of an initial subtask never completes the whole inventory task.

## Initial tranche
| ID | Ledger tasks | Status | Evidence / note |
|---|---|---|---|
| V3-I01 | T-LNX-001, T-LNX-004 | BLOCKED-PARTIAL | Implemented: NUL-safe sorted manifest, pre-install verification (exit 4), backup unit Wants=, tests, INSTALL.md. NOT validated: needs N-1 (dotnet restore) and N-2 (owner runs shell suite). Real Linux host external. |
| V3-I02 | T-PRT-002 | BLOCKED-PARTIAL | Source had a silent `Take(cap)` (templates beyond the cap vanished). Added RecurringTemplateOutcome.Deferred (appended last) + DeferredDetail; deferred templates get no lease and no engine call. 3 new test methods (one Theory with 4 cases: cap boundary, no lease/claims, cancellation, next-sweep pickup). Not compiled or run: N-1. T-PRT-002 durable lease/retry parts stay BLOCKED (0080). |
| V3-I03 | T-INV-010 | BLOCKED-PARTIAL | Added CostOfSalesNotApplicableReason.InvalidLedgerData=3: in-period positive reversal or negative recognition returns not-applicable with null total; zero amounts, outside-period lines and boundaries unchanged. 4 new tests. Not compiled or run: N-1. Statement endpoint contract stays BLOCKED (ACC-002). |
| V3-I04 | T-UI-002, T-UI-003, T-UI-004, T-UI-006 (Local residual) | NOT-STARTED | |
| V3-I05 | T-QA-007 | NOT-STARTED | |

## Remaining ledger rows (not in the initial allowlist)
All BLOCKED: no named unlock, file reservation or approved dependency in this V3 for them. Rows whose only offered slice is the I-item above (T-LNX-001/004, T-PRT-002, T-INV-010, T-UI-002/003/004/006, T-QA-007) remain not complete beyond that slice.

BLOCKED: T-CDF-001, T-CDF-002, T-CDF-003, T-CDF-004, T-CDF-005, T-CDF-006, T-ACC-010, T-INV-001, T-INV-002, T-INV-003, T-PUR-001, T-PUR-002, T-SAL-001, T-SAL-002, T-SAL-003, T-SAL-004, T-AR-001, T-AR-002, T-AR-003, T-AR-004, T-AR-005, T-AR-006, T-AR-007, T-FX-001, T-FX-002, T-CASH-002, T-CASH-003, T-CASH-004, T-CASH-005, T-CASH-006, T-MIG-001, T-MIG-002, T-MIG-003, T-MIG-004, T-MIG-005, T-MIG-006, T-MIG-007, T-MIG-008, T-MIG-009, T-ADM-004, T-ADM-005, T-ADM-006, T-RPT-001, T-RPT-002, T-RPT-005, T-RPT-006, T-RPT-007, T-PRT-001, T-PRT-003, T-QA-001, T-QA-002, T-QA-003, T-QA-005, T-QA-006, T-QA-008, T-IDN-004, T-SEC-005, T-UPD-003, T-WIN-001, T-LNX-002, T-LNX-003, T-LNX-005, T-UI-005 (63 rows, to be re-counted at FINAL) plus 9 rows only partly offered (T-LNX-001, T-LNX-004, T-PRT-002, T-INV-010, T-UI-002, T-UI-003, T-UI-004, T-UI-006, T-QA-007), which stay BLOCKED beyond their initial slice. 63 + 9 = 72.
