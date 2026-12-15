# LB-3 REQUEST-001 wiring of the offline-draft endpoints - PENDING-CLOUD

Forbidden files for Local. Nothing here is active.
1. `Hasm.Api/Program.cs`: call `app.MapOfflineDraftsEndpoints()` (class `Hasm.Api.LocalWork.OfflineDraftsEndpoints`). The unit pin `OfflineDraftTests.Contract_routes_exist...` and API test `Program_neither_maps_nor_registers...` change deliberately then.
2. DI (`*Setup.cs`): register `OfflineDraftService` (ctor: `AccessService`, `CompanyDatabaseResolver`, `ICommercialDocumentTypeRegistry`; scoped or singleton like `CommercialDocumentService`).
3. Endpoint matrix / authorization inventory rows for the two routes (`EndpointAuthorizationInventoryTests`, `PrivilegeRouteInventoryTests`), and `Hasm.Api` route registries.
4. Optional: expose a shared public shape validator in `CommercialDocumentService` so the dry run does not copy `CheckBody` (drift risk, AUDIT-S1 item 4).
5. Licence-expired rule: decide where the licence state is read and call `OfflineDraftService.ApprovalLicenseGate(readOnly)` ONLY in the approve path, never in the validate route (PHASE-4.7 conflict rule 5; LB-3 review M-1; Local touches no licensing code).
6. PostgreSQL registry line `OfflineDraftDatabaseTests=6` (`backend.yml`).
7. Contract review (S0), dry run review (S2), isolation review (S5): see REVIEW-REQUEST.md.
