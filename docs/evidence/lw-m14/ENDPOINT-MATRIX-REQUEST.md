# LW-M14 ENDPOINT-MATRIX-REQUEST

Local never edits `EndpointPermissionMatrixTests`, the read matrix or `EndpointConstraintMatrix*`. All routes are GET and read-only (none writes business data; the export of M-A/M-B/M-E/M-G/M-H writes only the shared export audit event). When wired, add these rows (permission = the one the service enforces, see PERMISSION-NOTES.md):

| Route | Method | Permission (temporary boundary) | Scope | Anonymous |
|---|---|---|---|---|
| /api/v1/company/document-reports/movement | GET | commercial view + sales view / purchasing view per type | branch | 401 |
| /api/v1/company/document-reports/daily-transactions | GET | same as above | branch | 401 |
| /api/v1/company/print/standard-templates | GET | company.printtemplates.design | company | 401 |
| /api/v1/company/print/standard-templates/{documentType}/{paper}/{language} | GET | company.printtemplates.design | company | 401 |
| /api/v1/company/bank-reconciliation/accounts/{bankAccountId}/report | GET | company.reconciliation.view | company | 401 |
| /api/v1/company/receivables/allocation-suggestion | GET | company.receivables.view | branch (of the target) | 401 |
| /api/v1/company/receivables/allocations/{id} | GET | company.receivables.view | branch | 401 |
| /api/v1/company/receivables/documents/{documentId}/allocations | GET | company.receivables.view | branch | 401 |
| /api/v1/company/stock-tracking/reports/balances | GET | company.stocktracking.view (+ company.stockbalance.export for format != json) | company / warehouse for export | 401 |
| /api/v1/company/stock-tracking/reports/expiry-register | GET | same | same | 401 |
| /api/v1/company/stock-tracking/reports/trace | GET | same | same | 401 |
| /api/v1/company/numbering-register | GET | company.numbering.view | company | 401 |
| /api/v1/company/numbering-register/summary | GET | company.numbering.view | company | 401 |
| /api/v1/company/commercial-documents/{id}/flow | GET | commercial view rules of CommercialDocumentManagementService.GetAsync | branch | 401 |

Constraint-matrix facts for every row: read only; `Cache-Control: no-store`; unknown/malformed query = 400 `validation_failed`; wrong method = 405; no request body. The exact permission codes must be re-read from the service code when the matrix is edited (this table is a summary, not a substitute).
