# M-F DONE: allocation read surface and suggestion (no writes)

## Statuses
- IMPLEMENTED: yes (counts below). WIRED: not wired. OPERATIONAL: no (not claimed by Local).

## Delivered
- `Receivables/Read/AllocationReadManagementService.cs`: `SuggestAsync`, `GetAsync`, `ForDocumentAsync` over `ReceivablesReadService`, `AllocationSuggester` (unchanged) and `AllocationService` reads; branch scoped; party, currency and direction from the sealed source.
- `Hasm.Api/Company/AllocationReadEndpoints.cs`: `AddHasmAllocationRead()` (TryAdd of `NoAllocatableDocumentTypes`, so production is empty), `MapAllocationReadEndpoints()` with the three routes.
- Contract `docs/api-contracts/allocation-read.md`.

## D-048 decisions
- `partialScope` = the caller is not company-wide (not an exact hidden count, which would itself leak). 2000 open items cap (`openItemsTruncated`). Scale of `sourceOpenAmount` limited to 6 decimals (the PostgreSQL bound); the minor-unit rule stays a request-time rule. A voucher source's direction comes from its kind (receipt = receivable).

## Tests (executed, seen)
- Unit `AllocationReadUnitTests` 3/3 passed.
- PostgreSQL `AllocationReadEndpointTests` 5/5 and `AllocationReadIsolationTests` 1/1: executed == expected == passed, 0 failed, 0 skipped (`--expect` given). Covered: suggestion arithmetic against the real open items (partial line, undated apart, determinism), records by id and by document with state and remaining, allocated invoice leaves the open items, branch scoping (suggestion, record, list, source), 401/403-before-400, field-named 400s, production-like composition (`allocatableTypes: none`), isolation, hostile input, 405, nothing written.

## ACTIVATION BOUNDARY
Permission now: `company.receivables.view` (temporary fail-closed boundary). Proposed: `company.allocations.view` (not privileged, branch scope). Routes remain functions only until Cloud/owner decide. Request, approve and un-allocate are not built (R-1).

## NOT VERIFIED
Voucher source path over HTTP (tests use the credit-document source; voucher fabrication needs constraint changes that the merged tests do it with); behaviour with a due-date producer in the product (a test trigger stands in, the product has none).
