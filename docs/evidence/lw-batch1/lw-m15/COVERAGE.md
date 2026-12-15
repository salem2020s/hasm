# LW-M15 coverage (text-scan estimate)

How measured: `node docs/evidence/lw-batch1/lw-m15/tools/gen-coverage.js` scans `src/backend/Hasm.Api/**/*Endpoints.cs` for `MapGroup(...)` and `Map<Verb>(...)` calls (plain string patterns, groups followed through local variables) and compares each route (verb plus path with parameter names ignored) with the route tables of `docs/api-reference/*/*.md`. It is an ESTIMATE: a route registered by a helper, a loop or a variable path is not seen. The authoritative figure is the report-only output of `ApiReferenceConformanceTests` (requires the owner-run restore, see NEEDS N-1). The same method found the numbers below at the time of writing.

Routes found by the scan: 488. Documented: 397. Not documented: 91. Rows in the reference tables: 397 distinct verb and path pairs.

"Covered by an existing contract" is not measured here: contract files under `docs/api-contracts/` were not cross-checked route by route.

| Endpoint file | Routes found | Documented | Not documented | Existing contract with the same topic (by name only) |
|---|---|---|---|---|
| AccessEndpoints.cs | 18 | 18 | 0 |  |
| AccountEndpoints.cs | 10 | 10 | 0 |  |
| AggregationEndpoints.cs | 1 | 0 | 1 | aggregation.md |
| AllocationReadEndpoints.cs | 3 | 0 | 3 | allocation-read.md |
| ApprovalPolicyEndpoints.cs | 6 | 6 | 0 |  |
| AttachmentEndpoints.cs | 9 | 9 | 0 |  |
| AttachmentRetentionEndpoints.cs | 9 | 9 | 0 |  |
| AuthEndpoints.cs | 10 | 10 | 0 |  |
| BankReconciliationEndpoints.cs | 11 | 0 | 11 | none found |
| BankReconciliationReportEndpoints.cs | 1 | 0 | 1 | bank-reconciliation-report.md |
| BranchEndpoints.cs | 7 | 7 | 0 |  |
| CashAccountEndpoints.cs | 9 | 9 | 0 |  |
| CashTransferEndpoints.cs | 8 | 8 | 0 |  |
| CashVoucherEndpoints.cs | 8 | 8 | 0 |  |
| ChequeReadEndpoints.cs | 3 | 0 | 3 | cheques-receivables-read.md |
| ChequeReportEndpoints.cs | 1 | 0 | 1 | cheque-report.md |
| CommercialAccountingEndpoints.cs | 11 | 11 | 0 |  |
| CommercialEndpoints.cs | 16 | 16 | 0 |  |
| CommercialReconciliationEndpoints.cs | 1 | 0 | 1 | none found |
| CompanyConfigurationEndpoints.cs | 10 | 10 | 0 |  |
| CostCenterEndpoints.cs | 8 | 8 | 0 |  |
| CostCenterPolicyEndpoints.cs | 6 | 6 | 0 |  |
| DailyTransactionEndpoints.cs | 1 | 0 | 1 | daily-transaction-report.md |
| DocumentFlowEndpoints.cs | 1 | 0 | 1 | document-flow.md |
| DocumentMovementEndpoints.cs | 1 | 0 | 1 | document-movement-report.md |
| ExchangeRateEndpoints.cs | 4 | 4 | 0 |  |
| ExpiryCorrectionEndpoints.cs | 2 | 0 | 2 | expiry-correction.md |
| FinancialStatementEndpoints.cs | 5 | 5 | 0 |  |
| FiscalClosingEndpoints.cs | 8 | 8 | 0 |  |
| FiscalEndpoints.cs | 13 | 13 | 0 |  |
| FlowModePolicyEndpoints.cs | 10 | 10 | 0 |  |
| ImportEndpoints.cs | 30 | 30 | 0 |  |
| InboxEndpoints.cs | 6 | 6 | 0 |  |
| InterBranchEndpoints.cs | 1 | 0 | 1 | none found |
| InventoryAccountingEndpoints.cs | 3 | 3 | 0 |  |
| InventoryEndpoints.cs | 25 | 25 | 0 |  |
| JournalEndpoints.cs | 13 | 13 | 0 |  |
| LedgerReportEndpoints.cs | 6 | 6 | 0 |  |
| MigrationAnalysisEndpoints.cs | 1 | 0 | 1 | none found |
| MigrationTemplateEndpoints.cs | 2 | 0 | 2 | none found |
| MinStockEndpoints.cs | 4 | 4 | 0 |  |
| NegativeStockEndpoints.cs | 8 | 8 | 0 |  |
| NumberingEndpoints.cs | 2 | 2 | 0 |  |
| NumberingRegisterEndpoints.cs | 2 | 0 | 2 | numbering-register.md |
| OpenItemsExportEndpoints.cs | 1 | 0 | 1 | none found |
| OperationalReportEndpoints.cs | 3 | 0 | 3 | operational-reports.md |
| PartyEndpoints.cs | 13 | 13 | 0 |  |
| PartyRoleEndpoints.cs | 6 | 6 | 0 |  |
| PersonalNoteEndpoints.cs | 5 | 5 | 0 |  |
| PreferenceEndpoints.cs | 5 | 5 | 0 |  |
| PricingEndpoints.cs | 17 | 17 | 0 |  |
| PrintEndpoints.cs | 1 | 0 | 1 | print-templates.md |
| PrintStandardTemplateEndpoints.cs | 2 | 0 | 2 | print-templates.md |
| PrintTemplateEndpoints.cs | 8 | 0 | 8 | print-templates.md |
| PurchaseAccountingEndpoints.cs | 10 | 0 | 10 | none found |
| PurchaseDocumentEndpoints.cs | 3 | 0 | 3 | none found |
| ReceivablesReadEndpoints.cs | 2 | 0 | 2 | cheques-receivables-read.md |
| ReceivablesStatementEndpoints.cs | 2 | 0 | 2 | receivables-statement.md |
| RecurringEndpoints.cs | 4 | 0 | 4 | none found |
| ReportDesignerEndpoints.cs | 9 | 0 | 9 | report-designer.md |
| SalesDocumentEndpoints.cs | 2 | 0 | 2 | none found |
| SecurityNoticeEndpoints.cs | 2 | 2 | 0 |  |
| StockAdjustmentEndpoints.cs | 4 | 4 | 0 |  |
| StockBalanceEndpoints.cs | 6 | 6 | 0 |  |
| StockDocumentEndpoints.cs | 12 | 12 | 0 |  |
| StockPostingEndpoints.cs | 3 | 3 | 0 |  |
| StockTrackingEndpoints.cs | 6 | 6 | 0 |  |
| StockValuationEndpoints.cs | 1 | 0 | 1 | stock-valuation-export.md |
| StocktakeEndpoints.cs | 13 | 13 | 0 |  |
| TaxEndpoints.cs | 17 | 17 | 0 |  |
| TrackingReassignmentEndpoints.cs | 8 | 0 | 8 | tracking-reassignment.md |
| TrackingReportEndpoints.cs | 3 | 0 | 3 | tracking-reports.md |
| WarehouseEndpoints.cs | 6 | 6 | 0 |  |

