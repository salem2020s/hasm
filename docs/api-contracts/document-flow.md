# Document flow (Phase 3.13, LW-M14 M-I)

Status: IMPLEMENTED as a function; NOT WIRED (Cloud calls `AddHasmDocumentFlow()` after the commercial setup and `MapDocumentFlowEndpoints()`); NOT OPERATIONAL. In production only the registered types exist (today purchase orders); the tests use the test composition.

## GET /api/v1/company/commercial-documents/{id}/flow?depth=
READ ONLY. The connected chain of one document through the existing links (kinds `fulfils`, `invoices`, `returns`, `amends`), followed in both directions. `depth` 0..8 (default 4). Company only from the session; `Cache-Control: no-store`; unknown or repeated parameters and a malformed id are `400 validation_failed` with the field.

Authorization (rules of the document link reads): `company.commercialdocs.view` on the document's branch, plus the purchasing view (purchase types) or the sales view (sales types) of that branch. A caller who holds the view nowhere gets `403`; a root the caller may not view, or that does not exist, is `404 commercial_document_not_found` (indistinguishable). Permissions are read once per call.

## Result
`rootId`, `maxDepth`, `maxNodes` (300), `truncated`, `hiddenNodes`, `nodes`, `edges`.
- Walk: breadth first, neighbours in link id order, cycle safe. Hard bounds: depth 8 and 300 nodes; `truncated: true` when a bound stopped the walk (a node beyond the bound was not added). Deterministic order: nodes by depth, then document date, number, id; edges by source document, line, target document, line, kind; masked edges last.
- Visible node: `{hidden:false, depth, id, docType, officialNumber, status, documentDate, partyId}`.
- Hidden node (the caller may not view it): `{hidden:true, depth}` only: no id, type, number, party or amount. It is NOT expanded, so its other links stay unseen. Counted in `hiddenNodes`.
- Visible edge: `{hidden:false, kind, fromId, fromLineNo, toId, toLineNo, quantity}` (quantity an exact decimal string).
- Masked edge (either endpoint hidden): `{hidden:true, visibleId}` only: no kind, quantity, line numbers or hidden id.

## Notes
- The link service only creates links inside one branch, so a hidden node is possible only through a type gate (purchase or sales view missing) or data written outside the service; masking and bounds are verified with stub graphs (unit tests), the real chain (order, deliveries, invoice, return) and the root rule over HTTP.
- Nothing is written.

## Errors
`401`; `403 forbidden`; `400 validation_failed {fields}` (`depth`, `id`, unknown parameter); `404 commercial_document_not_found`.

## ACTIVATION BOUNDARY
Permissions used now: `company.commercialdocs.view` (+ purchasing/sales view per type): a temporary fail-closed boundary, the same as the link reads. No new code is strictly needed; a separate `company.commercialdocs.flow` could be proposed only if the owner wants the chain view controlled apart from the document view. Routes stay functions only until Cloud wires them.
