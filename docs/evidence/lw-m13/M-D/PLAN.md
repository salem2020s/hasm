# M-D PLAN: purchase document header and price endpoints

Goal: GET details, PUT header, PUT prices over `PurchaseDocumentManagementService` (branch scoped; `If-Match` = header revision).
Files: `Hasm.Api/Company/PurchaseDocumentEndpoints.cs` (also hosts the shared `StrictJson` reader used by M-E and M-F), test support `Lw13PurchaseHttpTestBase`, tests (`PurchaseDocumentEndpointTests.cs`: plain body tests, no-DB routes, PG classes `PurchaseDocumentEndpointTests` and `PurchaseDocumentIsolationTests`), contract.
Decisions (D-048): strict body parsing by hand (unknown/duplicate/mistyped fields refused: the default binder ignores unknown fields); permission judged before the body via a null-input probe of the service (writes nothing); revision codes follow the repo (428/400/412), not the brief's 409 `stale_revision`; decimals as exact strings; `status` numeric as in the commercial routes.
Risks: PG classes not executable (N-1); cross-company test needs a credential for the second company (`Credentials.Set`).