Undocumented routes whose endpoint file has an existing contract of the same topic: 55 of 91.

## Routes found and not documented

### AggregationEndpoints.cs
- GET /api/v1/aggregation/trial-balance

### AllocationReadEndpoints.cs
- GET /api/v1/company/receivables/allocation-suggestion
- GET /api/v1/company/receivables/allocations/{id}
- GET /api/v1/company/receivables/documents/{documentId}/allocations

### BankReconciliationEndpoints.cs
- POST /api/v1/company/bank-reconciliation/accounts/{bankAccountId:guid}/sessions
- GET /api/v1/company/bank-reconciliation/sessions/{sessionId:guid}
- POST /api/v1/company/bank-reconciliation/accounts/{bankAccountId:guid}/statements
- GET /api/v1/company/bank-reconciliation/accounts/{bankAccountId:guid}/statement-lines/unmatched
- GET /api/v1/company/bank-reconciliation/accounts/{bankAccountId:guid}/suggestions
- GET /api/v1/company/bank-reconciliation/accounts/{bankAccountId:guid}/difference
- POST /api/v1/company/bank-reconciliation/sessions/{sessionId:guid}/matches
- POST /api/v1/company/bank-reconciliation/matches/{matchId:guid}/void
- POST /api/v1/company/bank-reconciliation/sessions/{sessionId:guid}/review
- GET /api/v1/company/bank-reconciliation/flags
- POST /api/v1/company/bank-reconciliation/flags/{flagId:guid}/acknowledge

### BankReconciliationReportEndpoints.cs
- GET /api/v1/company/bank-reconciliation/accounts/{bankAccountId:guid}/report

### ChequeReadEndpoints.cs
- GET /api/v1/company/cheques
- GET /api/v1/company/cheques/due-soon
- GET /api/v1/company/cheques/{id:guid}

### ChequeReportEndpoints.cs
- GET /api/v1/company/cheques/report

### CommercialReconciliationEndpoints.cs
- GET /api/v1/company/commercial-reconciliation

### DailyTransactionEndpoints.cs
- GET /api/v1/company/document-reports/daily-transactions

### DocumentFlowEndpoints.cs
- GET /api/v1/company/commercial-documents/{id}/flow

### DocumentMovementEndpoints.cs
- GET /api/v1/company/document-reports/movement

### ExpiryCorrectionEndpoints.cs
- POST /api/v1/company/stock-tracking/expiry-corrections/
- GET /api/v1/company/stock-tracking/expiry-corrections/

### InterBranchEndpoints.cs
- GET /api/v1/company/inter-branch/clearing-balance

### MigrationAnalysisEndpoints.cs
- POST /api/v1/company/data-migration/analysis

