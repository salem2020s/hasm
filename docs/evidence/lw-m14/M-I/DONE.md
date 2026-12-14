# M-I DONE: document flow read

## Statuses
- IMPLEMENTED: yes (counts below). WIRED: not wired. OPERATIONAL: no (not claimed by Local).

## Delivered
- `Commercial/Flow/`: `DocumentFlowBuilder` (pure BFS: depth 8, 300 nodes, cycle safe, deterministic, hidden nodes not expanded, masked edges), `DocumentFlowManagementService` (visibility = link-read rules with the purchase/sales gates; root not viewable = 404).
- `Hasm.Api/Company/DocumentFlowEndpoints.cs`: `AddHasmDocumentFlow()`, `MapDocumentFlowEndpoints()`.
- Contract `docs/api-contracts/document-flow.md`.

## D-048 decisions
- Hidden nodes are not expanded (their other links stay unseen); a hidden node has no id; default depth 4.

## Tests (executed, seen)
- Unit `DocumentFlowUnitTests` 4/4 passed (chain both directions and order independence, cycle, depth and node bounds with truncated flag, masking payloads).
- PostgreSQL `DocumentFlowEndpointTests` 2/2 and `DocumentFlowIsolationTests` 1/1: executed == expected == passed, 0 failed, 0 skipped. Covered: real chain through the real link service, from either end, depth bounds, 401/403, branch-scoped root 404, field-named 400s, isolation, hostile input, 405, nothing written.

## ACTIVATION BOUNDARY
Permission now: `company.commercialdocs.view` + purchasing/sales view (temporary fail-closed boundary, as the link reads). Optional proposal: `company.commercialdocs.flow`. Routes stay functions only.

## NOT VERIFIED
Masking over HTTP with real data (the service cannot create cross-branch links; masking is proven by stub graphs only).
