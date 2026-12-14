# Sales documents header API (Phase 3.16 S1)

Base path `/api/v1/company/sales-documents`. Session cookie; the company comes ONLY from the server-side session. All responses are `Cache-Control: no-store`.

**STATUS: INERT.** No sales document type (`quotation`, `sales_order`, `delivery_note`, `sales_invoice`, `sales_return`) is registered in production (`CommercialEndpoints`, `docs/PHASE-3.16.md`). Until a later slice activates one, EVERY id answers `404 sales_document_not_found`. Activation is not part of this contract. The routes never create, approve, number, price, value or post a document; the document itself is created by the commercial-documents routes.

## Routes
| Route | Permission (branch scope of the document's branch) |
|---|---|
| `GET /{id}` | `company.sales.view` |
| `PUT /{id}/header` | `company.sales.update` |

No preset role holds either code. A caller who holds the permission nowhere gets `403 forbidden` before the company database is asked (except the transport checks `400 invalid_if_match` and the canonical-id check, `400 validation_failed` field `id`, which come first and reveal no data). Known difference (L-3): for a stored document of a sales type not registered in the host, GET answers `404 sales_document_not_found` while PUT answers `409 sales_type_not_registered`; no such document exists in production. A document of a branch the caller does not hold, of another type, or an unknown id all answer `404 sales_document_not_found`. View does not imply update and vice versa. No delete, create or list route. The GET also fails closed on the REGISTRY: a stored document whose sales type the host does not register answers `404 sales_document_not_found` (the write path refuses it with `409 sales_type_not_registered`). The `{id}` segment must be the canonical 36-character form; braces, parentheses and the 32-digit form answer `400 validation_failed` field `id` (same rule on the purchase-document and purchase-accounting routes).

## Header body (strict)
`{ reference, customerReference, representativeId }`, all optional (null clears). Unknown, duplicate or mistyped fields (including any price, total or cost) are refused: `400 validation_failed` with `fields:[{field, code}]` (`unknown_field`, `duplicate_field`, `invalid`, `required`, `invalid_json`). `representativeId` is a guid in `D` format. JSON content type required (`415`), body at most 64 KB (`413 payload_too_large`). Service limits (texts, representative) surface as `400 validation_failed` or `409 representative_inactive_or_unknown`, `customer_required`, `sales_type_not_registered`, `document_not_draft`.

## Revisions
`If-Match: "<header revision>"` (0 = no header yet): missing `428`, malformed `400 invalid_if_match`, stale `412 revision_conflict` (with `currentRevision`). `GET` returns `ETag` = header revision. (Repository convention, not `409 stale_revision`.)

## Response
`{ documentId, docType, branchId, partyId, currency, status, header: null | { reference, customerReference, representativeId, revision, createdBy, createdAtUtc, updatedBy, updatedAtUtc } }`.
