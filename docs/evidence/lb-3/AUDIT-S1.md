# LB-3 S1 audit (read only): idempotency and revision of the existing draft paths

Files read: `Commercial/CommercialDocumentService.cs`, `Commercial/CommercialDocumentManagementService.cs`, `Commercial/CommercialDocumentModel.cs`. Nothing edited.

1. Create is idempotent per (docType, creator, key), key pattern `^[A-Za-z0-9._:-]{8,64}$`. A canonical payload hash is stored; the same key and payload returns the original (`Replayed=true`), another payload is `idempotency_key_reused`, a race is resolved by the unique index (`idempotency_race` then re-read). Columns exist: no migration.
2. Update and every transition are fenced by `expectedRevision` (`precondition_required`, `revision_conflict` with the current revision). The revision column exists: no migration.
3. The registered types come from `ICommercialDocumentTypeRegistry.Types` (`CommercialDocumentService.RegisteredTypes`); this is the source of the eligibility list (not hard-coded).
4. `CheckBody`/`Canonical` are private, so the dry run repeats the SHAPE checks itself and cannot compute the payload hash: it reports `draft_key_exists` (with the existing document id) and leaves hash comparison to the real create. Divergence risk: the shape rules are copied; the DB test compares verdicts with the real create for replay, a Cloud follow-up can expose a shared public validator (REQUEST-001 item 4).
5. Permissions are branch scoped in `CommercialDocumentManagementService` (`commercialdocs.create` / `update`, plus `purchasing.update` / `sales.update` by type). The dry run reuses the same codes through `PermissionCatalog.Codes` (read only); no code added.
6. Lines with source references have extra visibility rules (L-1): the dry run refuses them fail-closed (`draft_sources_unsupported`).
7. Cash vouchers, transfers and cheques also carry keys; whether they are offline-eligible is owner question 4.7-Q1 (OWNER-QUESTIONS.md). Fail-closed: not eligible.
8. Result: migration-free subset is complete; no MIGRATION-REQUEST is filed.
