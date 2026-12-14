# Contract: stock valuation export (Phase 3.8E, LW-M1/P1 service, LW-M6/P2 endpoint)

Status: WIRED. The on-screen valuation stays `GET /api/v1/company/stock-balances?asOf=yyyy-MM-dd` (3.8A, unchanged).

## Endpoint
`GET /api/v1/company/stock-balances/valuation?format=csv|xlsx|pdf&asOf=yyyy-MM-dd&itemId=&groupId=&warehouseId=&search=&includeZero=&columns=&lang=ar|en`

Deviation from the earlier intention (`format=` on `/stock-balances`): a NEW route, because `StockBalanceEndpoints.cs` is outside the write scope of LW-M6. `format` is REQUIRED (`csv`, `xlsx`, `pdf`); without it `400 format_required` (use `GET /stock-balances` for the screen). The route is read-only, non-posting, `no-store`; the company comes only from the session; an unknown query parameter is `400 invalid_request`; `search` at most 100 characters; ids must be non-empty guids.

Order of checks: 401 -> 409 `company_not_selected` -> permission held anywhere (403, BEFORE parameters) -> parameters (400) -> the service authorizes per warehouse inside the query. Shared export service: audit record per file, `429 export_busy|export_rate_limited` (Retry-After), `409 export_too_large` before any file (limits `MaxExportRows`, `MaxPdfRows`), `400 unsupported_format|invalid_columns`.

## Authorization
Per warehouse: `company.stockbalance.view` AND `company.stockbalance.export` (existing codes, in no preset; the Administrator preset is refused). A warehouse the caller does not hold both for is absent from the result; asking for it by `warehouseId` yields only the (zero) total row, never a refusal that discloses it. No warehouse holding both: `403 forbidden`.

## File
File name `stock-valuation-<asOf|current>.<ext>`. `reportId = stock-valuation`. Columns: itemCode, itemNameAr, itemNameEn, warehouseCode, warehouseNameAr*, warehouseNameEn*, unit, quantity, averageUnitCost, value (`*` not default). Types `Exact` (no rounding). One detail row per item and warehouse ordered by item code then warehouse code, then one `Total` row carrying only `value` (quantities of different base units are never summed). Count, total and all rows come from ONE repeatable-read snapshot, so the Total equals the sum of the rows. Header: As of (date or `current`).

## Not included (blocked, see readiness note)
Selling price, moving average, last purchase price columns (owner decision OR-21/P1-14 open); cost-of-sales activation.
