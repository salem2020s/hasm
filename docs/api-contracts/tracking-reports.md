# Tracking reports and expiry register (Phase 3.8C, LW-M14 M-G)

Status: IMPLEMENTED as functions; NOT WIRED (Cloud calls `AddHasmTrackingReports()` after `AddHasmStockTracking()` and `MapTrackingReportEndpoints()`); NOT OPERATIONAL. Tracking itself stays behind its per-company gate (default OFF, activated only by the offline Admin tool).

READ ONLY. Nothing is posted, reassigned, corrected or activated. Company only from the session; `Cache-Control: no-store`; unknown or repeated query parameters are `400 validation_failed` with the field; permission is checked before validation (403 precedes 400).

## Routes (`/api/v1/company/stock-tracking/reports`)
| Route | Query | Content |
|---|---|---|
| `GET /balances` | `itemId`, `warehouseId`, `kind=lot\|serial`, `state=valid\|expiring_soon\|expired`, `asOf=yyyy-MM-dd`, `skip`, `take` (1..200, default 50), `format`, `columns`, `lang` | the lot/serial balance rows of the existing read, ordered item, warehouse, kind, expiry, lot, serial |
| `GET /expiry-register` | same | the SAME rows restricted to those with an effective expiry date, ordered by expiry date first; without `state` it is the two non-valid states (`expired`, `expiring_soon`); `state=valid` lists the valid dated rows |
| `GET /trace` | `kind=lot\|serial` (required), `itemId` (required), `lotCode` (lot) or `serial` (serial) (required), `skip`, `take` (1..200), `format`, `columns`, `lang` | every movement of the lot or serial in ledger order (the existing trace) |

`format` is `json` (default), `csv`, `xlsx` or `pdf`. `columns` and `lang` (`en`|`ar`) are refused unless the format is an export.

## No new rule
`expiresOn`, `registeredExpiresOn`, `expiryCorrected`, `state` and `daysToExpiry` are exactly what the balance rows carry: the effective expiry (latest correction) and the state vocabulary `valid | expiring_soon | expired`, derived with the existing `TrackingExpiry` rule, the company window (`expiringSoonDays`) and the operative date (the later of `asOf` and today). The report reader runs the same query as `TrackingBalanceService` in ONE repeatable-read snapshot over a set of warehouses; a test pins that its rows equal the existing service for several filters. `quantity` is an exact decimal string.

## Authorization
- Read (json): `company.stocktracking.view`, company scope, exactly as the existing balance and trace routes. `partialScope` is `false`.
- Export (csv/xlsx/pdf): the view code AND `company.stockbalance.export` per warehouse (existing code; mirrors the stock movement export). Warehouses concerned = the requested `warehouseId`, or every warehouse when none is given, INTERSECTED with the warehouses on which the caller holds the export permission. When anything was excluded the export carries the notice `partial_scope` and the response header `X-Hasm-Partial-Scope: true`. An empty intersection (including a requested warehouse the caller may not export, which is not disclosed) is `403 forbidden`.
- A trace export lists only movements in the caller's exportable warehouses (and hides the serial's current warehouse when not exportable), with the same notice and header.

## Completeness
Exports are complete (no 200-row cap): balances in one snapshot; a trace export pages the existing trace (200 per page, ordered by entry id) and refuses with `409 concurrent_change` if the total changed between pages. More than 50 000 rows is `409 export_too_large` (and the shared exporter's own limits apply: `export_too_large`). Nothing is truncated silently. The export is audited by the shared exporter.

## Tracking gate
The merged read services do not check the activation gate: with tracking OFF there are no lots or serials, so the reports are empty (`total: 0`). No refusal code is invented.

## Errors
`401`; `403 forbidden`; `400 validation_failed {fields}` (`invalid_value`, `required`, `repeated`, `not_applicable`); `404 lot_not_found | serial_not_found`; `409 export_too_large | concurrent_change`.

## ACTIVATION BOUNDARY
Permissions used now: `company.stocktracking.view` (read) and `company.stockbalance.export` (export, warehouse scope): a temporary fail-closed boundary, not a permanent authorization. Proposed for Cloud/owner review: `company.stocktracking.export` (privileged like the view code, warehouse scope). Routes stay functions only until the decision.
