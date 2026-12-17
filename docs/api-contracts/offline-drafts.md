# Offline drafts: server contract (Phase 4.7 S0, LB-3)

Update Q-L43 (2026-12-17): the licence rule below follows D-577 (read-only refuses new drafts and edits); the earlier reading "an expired licence never blocks a draft, only approval" is withdrawn.
Status: DRAFT by Local (LB-3), for Cloud review (slice S0, authorization-adjacent). INERT: the endpoint class `OfflineDraftsEndpoints` exists but is NOT mapped; Cloud wires it (REQUEST-001). Nothing below is active.
Sources: `docs/PHASE-4.7.md` (D-048 defaults), D-040, SRS 19.6. Windows desktop behaviour is NOT VERIFIED.

## Principles
- The server decides eligibility (D-048): the client never hard-codes a draft type.
- Only DRAFTS are ever synchronised: an offline draft creates no ledger, stock, counter, Trial row, approval or posting (D-214). Everything past draft stays online.
- Validation is a DRY RUN: it reads, it never writes (no document, event, audit row, counter, stock, ledger or idempotency record).
- Existing permissions only (no new permission code): `commercialdocs.create` (new draft) or `commercialdocs.update` (edit of a server document), plus `purchasing.update` / `sales.update` for those types, all branch scoped as on the online path.
- Authorization is checked before any state is read; a forbidden caller never learns whether a branch, party or document exists.

## GET /api/v1/company/drafts/eligible-types
Allowed for a caller holding commercial view or create on any scope; otherwise `403 forbidden`. `Cache-Control: no-store`.
Response `200`: `{ "types": [ { "docType": "<registered type>", "modes": [1, 2] } ] }`.
The list is the REGISTERED commercial document types (ordinal order) with the modes each accepts (`1` direct, `2` separate). Empty list: the client offers no offline draft.

## POST /api/v1/company/drafts/validate
Body: `{ "input": CommercialDocumentInput, "documentId": guid|null, "baseRevision": long|null }`. `input` is the body of the online create/update (docType, branchId, partyId, currency, documentDate, mode, note, idempotencyKey, lines). `documentId` and `baseRevision` are both set (edit of a server draft, `baseRevision` = revision the offline copy was based on) or both null (new draft).

Response `200`: `{ "accepted": true, "code": "ok" | "draft_key_exists", "replayOfDocumentId": guid|null }`. `draft_key_exists` means the idempotency key already names a document of this creator and type: a real create would replay it (same payload) or refuse it `idempotency_key_reused` (different payload). The dry run never hashes the payload and cannot tell which.

## Refusal and conflict vocabulary
| code | HTTP | meaning |
|---|---|---|
| `ok` | 200 | exactly: the checks below passed (shape, registered type and mode, permission on the branch, branch active, party role, document is a draft at `baseRevision`, key probe). NOT a promise of acceptance: the real create/update stays authoritative and revalidates items, units, accounting period, price/currency rules and Trial/licence limits |
| `forbidden` | 403 | caller lacks the permission on the branch/type |
| `invalid_request` | 400 | shape error; `fields` lists `{field, code}` (codes as the online create) |
| `draft_type_not_eligible` | 400 | docType not registered |
| `draft_sources_unsupported` | 400 | lines carry source references; not revalidated offline (fail-closed) |
| `draft_conflict` | 409 | the server document is at another revision than `baseRevision`; `currentRevision` returned |
| `draft_needs_review` | 409 | the draft references something that changed (branch inactive or missing, no party role) or the document is no longer a draft |
| `draft_license_read_only` | 409 | D-577 (owner decision 2026-12-11, Q-4): the licence is READ-ONLY (expired, unverified, suspended, unentitled version, unlicensed over limit), so a new draft and an edit are refused; the dry run of such a write is refused the same way (returned after the permission check, before any state is read; fail closed: any refusal or failure of the licence gate is this code). At the Trial LIMIT (not read-only) drafts stay allowed; approval is refused there online. Existing drafts are RETAINED, never discarded, and reads (eligible-types, the drafts themselves) are never refused. The client keeps the draft pending and flagged and asks again after a reconnect. The gate is an optional dependency of the service that Cloud registers (D-569: licensing is not activated, so without it no licence state exists to enforce) |
| `draft_key_exists` | 200 | see above |
| `draft_not_found` | 404 | `documentId` names no document (only for a caller holding the update permission company-wide; a branch-scoped caller gets `forbidden`, as the online path) |

## Idempotency (S1 audit result, no migration)
A create replayed with the same (docType, creator, idempotencyKey) and payload returns the original document (`Replayed=true`); another payload is `idempotency_key_reused`. Edits are fenced by `expectedRevision` (`revision_conflict`). Both columns exist; this phase needs no migration.

## Not in this contract
Sync/upload of the draft itself (it uses the existing online create/update), client queue, desktop adapter, eligibility of cash vouchers/transfers/cheques (owner question 4.7-Q1), submit/approve offline (never).
