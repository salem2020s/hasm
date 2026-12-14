# M-F PLAN: sales document header endpoints (INERT)

Goal: `GET /{id}` and `PUT /{id}/header` over `SalesDocumentManagementService`, pattern of M-D. Files: `SalesDocumentEndpoints.cs` (+ `AddHasmSalesDocuments`), tests `Lw13/SalesDocumentEndpointTests.cs`, contract `sales-documents.md`. Tests: plain body and route tests; PG classes `SalesDocumentEndpointTests` (2) and `SalesDocumentIsolationTests` (1), the sales types registered only in the test composition, plus one fail-closed test on the production-like registry. Risk: N-1 (PG gate does not see `Lw13/`).
