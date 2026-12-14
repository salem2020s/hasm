# ENDPOINT MATRIX REQUEST (Cloud edits the matrix test files; Local never does)

Rows for `EndpointPermissionMatrixTests.Matrix` / the read matrix. Scope: C = company, B = branch of the document.

| Method | Route | Permission(s) | Scope | Notes |
|---|---|---|---|---|
| GET | /api/v1/company/commercial-reconciliation | company.reconciliation.view | C | branch grant alone refused |
| GET | /api/v1/company/data-migration/templates | company.imports.upload | C | D-048 default, static data |
| GET | /api/v1/company/data-migration/templates/{code} | company.imports.upload | C | `?format=csv|xlsx` |
| GET | /api/v1/company/inter-branch/clearing-balance | company.ledgerreports.view | branch-scoped (partial scope flagged) | `from`, `to`, `accountIds` |
| GET | /api/v1/company/purchase-documents/{id} | company.purchasing.view | B | |
| PUT | /api/v1/company/purchase-documents/{id}/header | company.purchasing.update | B | If-Match |
| PUT | /api/v1/company/purchase-documents/{id}/prices | company.purchasing.update AND company.purchasing.pricing.update | B | If-Match |
| GET | /api/v1/company/purchase-accounting/versions, /effective, /drafts, /drafts/{id} | company.purchasemappings.view | C | |
| POST | /api/v1/company/purchase-accounting/drafts | company.purchasemappings.configure | C | 201 |
| PUT | /api/v1/company/purchase-accounting/drafts/{id} | company.purchasemappings.configure | C | If-Match |
| POST | .../drafts/{id}/submit, /cancel | company.purchasemappings.configure | C | If-Match |
| POST | .../drafts/{id}/approve, /reject | company.purchasemappings.approve | C | If-Match; approver independent (D-206) |
| GET | /api/v1/company/sales-documents/{id} | company.sales.view | B | inert |
| PUT | /api/v1/company/sales-documents/{id}/header | company.sales.update | B | If-Match, inert |

Constraint-matrix (`EndpointConstraintMatrix*`) notes: all revision-fenced routes use the repo convention 428 missing / 400 `invalid_if_match` / 412 `revision_conflict` (header revision for purchase and sales documents, 0 = no header yet; draft revision for mapping drafts). Stale-revision race: the services lock the row (`FOR UPDATE`) and compare the revision inside the transaction, so two concurrent writers with the same revision give one 200 and one 412 (purchase header/prices: the commercial document revision also advances). Approve race: one 200, the other `mapping_draft_not_submitted` (409). No route deletes anything.
