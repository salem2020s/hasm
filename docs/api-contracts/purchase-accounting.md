# Purchase accounting mapping API (Phase 3.15 S4a-2)

Base path `/api/v1/company/purchase-accounting`. Authentication: session cookie; the company comes ONLY from the server-side session. All responses are `Cache-Control: no-store`.

**STATUS: INERT.** Drafting, submitting or approving a mapping posts nothing and activates nothing. No application path reads the mapping for a journal, a stock movement or a document approval (S4+ consumers do not exist). There is no delete route and no recreate route.

## Routes and permissions (company scope, held by no preset role)
| Route | Permission |
|---|---|
| `GET /versions`, `GET /effective`, `GET /drafts?status=`, `GET /drafts/{id}` | `company.purchasemappings.view` |
| `POST /drafts` (201, `ETag`, `Location`), `PUT /drafts/{id}`, `POST /drafts/{id}/submit`, `POST /drafts/{id}/cancel` | `company.purchasemappings.configure` |
| `POST /drafts/{id}/approve`, `POST /drafts/{id}/reject` (body `{ "reason": "..." }`) | `company.purchasemappings.approve` |

A caller without the permission gets `403 forbidden` before any body is examined (a bad body never reveals more than a good one). Exception: `400 invalid_if_match` and the canonical-id check (`400 validation_failed`, field `id`) are transport checks answered before the permission check; no data is revealed. View, configure and approve do not imply each other.

## Draft body (strict)
`{ note, grniAccountId, returnClearingAccountId, chargeClearingAccountId, taxes: [{ taxId, recoverability, inputTaxAccountId }] }`. Unknown, duplicate or mistyped fields are refused (`400 validation_failed`, `fields:[{field, code}]`, codes `unknown_field`, `duplicate_field`, `invalid`, `required`, `invalid_json`, `too_many`); content type must be JSON (`415 unsupported_media_type`); the body is limited to 64 KB (`413 payload_too_large`). Ids are guids in `D` format. At most 200 taxes. `recoverability`: 1 fully recoverable (input tax account required), 2 zero-rated/exempt (no account); 3 and 4 are refused with `tax_recoverability_not_supported`.

The service validates every account against the live chart through the single PostgreSQL account rule function of migration 0066 (exists, postable, active, base currency, not inventory, not cash/bank, not party control) and every tax as an active definition; its stable codes are returned as field codes.

## Revisions
Changes use `If-Match: "<revision>"`: missing = `428`, malformed = `400 invalid_if_match`, stale = `412 revision_conflict` (with `currentRevision`). Note: this follows the repository convention, not a `409 stale_revision`.

## Life cycle and errors
draft -> submitted -> approved (creates an immutable, hashed version) or rejected; a draft or submitted mapping may be cancelled. Errors (409): `mapping_draft_not_editable`, `mapping_draft_not_submitted`, `version_conflict`, **`approver_not_independent`** (D-206: the approver is never the creator, last editor or submitter; never weakened). `404 mapping_draft_not_found`, `404 purchase_mapping_not_configured` (`/effective` before any approval). Invalid `status` filter: `400` field `status` (valid: draft, submitted, approved, rejected, cancelled), judged after the permission.

## Responses
Draft: `id, status (name), revision, note, grniAccountId, returnClearingAccountId, chargeClearingAccountId, createdBy, createdAtUtc, lastEditedBy, updatedAtUtc, submittedBy, submittedAtUtc, decidedBy, decidedAtUtc, decisionReason, taxes[]`. Version: `id, version, draftId, note, accounts, createdBy, lastEditedBy, submittedBy, submittedAtUtc, approvedBy, approvedAtUtc, contentHash, taxes[]`.
