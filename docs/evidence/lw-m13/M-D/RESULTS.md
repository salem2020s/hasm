# M-D RESULTS

Delivered: endpoints, `AddHasmPurchaseDocuments`, `StrictJson`, tests, contract.
- Build integration project: 0 errors. `dotnet build src/backend/Hasm.Api`: 0 errors.
- Plain: `PurchaseDocumentBodyTests` Passed 31 (header/price parsers, hostile/extra/duplicate/mistyped fields, strict reader, body mapping); `PurchaseDocumentRoutesNoDatabaseTests` Passed 1 (401 anonymous/forged, non-guid id not matched, 405 for POST/DELETE/wrong tail).
- PostgreSQL classes `PurchaseDocumentEndpointTests` (4 facts) and `PurchaseDocumentIsolationTests` (2 facts): NOT EXECUTED (NEEDS N-1). NOT VERIFIED: branch scoping over HTTP, revision fence, price sealing, 413 behaviour of the host with the manual body read, NUL handling.
Deviations recorded: stale revision = 412 `revision_conflict` (repo convention) instead of the brief's 409 `stale_revision`.
