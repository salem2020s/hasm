# ERROR CODES REQUEST (`errorCodes.test.ts`, Cloud-owned)

New stable `error` strings introduced at the HTTP layer by this package (check against the existing list; skip those already present):

- `template_not_found` (M-B, 404)
- `payload_too_large` (413) and `unsupported_media_type` (415) from `StrictJson.ToResult` (M-D, M-E, M-F) if not already present
- `invalid_if_match` (400) is the existing repo code
- `validation_failed` fields codes (not top-level errors): `unknown_field`, `duplicate_field`, `invalid`, `required`, `invalid_json`, `too_many` (body parsers); M-C `account_not_found`, `too_many`, `duplicate`, `required` on `accountIds`

Service codes surfaced unchanged (already existing in the services): `forbidden`, `purchase_document_not_found`, `purchase_header_required`, `sales_document_not_found`, `mapping_draft_not_found`, `mapping_draft_not_editable`, `mapping_draft_not_submitted`, `approver_not_independent`, `purchase_mapping_not_configured`, `revision_conflict`, `version_conflict`, `representative_inactive_or_unknown`, `customer_required`, `document_not_draft`, `sales_type_not_registered`.
