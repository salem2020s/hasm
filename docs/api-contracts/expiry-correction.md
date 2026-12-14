# Contract: privileged expiry correction (Phase 3.8C S3b wiring; D-256 CQ-5/CQ-17, D-483)

Status: wired (service `ExpiryCorrectionService` and migration 0059 were already on `main`; this adds the HTTP surface only). No migration, no posting, no cost effect: a correction is a new append-only row of the correction register plus one business audit event (code 1192). The lot and serial registers never change; every expiry decision reads the effective date (latest correction, else the register date). A correction that makes stock valid again is the only way expired stock can be dispatched again (no dispatch override exists); one that makes stock expired refuses its dispatch from then on.

Source: `src/backend/Hasm.Api/Company/ExpiryCorrectionEndpoints.cs`. DI registered in `AddHasmStockTracking`, routes mapped by `MapStockTrackingEndpoints` (no extra `Program.cs` line).

## Authorization
Both calls need the company-wide permission `company.stockexpiry.correct` (privileged, in NO preset role, not implied by `company.stocktracking.view` or `.configure`). The company comes only from the server session (a `companyId` parameter changes nothing). Without the permission: `403 forbidden`, nothing written. Unauthenticated: `401`. Responses are `no-store`.

## POST /api/v1/company/stock-tracking/expiry-corrections/
Body (max 4 KB): `{ "itemId": guid, "lotCode": "A" | "serial": "S-1" (exactly one), "newExpiry": "yyyy-MM-dd", "reason": string (1..500, no control characters), "expectedExpiry": "yyyy-MM-dd" (optional: the effective date the caller saw) }`.
Success `201`: `{ id, seq, itemId, itemCode, lotCode, serial, oldExpiry, newExpiry, reason, correctedBy, createdAtUtc }` (`oldExpiry` is the effective date before the correction).
Refusals (stable codes, both locales in `messages.stock.ts`):
- `400 validation_failed` with `fields[]`: `itemId required`, `lotCode|serial lot_or_serial_required`, `newExpiry required`, `reason required|too_long|invalid_characters`; an unparsable date or malformed JSON is a framework `400`.
- `404`: `item_not_found`, `lot_not_found`, `serial_not_found`.
- `409`: `expiry_correction_item_not_expiry`, `expiry_correction_no_expiry`, `expiry_correction_unchanged`, `expiry_correction_stale` (the effective date differs from `expectedExpiry`, or a concurrent correction of the same target committed first), `expiry_correction_before_manufacture`.

## GET /api/v1/company/stock-tracking/expiry-corrections/?itemId=guid[&lotCode=..|&serial=..]
The correction history of an item (optionally of one lot or serial), oldest first: `{ items: [ same shape as above ] }`. `itemId` is required (`400 validation_failed`/`required`); a mistyped `itemId` is `400 invalid_value`, never dropped. Same permission as the POST.

## Not included
No UI (Codex). The balance read already shows the effective date (`expiresOn`), the register date (`registeredExpiresOn`) and `expiryCorrected`.