### MigrationTemplateEndpoints.cs
- GET /api/v1/company/data-migration/templates
- GET /api/v1/company/data-migration/templates/{code}

### NumberingRegisterEndpoints.cs
- GET /api/v1/company/numbering-register
- GET /api/v1/company/numbering-register/summary

### OpenItemsExportEndpoints.cs
- GET /api/v1/company/receivables/open-items/export

### OperationalReportEndpoints.cs
- GET /api/v1/company/reports/branch-summary
- GET /api/v1/company/reports/cost-center-summary
- GET /api/v1/company/reports/tax-report

### PrintEndpoints.cs
- POST /api/v1/company/print/documents/{documentType}/{documentId:guid}/print

### PrintStandardTemplateEndpoints.cs
- GET /api/v1/company/print/standard-templates
- GET /api/v1/company/print/standard-templates/{documentType}/{paper}/{language}

### PrintTemplateEndpoints.cs
- GET /api/v1/company/print/templates
- POST /api/v1/company/print/templates
- GET /api/v1/company/print/templates/{id:guid}
- GET /api/v1/company/print/templates/{id:guid}/versions/{version:int}
- POST /api/v1/company/print/templates/{id:guid}/check
- POST /api/v1/company/print/templates/{id:guid}/versions
- POST /api/v1/company/print/templates/{id:guid}/retire
- POST /api/v1/company/print/templates/{id:guid}/reactivate

### PurchaseAccountingEndpoints.cs
- GET /api/v1/company/purchase-accounting/versions
- GET /api/v1/company/purchase-accounting/effective
- GET /api/v1/company/purchase-accounting/drafts
- POST /api/v1/company/purchase-accounting/drafts
- GET /api/v1/company/purchase-accounting/drafts/{id:guid}
- PUT /api/v1/company/purchase-accounting/drafts/{id:guid}
- POST /api/v1/company/purchase-accounting/drafts/{id:guid}/submit
- POST /api/v1/company/purchase-accounting/drafts/{id:guid}/cancel
- POST /api/v1/company/purchase-accounting/drafts/{id:guid}/approve
- POST /api/v1/company/purchase-accounting/drafts/{id:guid}/reject

### PurchaseDocumentEndpoints.cs
- GET /api/v1/company/purchase-documents/{id:guid}
- PUT /api/v1/company/purchase-documents/{id:guid}/header
- PUT /api/v1/company/purchase-documents/{id:guid}/prices

### ReceivablesReadEndpoints.cs
- GET /api/v1/company/receivables/open-items
- GET /api/v1/company/receivables/ageing

### ReceivablesStatementEndpoints.cs
- GET /api/v1/company/receivables/statement
- GET /api/v1/company/receivables/ageing/export

### RecurringEndpoints.cs
- GET /api/v1/company/recurring/templates/{templateId:guid}/runs
- GET /api/v1/company/recurring/runs/{runId:guid}
- POST /api/v1/company/recurring/runs/{runId:guid}/retry
- POST /api/v1/company/recurring/templates/{templateId:guid}/preview

### ReportDesignerEndpoints.cs
- GET /api/v1/company/report-designer/definitions
- GET /api/v1/company/report-designer/designs
- GET /api/v1/company/report-designer/designs/{id:guid}
- POST /api/v1/company/report-designer/designs
- POST /api/v1/company/report-designer/designs/{id:guid}/versions
- POST /api/v1/company/report-designer/designs/{id:guid}/share
- POST /api/v1/company/report-designer/designs/{id:guid}/disable
- POST /api/v1/company/report-designer/designs/{id:guid}/run
- POST /api/v1/company/report-designer/designs/{id:guid}/export

### SalesDocumentEndpoints.cs
- GET /api/v1/company/sales-documents/{id:guid}
- PUT /api/v1/company/sales-documents/{id:guid}/header

### StockValuationEndpoints.cs
- GET /api/v1/company/stock-balances/valuation

### TrackingReassignmentEndpoints.cs
- GET /api/v1/company/stock-tracking/reassignments/
- GET /api/v1/company/stock-tracking/reassignments/{id:guid}
- POST /api/v1/company/stock-tracking/reassignments/
- PUT /api/v1/company/stock-tracking/reassignments/{id:guid}
- POST /api/v1/company/stock-tracking/reassignments/{id:guid}/submit
- POST /api/v1/company/stock-tracking/reassignments/{id:guid}/cancel
- POST /api/v1/company/stock-tracking/reassignments/{id:guid}/approve
- POST /api/v1/company/stock-tracking/reassignments/{id:guid}/reject

### TrackingReportEndpoints.cs
- GET /api/v1/company/stock-tracking/reports/balances
- GET /api/v1/company/stock-tracking/reports/expiry-register
- GET /api/v1/company/stock-tracking/reports/trace

## Documented rows the scan did not find in source

A row listed here is either a route the text scan cannot see (registered through a helper, a loop or a path built at run time) or a documentation error. `ApiReferenceConformanceTests` (real endpoint enumeration) is the authority; each row below is to be checked when that test can run.

