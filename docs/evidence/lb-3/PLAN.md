# LB-3 plan: Phase 4.7 offline drafts, server half (S0, S1, S2, S5)

Base `2224d4f0b`, branch `local/lb-launch`. Inert, migration-free, no frontend. All results are LOCAL EVIDENCE.

| slice | scope | state |
|---|---|---|
| S1 audit | read of create/update idempotency and revision fencing (`AUDIT-S1.md`) | DONE, no migration needed |
| S0 contract | `docs/api-contracts/offline-drafts.md` | DONE (draft, for Cloud review) |
| eligibility | `OfflineDraftService.EligibleTypes` from the registered types | DONE |
| S2 dry run | `OfflineDraftService.ValidateAsync`, read-only, existing permissions | DONE |
| endpoint class | `Hasm.Api/LocalWork/OfflineDraftsEndpoints.cs`, UNMAPPED | DONE (inert) |
| S5 invariants | `OfflineDraftDatabaseTests` (6), unit `OfflineDraftTests` (11), API-host `OfflineDraftEndpointsInertTests` (3) | DONE |

Cloud: REQUEST-001 (wiring), 4.7-Q1 owner question. S3/S4 (client) are not Local work.
