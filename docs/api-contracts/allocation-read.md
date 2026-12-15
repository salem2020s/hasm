# Allocation read surface (Phase 3.17, LW-M14 M-F)

Status: IMPLEMENTED as functions; routes MAPPED and registered since C1b/D-638 (`Program.cs:64` AddHasmAllocationRead, `:204` endpoints, migration 0070); production composes `NoAllocatableDocumentTypes` (`AllocationReadEndpoints.cs:12-18`) and no allocation write route exists, so no allocation record can exist: NOT OPERATIONAL (the earlier text read NOT WIRED).

READ ONLY. No request, approve or un-allocate route exists here: those need allocation permission codes that are not in the catalog (reserve R-1). Nothing is written, posted or audited by these routes.

Authorization: `company.receivables.view` (existing code, in no preset), BRANCH scoped, evaluated before input validation (a caller without it gets `403` even for a malformed request). This is a temporary fail-closed boundary, not a permanent authorization (see ACTIVATION BOUNDARY). Company only from the session. Every response carries `Cache-Control: no-store`. Unknown or repeated query parameters are `400 validation_failed` with the field.

## GET /api/v1/company/receivables/allocation-suggestion
Query: `sourceKind=cash_voucher|document` (required), `sourceId` (required guid), `sourceOpenAmount` (required decimal, > 0, at most 6 decimals), optional `partyId`, `currency` (assertions only).

- The source (an approved cash voucher, or an approved document of a type the composition classifies as a credit source) supplies party, currency and direction. A caller `partyId`/`currency` that disagrees is `400` (`allocation_party_mismatch` / `allocation_currency_mismatch`), never used.
- `sourceOpenAmount` is an UNVERIFIED caller input: nothing in the product computes the open amount of a source. The response always says `sourceOpenAmountVerified: false`. A real request is validated by `AllocationService` at request time. The minor-unit rule of the currency is also a request-time rule and is not checked here.
- Open items come from `ReceivablesReadService` (branch filtered in SQL), the party filter is applied in SQL, and `AllocationSuggester.Suggest` is called unchanged. Order: due date, number, id. The last line may be partial. Items without a sealed due date are in `undated` (never proposed, Q-R3-1). `skipped` carries the suggester codes (`party_mismatch`, `currency_mismatch`, `nothing_open`). No FX conversion.
- `partialScope: true` when the caller does not hold the permission company-wide (some branches may be hidden; the exact count of hidden items is not computed so nothing about them leaks). `openItemsTruncated: true` when more than 2000 open items exist for the party (the first 2000 were used).
- Source in a branch the caller cannot see, unknown, not approved, or not a credit source: `404 allocation_source_not_found`.
- Production composes `NoAllocatableDocumentTypes`: the answer is `200` with `allocatableTypes: "none"`, empty `lines`, `unallocated` = the given amount. Tests use the allocatable composition of the allocation tests.

Response: `allocatableTypes`, `direction`, `partyId`, `currency`, `sourceOpenAmount`, `sourceOpenAmountVerified`, `partialScope`, `openItemsTruncated`, `lines[{documentId, amount}]`, `unallocated`, `skipped[{documentId, reason}]`, `undated[guid]`. Amounts are exact decimal strings.

## GET /api/v1/company/receivables/allocations/{id}
`{ record, state }`. `record`: `id`, `kind` (`request|approval|unallocation_request|unallocation_approval`), `direction`, `sourceKind`, `voucherId`, `sourceDocumentId`, `targetDocumentId`, `partyId`, `currency`, `amount`, `refId`, `allocationId`, `reason`, `actorId`, `createdAtUtc`, `remaining` (approvals). `state`: `requested|active|partially_unallocated|unallocated` (null for un-allocation rows). The branch of the TARGET document decides: a record whose target is in a branch the caller cannot see is `404`, like a missing one.

## GET /api/v1/company/receivables/documents/{documentId}/allocations
`{ documentId, partialScope, allocations[record] }`: the active allocations (remaining > 0) of one document as source or target, oldest first. The document's own branch must be visible (else `404`); records whose target document is in a hidden branch are dropped and `partialScope: true` says so.

## Errors
`401` no session; `403 forbidden`; `400 validation_failed {fields}`; `404 not_found | allocation_source_not_found`; `409 allocation_voucher_party_missing`.

## ACTIVATION BOUNDARY
Permission used now: `company.receivables.view` (branch). Proposed for Cloud/owner review: a dedicated `company.allocations.view` (not privileged, branch scope) so the read of allocation records is separable from the receivables view. The routes are mapped but remain NOT OPERATIONAL (no record can exist, see Status) until the decision and a write path. The request/approve/un-allocate workflow is NOT built.
