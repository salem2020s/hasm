# Q-L43 status (L-4: the desktop draft sync in licence read-only mode, D-577)
| Field | Value |
|---|---|
| Work item | Q-L43 = L-4 of `docs/evidence/design/OWNER-RESOLUTION-RECONCILIATION-2026-12-17.md` (Q-20-2, D-577; D-569 activation stays closed) |
| Owner | Claude Local (CLI) |
| Branch | `local/q-l43-sync-readonly` from integration 00329f83 |
| Status | DELIVERED (independent security and licensing review pending) |

## Sources read
D-577 (read-only: sign-in, read, report, export, backup, licence recovery allowed; an existing draft is preserved; NO new drafts or edits; posting, approvals, imports, master-data writes blocked; Trial LIMIT: drafts, linked corrections and master data allowed), D-569 (activation blocker, nothing here activates licensing), `docs/PHASE-4.7.md` and `docs/api-contracts/offline-drafts.md` (stale), `LicenceEnforcement.cs` (`LicensedOperation.DraftCreateOrEdit` / `DraftRetain`, pure policy and the inert `ILicenceEnforcementGate` seam), `OfflineDraftService`/`OfflineDraftsEndpoints`, the desktop engine `apps/web/src/desktop/drafts/*`.

## Gap list (written before the implementation)
| # | Gap | Where | Action |
|---|---|---|---|
| G1 | The server contract and code say an expired licence NEVER blocks creating, editing or validating a draft and refuses only approval (PHASE-4.7 conflict rule 5, SRS 19.6 "save the in-progress draft"). D-577 Q-4 supersedes it: licence read-only refuses new drafts and edits; the Trial LIMIT still allows them. `OfflineDraftService.ValidateAsync` has no licence input; `ApprovalLicenseGate` is called by nobody. | `OfflineDraftService`, `OfflineDraftCodes.LicenseReadOnly` comment, `offline-drafts.md`, test `License_expiry_never_blocks_a_draft...` pins the stale rule | Implement: `ValidateAsync` consults `ILicenceEnforcementGate` (`DraftCreateOrEdit`) after the permission check, refuses `draft_license_read_only` (existing code, existing AR/EN texts path unchanged), fail-closed on any refusal. Replace the stale pinning test with D-577 tests. |
| G2 (adjusted) | The gate is not registered in DI and no endpoint calls it (D-569 activation, L4b/L4c wiring). The online draft create/update/submit/approve endpoints (commercial, purchase) therefore are not licence-gated yet. | `Program.cs`, `Add*` registration, `CommercialAccountingEndpoints` etc. | NOT in Local's scope (wiring and Program.cs are excluded; activation is D-569): Cloud request. The service takes the gate as an optional constructor argument, so nothing changes until Cloud registers it. |
| G3 | Client: `PUT` 409 `draft_license_read_only` and 403 `license_read_only` are not mapped; they fall to `needs_review`/`failed` (draft parked as needs_review, or three retries). Under D-577 the draft must stay preserved and pending, flagged, no retry loop. The doc comments still say "draft stays editable and creatable, only approval refused". | `draftTransport.ts` mapping and `CONTRACT_MAPPING`, `types.ts`, `syncMachine.ts` comments | Map both codes on put and validate to the existing `license_read_only` outcome; correct comments; tests. Field name `approvalBlocked` is kept (persisted store schema). |
| G4 | Read and pull must keep working in read-only: `GET drafts/eligible-types` is a Read class and never consults the gate. | `OfflineDraftService.EligibleTypesAsync` | Test that it is unaffected. |
| G5 | Audit: the dry run writes nothing (no audit row by design); a refusal adds none. | | Existing no-write snapshot test extended to the refusal. |
| G6 | PHASE-4.7 text and SRS 19.6 wording stale. | docs | Cloud item R-5; Local updates only `docs/api-contracts/offline-drafts.md` (Local's draft). |

## PostgreSQL expected counts (written first)
Class `OfflineDraftDatabaseTests`: 6 now, 8 after (two new tests). Standard guard: PlanExecutionDisabledTests=4, PlanExecutionEpochScopeTests=8 (12 passed). Registry line in `backend.yml` is outside Local's scope: Cloud request.

## Design as delivered
- `OfflineDraftService(…, IDraftWriteLicence? licence = null)`: after the permission check and before any state is read, `ValidateAsync` asks the seam; refusal, exception or non-allowed answer is `draft_license_read_only` (409, existing code and existing client mapping). `null` seam = licensing not activated (D-569), behaviour unchanged. The seam is neutral because `LicenceStateTests.Nothing_outside_the_state_folder_references_its_namespace_or_types...` forbids any reference to the licence state types from services (my first attempt referencing `ILicenceEnforcementGate` directly was caught by it; the test is untouched).
- The policy that decides is the existing `LicenceEnforcementPolicy` class `DraftCreateOrEdit` (read-only: refused; Trial limit: allowed): no rule duplicated. Reference adapter in the tests only; production adapter is Cloud's wiring step (Q-L43-1).
- Read/pull unaffected (eligible-types has no licence input; existing drafts retained; `DraftRetain` is always allowed). Dry run writes nothing; audit unchanged (no audit row by design, none added).
- No new error code, no new permission, no migration, no PermissionCatalog/preset/PrivilegedAccess, no protected file, no wiring file touched. The stale test `License_expiry_never_blocks_a_draft_and_refuses_only_approval` pinned the withdrawn reading (D-577 supersedes it) and was replaced by D-577 tests; approval gate function and its assertions are kept.
- Client: `draft_license_read_only` (409) and `license_read_only` (403) on the real write and on the dry run map to the existing `license_read_only` outcome (draft stays pending, flagged `approvalBlocked`, no retry loop, never discarded, delivered after reconnect once the licence is back). Comments corrected; persisted field name kept.
- Contract doc updated. Cloud requests Q-L43-1..4 in `CLOUD-REQUESTS.md`.

## Results (local evidence)
- Unit (`Hasm.Infrastructure.Tests`, filter Licence|OfflineDraft): 102 passed, 0 failed (includes the licence wiring-scan test).
- PostgreSQL through `scripts/test-pg/local-pg-test.sh --class OfflineDraftLicenceDatabaseTests --class OfflineDraftDatabaseTests --class PlanExecutionDisabledTests --class PlanExecutionEpochScopeTests --expect OfflineDraftLicenceDatabaseTests=2 --workers 1`: strict gate PASS, 20 passed (2 + 6 + 4 + 8), 0 skipped, 0 failed. Expected counts were written above before the run (the new tests live in a NEW class so the registry class stays at 6; the registry line is Cloud's, Q-L43-2).
- Frontend: `src/desktop` vitest passes; only the 5 known `errorCodes` D-310 failures remain elsewhere (Q-L38); typecheck exit 0.
- NOT RUN: the full backend unit suite and the full web suite, Hasm.Api tests, real-desktop/Tauri behaviour, any activation (none exists).
