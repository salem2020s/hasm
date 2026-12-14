# M-A PLAN: commercial reconciliation report endpoint

Goal: `GET /api/v1/company/commercial-reconciliation?asOf=YYYY-MM-DD` over `CommercialReconciliationService.ReportAsync` (read-only, repeatable-read, `company.reconciliation.view` company scope).

Files: `src/backend/Hasm.Api/Company/CommercialReconciliationEndpoints.cs` (DI helper `AddHasmCommercialReconciliation`, `MapCommercialReconciliationEndpoints`), `tests/integration/.../Lw13/Lw13EndpointTestSupport.cs`, `.../Lw13/CommercialReconciliationEndpointTests.cs`, `docs/api-contracts/commercial-reconciliation.md`.

Decisions (D-048): asOf absent = UTC date of the injected TimeProvider; an invalid/duplicate/unknown query key = 400 `validation_failed` (field `asOf` for asOf); permission is judged before the parameter (403 before 400, as the cheque routes do via the service result).

Tests: pure body mapping (plain facts), real-PG class: 401, 403, 200, branch grant refused, cross company, invalid asOf, repeatable, writes nothing.

Risks: the test host composition (startup filter) is new; the service needs ICommercialPhysicalEffectRegistry/ICommercialDocumentTypeRegistry (registered by AddHasmCommercial in Program).
