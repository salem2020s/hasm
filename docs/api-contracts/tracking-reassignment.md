# Contract: tracking reassignment document (Phase 3.8C S4b wiring; D-485 = OQ-7 option (a))

Status: wired (services `TrackingReassignmentService` and `TrackingReassignmentManagementService`, migration 0061 and the audit events 1194 to 1199 were already on `main`; this adds the HTTP surface only). No migration. A reassignment is QUANTITY-ONLY: it moves quantity between two lots of one item in one warehouse, posts NO cost entry and NO journal and changes no cost position (the cost digest is byte-identical before and after). Tracking-only rows are appended on approval.

Source: `src/backend/Hasm.Api/Company/TrackingReassignmentEndpoints.cs`. DI in `AddHasmStockTracking`, routes mapped by `MapStockTrackingEndpoints` (no extra `Program.cs` line). Base path `/api/v1/company/stock-tracking/reassignments`.

## Authorization
Company-wide, privileged permissions, in NO preset role (a role must be created and granted explicitly), checked by `TrackingReassignmentManagementService` before anything else:

| Call | Permission |
|---|---|
| GET list, GET one | `company.stockreassignment.view` |
| POST create, PUT edit, POST cancel | `company.stockreassignment.create` |
| POST submit | `company.stockreassignment.submit` |
| POST approve, POST reject | `company.stockreassignment.approve` |

The company comes only from the server session (a `companyId` parameter changes nothing). No permission: `403 forbidden`, nothing written. Unauthenticated: `401`. Responses are `no-store`; state changes pass the anti-CSRF middleware.

Maker-checker (unchanged, enforced by the service and repeated by the database): the approver of an approve or reject must differ from the creator, the last editor and the submitter (`409 self_approval_not_allowed`). Approval and posting are one act.

## Gate
While the per-company tracked-posting gate is OFF (its default; nothing in this API switches it) create, edit, submit and approve are refused with `409 reassignment_tracking_not_active` and write nothing. Cancel and reject move nothing and do not check the gate.

## Document shape
`{ id, status (1 draft, 2 submitted, 3 posted, 4 rejected, 5 cancelled), statusName, number, warehouseId, documentDate "yyyy-MM-dd", reference, reason, revision, createdBy, lastEditedBy, submittedBy, decidedBy, decidedAtUtc, decisionNote, cancelReason, lines: [ { lineNo, itemId, itemCode, fromLot, toLot, quantity } ] }`. Every single-document response carries the revision as `ETag: "n"`.

## Routes
- `POST /` body (max 64 KB): `{ warehouseId, documentDate, reference?, reason (mandatory), lines: [ { itemId, fromLot, toLot, quantity (base unit, > 0) } ] (1..100) }` -> `201` + `Location` + document.
- `PUT /{id}` body (max 4 KB): `{ reference?, reason }`, `If-Match` = revision. Draft only; lines, warehouse and date are never edited (cancel and create anew).
- `POST /{id}/submit`, `POST /{id}/approve`: no body, `If-Match` required. Approve posts the quantities (one audit event 1197).
- `POST /{id}/cancel` body `{ reason }`; `POST /{id}/reject` body `{ note }`; `If-Match` required.
- `GET /{id}` -> document; `GET /?status=1..5&skip&take` -> `{ items: [document] }` newest first (take 1..200, default 50). A `status` outside 1..5 and a `skip` or `take` that is not an unsigned integer (including a negative one) is `400 invalid_value`, never dropped; an unsigned `take` outside 1..200 (0 or above 200) is CLAMPED by the service to 1..200, not refused.

## Refusals (stable codes, both locales in `messages.stock.ts`)
- `400 invalid_if_match` (malformed header); `400 validation_failed` with `fields[]` (`required`, `too_long`, `invalid_characters`, `invalid_quantity`, `too_many_lines`, and the field codes `warehouse_not_found` (field `warehouseId`) and `item_not_found` (field `lines[i].itemId`)); malformed JSON is a framework `400`. Unknown JSON members are ignored (the same binding as the expiry correction).
- `403 forbidden`; `404 reassignment_not_found`.
- `409`: `reassignment_tracking_not_active`, `invalid_status`, `self_approval_not_allowed`, `lot_not_found` (with `fields[]` naming `lines[i].fromLot|toLot`), `lot_quantity_insufficient`, `lot_expired`, `reassignment_same_lot`, `reassignment_item_not_lot_tracked`, `reassignment_item_serial_not_supported`, `warehouse_inactive`, `branch_inactive`, and the closed-fiscal-period refusals of the period gate.
- `412 revision_conflict` (+ `currentRevision`); `428 precondition_required` (no `If-Match`).

## Not included
No UI (Codex). Serial reassignment is not supported (`reassignment_item_serial_not_supported`). Reservations are a separate, migration-bound slice (`docs/PHASE-3.8C-RESERVATIONS-CONTRACT.md`).
