# LB-3 review request (Opus slices S0, S2, S5)

Slice SHA range: see the commit(s) of `docs/evidence/lb-3` on `local/lb-launch` (base `2224d4f0b`).
Files: `docs/api-contracts/offline-drafts.md`; `Hasm.Infrastructure/OfflineDrafts/{OfflineDraftModel,OfflineDraftService}.cs`; `Hasm.Api/LocalWork/OfflineDraftsEndpoints.cs` (unmapped); tests `OfflineDraftTests`, `OfflineDraftEndpointsInertTests`, `OfflineDraftDatabaseTests`.
Specific risks:
- S0: the validate/eligible routes disclose state; authorization-before-read order (shape errors are answered BEFORE the permission check and before any read; they reveal only the caller's own input validity).
- S2: permission reconstruction copies the create/update rules of `CommercialDocumentManagementService` (drift risk); document branch authority is re-checked on the stored document before status or revision is disclosed.
- S5: dry run opens a READ ONLY transaction and always rolls back; the only ExecuteNonQuery in the folder is `SET TRANSACTION READ ONLY` (pinned by a test).
