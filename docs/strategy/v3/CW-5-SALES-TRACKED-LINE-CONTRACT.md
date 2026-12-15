# CW-5: sales tracked-line (lot / serial / expiry) contract (documentation only)

Date 2026-12-15. Status: CONTRACT TEXT for Local's N-11(a) / T-SAL-004, awaiting independent review before Local codes against it. Documentation only: no route, no migration, no SQL, no permission code, no activation. Matrix row: `docs/strategy/v3/CLOUD-V3-DEPENDENCY-RESOLUTION-MATRIX-2026-12-15.md` (N-11a, CW-5).

## 1. Scope and authority (nothing here is new policy)
* Scope: tracked-item sales, deliveries and returns are Release 1 (owner decision D3, D-634; confirmed D-640 item 1: D3 supersedes the Q-S9 exclusion; the D-530 / T-SAL-004 refusal is an INTERIM safeguard until implementation and validation are complete; Q-SAL-004 ACCEPTED-CONDITIONAL). Q-SAL-001 defaults otherwise stay (cash/mixed refused until D-214).
* Rules come only from D-256 (CQ-3 to CQ-7, CQ-10, CQ-11, CQ-13, CQ-17 and the owner interpretations), D-479 (issue naming), D-481 (expired dispatch), D-482/D-488 (gate and activation), D-203 (return lineage) and Q-INV-003. Wire vocabulary is mirrored from the existing stock-document tracking contract (`docs/COORDINATION.md` section (i)), `docs/api-contracts/tracking-reassignment.md` and `TrackedReturnRule.cs`.
* This is a scope decision, NOT activation: tracked posting stays behind the per-company gate (default OFF, activated offline per D-482/D-488). With the gate OFF every tracked sales line keeps `tracked_item_not_supported_yet`.

## 2. Line shape (outflow: sales invoice / delivery note)
A sales document line of a TRACKED item (item flags `isLot`, `isSerial`, `hasExpiry`, server-owned, never inferred by the client) carries `tracking`, the same array and element shapes as the stock-document issue line (D-479):
* `tracking`: required and non-empty for a tracked item; absent or empty for an untracked item (else `tracking_not_allowed`).
* lot row: `{ "lotCode": string, "baseQuantity": decimal }`; an expiry-only item names its date batch by `{ "expiryDate": "yyyy-MM-dd", "baseQuantity": decimal }` alone (CQ-8).
* serial row: `{ "serial": string }` (quantity is one).
* A row only NAMES an existing lot or serial; `expiryDate` / `manufacturingDate` on a lot or serial row of a lot/serial item are refused `tracking_not_allowed` (D-479 (1)). The server NEVER picks a lot or serial (CQ-7, D-490); no FEFO/FIFO auto-allocation exists.
* Rows add up to the line's base quantity exactly (else `tracking_incomplete`); the server converts the line unit. The rows belong to the document revision; edits after approval follow the existing re-approval rules.
* Costing: lots and serials are tracking dimensions only under the two approved costing methods; no specific-identification costing, no cost entry from tracking (CQ-10, CQ-11, T5). Goods whose treatment the model cannot represent are unsupported and fail closed.

## 3. Return line (sales return / credit against a prior dispatch)
Mirrors `TrackedReturnRule` (D-203 / CQ-13, Q-INV-003): the return line NAMES the lot or serial dispatched to THAT customer on the original document (lineage preserved; the server never picks). Refusals: `tracking_lineage_required` (no identifier, or no matching dispatch fact), `tracked_unit_not_dispatched_to_customer`, `quantity_exceeds_dispatched` (more than dispatched minus already returned), `serial_quantity_must_be_one`, `quantity_not_positive`. Disposition: a return after the expiry date (return date after expiry; the expiry day itself is in date) is accepted ONLY as NotSaleable and never re-enters saleable inventory; a physical quarantine-receipt workflow needs its own reviewed rules (D-256 CQ-13) and is NOT part of this contract.

## 4. Posting-time refusals (HTTP 409, field path `lines[n].tracking[m]`)
Existing codes only: `lot_not_found`, `lot_quantity_insufficient` (guarded UPDATE, `quantity >= requested`), `serial_not_found`, `serial_not_in_warehouse`, `serial_duplicate`, `lot_expired` and `serial_expired` (expiry on or before the OPERATIVE date, the later of document effective date and posting date, D-481; no override of any kind, CQ-4/CQ-5), `tracking_position_mismatch` (legacy untracked stock in the position), `insufficient_stock` (engine refuses first when the whole position is short), `lot_attribute_mismatch` (contradictory lot attributes are rejected, never silently replaced, CQ-17), `tracked_item_not_supported_yet` (gate OFF or an unsupported composition). The whole posting transaction rolls back; nothing partial is written. Reversal of a tracked sales posting follows the existing reversal rules (`tracking_lot_consumed`, `tracking_serial_moved`).

## 5. Read side
Document responses return the same `tracking` array per line plus `isLot`, `isSerial`, `hasExpiry`; expiry state (`valid | expiring_soon | expired`) is derived by the server on read (`company.stocktracking.view`, privileged, no preset) and the UI mirrors it, never recomputes it. Traceability uses the existing `/api/v1/company/stock-tracking/trace/*` reads (no new route here).

## 6. Permissions, audit, invariants
No new permission or audit code is defined here: sales documents keep `company.sales.*`; stock effects keep the stock-document posting permissions; Trial/paid limits, RBAC, company scope, branch scope and audit apply unchanged on Web and Tauri. Accounting posting of sales stays behind D-214 and independent financial approval; this contract adds no journal rule.

## 7. Open points (owner questions; evidence consulted)
Register consulted first: Q-SAL-001, Q-SAL-004, D-256, D-479, D-481, D-490, D-640 (answer register: no resolved question is re-asked).
* OQ-CW5-1: Which route family carries the tracked sales line? `sales-documents.md` is header-only (`PUT /{id}/header`), and the document lines are created by the commercial-documents routes. The owner/lead has not recorded whether sales lines get the `tracking` array through those commercial-document routes. This is a routine technical decision (D-048), NOT an owner question: proposal is that the commercial-documents line DTO carries `tracking` identically to the stock-document line; the lead records it in `docs/DECISIONS.md` before Local codes.
* OQ-CW5-2 (owner, accounting): Returned tracked goods that are NotSaleable: where the quantity sits and how it is valued is not approved (CQ-13 says a quarantine-receipt workflow needs its own reviewed rules). Until decided, a NotSaleable tracked return stays fail-closed (`tracked_item_not_supported_yet`) at posting. Evidence: D-256 CQ-13, Q-INV-003, TrackedReturnRule.cs (disposition only, posts nothing).
* OQ-CW5-3 (owner, accounting): Expiry-disposal account mapping (CQ-16) is required before any expiry-loss posting; not needed for dispatch, only for disposal. Out of scope here; no sales-line field is defined for it.
* Reservations are separate (D-257, `docs/PHASE-3.8C-RESERVATIONS-CONTRACT.md`): no reservation field on sales tracked lines.
* NOT VERIFIED: that every refusal code above is emitted by the sales path today (only `TrackedReturnRule` exists as tracked sales code); Local must test each against the implementation.
