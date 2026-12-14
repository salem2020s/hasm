# M-B P1 PLAN: 3.20 reconciliation HTTP API (no close)

Files: `BankReconciliation/Api/ReconciliationApiModel.cs` (scoped principal source, DTO projections, source-store probe), `Hasm.Api/Company/BankReconciliationApiSetup.cs` (AddHasmBankReconciliationApi, MapHasmBankReconciliationApi, `IReconciliationAccess` seam + `SessionReconciliationAccess`, `ReconGate` helpers), `BankReconciliationEndpoints.cs`.

Routes under `/api/v1/company/bank-reconciliation`: POST accounts/{id}/sessions (open), GET sessions/{id}, POST accounts/{id}/statements (canonical CSV bytes; 501 statement_source_store_not_configured when no store is registered), GET accounts/{id}/statement-lines/unmatched, GET accounts/{id}/suggestions, GET accounts/{id}/difference, POST sessions/{id}/matches, POST matches/{id}/void, POST sessions/{id}/review (If-Match revision, reviewer != opener by manager), GET flags, POST flags/{id}/acknowledge.
NOT built: close, decide-line, MT940/CAMT, correction/reopen (NEEDS: N-320-2..5, V-37).
Rules: actor and company only from the session; the session-held permission set never contains Close or Decide; 501 reconciliation_not_enabled until Import/Match/Review/Acknowledge are in the PermissionCatalog; unknown query/body properties refused; no-store; body limit 10 MiB for upload, 64 KiB for JSON.
Tests: unit `BankReconciliationApiTests` (principal source, gate, model), PG `BankReconciliationEndpointTests` (HTTP matrix in a TestServer host with a fake access, in-memory source store).
