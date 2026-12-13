# Contract: operational report exports (Phase 3.23, LW-M1/P2)

Status: documents delivered (`OperationalReportDocuments`), endpoints NOT wired (NEEDS N-5). Engines and their authorization already exist and are unchanged.

| reportId | Engine | View permission | Export permission | Notes |
|---|---|---|---|---|
| `branch-summary` | `LedgerReportManagementService.BranchSummaryAsync(export:true)` | `company.ledgerreports.view` | `company.ledgerreports.export` | A viewer limited to cost centres is refused (403). Rows sum to trial-balance totals of the scope. |
| `cost-center-summary` | `CostCenterSummaryAsync` | same | same | Own allocations only; parents do NOT roll up descendants (open question in PHASE-3.23.md). |
| `tax-report` | `TaxReportManagementService.ReportAsync` | `company.tax.view` + `company.commercialdocs.view` (+ `company.purchasing.view` for purchase types) | as the engine | Approved documents only, sealed snapshot totals. |

Intended routes (to be wired): `GET /api/v1/company/reports/{branch-summary|cost-center-summary|tax-report}?from=&to=&branchId=&costCenterId=&docType=&format=csv|xlsx|pdf` through the shared export service (audit, `ExportGate`, limits, `409 export_too_large`, `429`).

Dimension columns: code, nameAr, nameEn, opening, debit, credit, closing (Money, base currency in the header). Last row `Total`.
Tax columns: docType, currency, taxCode, treatment, rate, documents, base, amount; detail rows per group, then a `Subtotal` row per (docType, currency) carrying documents, net (base column) and tax (amount column). Currencies are never added. Notice `tax_snapshot_excluded` gives the COUNT of unverifiable snapshots (never their ids).
Blocked/not available: receivable and payable based reports (3.17), sales/purchase movement (3.16), profitability (3.13), bank/cheque (3.19/3.20).
