# M-E DONE: bank reconciliation report and export

## Statuses
- IMPLEMENTED: yes (counts below). WIRED: not wired. OPERATIONAL: no (not claimed by Local).

## Delivered
- `BankReconciliation/Reports/`: `BankReconciliationReportService` (engine reads under `company.reconciliation.view`; difference by the engine's `ReconciliationDifference.Compute` over the same lists), `BankReconciliationReportDocuments` + `BankReconciliationReportDefinitions` (separate list, not in `ReportDefinitions.All`).
- `Hasm.Api/Company/BankReconciliationReportEndpoints.cs`: `AddHasmBankReconciliationReport()`, `MapBankReconciliationReportEndpoints()`, route `GET .../accounts/{bankAccountId}/report`.
- Contract `docs/api-contracts/bank-reconciliation-report.md`; NEEDS N-E-1 (no list-matches read), N-E-2 (one currency per account).

## Tests (executed, seen)
- Unit `BankReconciliationReportUnitTests`: 3/3 passed.
- PostgreSQL `ReconciliationReportEndpointTests` 3/3 and `ReconciliationReportIsolationTests` 1/1 executed, passed, 0 failed, 0 skipped (`--expect` given): gate 501/401/403, unknown/non-bank account 404; figures equal the engine's (statement 40, ledger 7, difference 33 after one real match); deterministic JSON; csv/xlsx/pdf exports audited; no table written by reads; foreign-company principal gets 404; hostile parameters 400, 405, no stack/SQL text in errors.

## ACTIVATION BOUNDARY
Permission now: `company.reconciliation.view` (temporary fail-closed boundary, also for exports). Proposed: `company.reconciliation.export` (not privileged, company scope). Routes remain functions only (unmapped) until Cloud/owner decide.

## NOT VERIFIED
Behaviour with the real session-based `SessionReconciliationAccess` (fake access in tests, like the merged reconciliation tests); matches listing (N-E-1).
