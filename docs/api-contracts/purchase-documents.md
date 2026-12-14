# Purchase document header and price routes (Phase 3.15 S1 side table, LW-M13 M-D)

Status: authored by LW-M13, NOT wired in `Program.cs` until Cloud calls `AddHasmPurchaseDocuments()` and `MapPurchaseDocumentEndpoints()`. It posts nothing (D-214): no journal, stock, GRNI, payable or cash effect; no cost is read.

The DOCUMENT is created and moved through its life by the existing `/api/v1/company/commercial-documents` routes (`purchase_order` is the only purchase type the production registry registers, D-287). These routes are only the purchase side table: the supplier's own document number/date/reference (the HEADER) and the ENTERED PRICES of the lines. They never create, submit, approve, number or cancel a document and never compute a price on the client's say-so.

## Authorization (inside `PurchaseDocumentManagementService`; company from the session only)
- read: `company.purchasing.view`; header: `company.purchasing.update`; prices: `company.purchasing.update` AND `company.purchasing.pricing.update`. All BRANCH scoped, held by no preset role (grant by role assignment).
- No permission anywhere = `403 forbidden`. A document of another branch, of a non-purchase type, or an unknown id = `404 purchase_document_not_found` (indistinguishable). The permission and the branch are judged BEFORE the body is looked at (a caller who may not write learns nothing from a bad body). Exception: the transport checks `400 invalid_if_match` and, for the `{id}` segment, the canonical-id check (`400 validation_failed`, field `id`) are answered BEFORE the permission check; no data is revealed.
- Responses: `Cache-Control: no-store`; JSON bodies only (`415 unsupported_media_type` otherwise); body limit 64 KB.

## `GET /api/v1/company/purchase-documents/{id}`
`200`, `ETag: "<header revision>"` (`"0"` = no header yet).
```
{ "documentId", "docType", "branchId", "partyId", "currency", "status": <commercial status number>,
  "header": null | { "supplierDocumentNumber", "supplierDocumentDate": "yyyy-MM-dd"|null, "reference", "revision", "createdBy", "createdAtUtc", "updatedBy", "updatedAtUtc" },
  "lines": [ { "lineNo", "itemId", "unitId", "quantity", "currency", "unitPrice", "discountPercent", "expectedDate", "netUnitPrice", "lineNet", "priceSource", "evidenceReference", "snapshotVersion", "snapshotHash", "sealedBy", "sealedAtUtc", "verified", "stale" } ] }
```
Decimals are exact strings (at least one decimal place, invariant culture). `verified` and `stale` are the service's flags: a `stale` price (the draft's line no longer has the item, unit and quantity that were priced) is never evidence.

## `PUT /api/v1/company/purchase-documents/{id}/header`
Body: exactly `supplierDocumentNumber`, `supplierDocumentDate` (`yyyy-MM-dd`), `reference`, all optional (null or absent clears). `If-Match: "<header revision>"` (create = `"0"`). `200` with the new details and the new ETag.
Service rules surface with their codes: `400 validation_failed` fields `supplierDocumentNumber`/`reference`/`supplierDocumentDate` (`supplier_document_number_invalid`, `reference_invalid`, `supplier_document_date_invalid`); `409 document_not_draft`, `409 purchase_type_not_registered` (fail closed: the type is not registered in production), `409 supplier_required`, `409 duplicate_supplier_invoice_number`, `409 concurrent_change`.

## `PUT /api/v1/company/purchase-documents/{id}/prices`
Body: `{ "lines": [ { "lineNo", "unitPrice", "discountPercent", "expectedDate", "evidenceReference" } ] }` naming EVERY line of the document once. `unitPrice`/`discountPercent` are JSON numbers or plain decimal strings (no exponent). The client sends NO net, total, tax or cost: **any other field is refused** (`400`, `unknown_field`, field `lines[0].netUnitPrice` and so on), never ignored. The server computes and seals the net unit price and line net with the company's pricing decimals (`purchase-pricing-snapshot-v1`). The header must exist first (`409 purchase_header_required`). `If-Match` is the header revision; a successful call advances it by one. Codes: `lines_mismatch`, `duplicate_line`, `required`, `evidence_reference_invalid`, `expected_date_not_allowed` (purchase orders only), plus the 409s above.

## Revision fence (repo convention, differs from the brief's wording)
Missing `If-Match` = `428 precondition_required`; malformed = `400 invalid_if_match`; stale = `412 revision_conflict` with `currentRevision`. (The brief named `409 stale_revision`; the existing routes and the management service use 412 `revision_conflict`, which these routes follow exactly like `CommercialAccountingEndpoints`.) A request is not replayed idempotently: repeating a successful `If-Match` is stale.

## Strict body (all write routes of LW-M13)
Not an object, empty, broken or over-deep JSON = `400` (`invalid`, `required`, `invalid_json`); an unknown or case-variant property = `unknown_field`; a repeated property = `duplicate_field`; a wrong JSON type or date = `invalid`. Field names put in a response are limited to a safe pattern (otherwise `body`).

## Errors
401 `unauthenticated`, 409 `company_not_selected`, 403 `forbidden`, 404 `purchase_document_not_found`, 400 `validation_failed` / `invalid_if_match`, 413 oversized, 415, 428, 412, 409 as above, 405 for any other method (no DELETE, no POST).
