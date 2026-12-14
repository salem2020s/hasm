# LW-M14 ERRORCODES-REQUEST

Stable error-code strings used by the new routes. Most are the shared existing ones (`validation_failed`, `forbidden`, `not_found`, `export_too_large`, `unauthorized`); read the endpoint files for the exact list before adding to `errorCodes.test.ts`. New strings introduced by this package (search `Lw14Http.Bad` / `ConfigResult.Fail` literals in the new endpoint and service files):

- `partial_scope` (a NOTICE code in the tracking export document, not an HTTP error code; header `X-Hasm-Partial-Scope: true`)
- `concurrent_change` (tracking trace export when the trace total moved between pages)
- `print_document_not_final` is the EXISTING merged code (M-C reuses it).
- Surfaced unchanged from existing services: the tracking-disabled refusal of `TrackingBalanceManagementService`, the allocation refusal codes of `AllocationSuggester`/`AllocationService`.

If Cloud's code scan finds a string not in this list, it comes from an existing service and is already registered.
