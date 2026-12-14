# Contract: stock valuation export (Phase 3.8E, LW-M1/P1)

Status: service delivered, endpoint NOT wired yet (see docs/evidence/lw-m1/NEEDS.md N-1). The on-screen valuation already exists: `GET /api/v1/company/stock-balances?asOf=yyyy-MM-dd` (3.8A).

## Intended endpoint
`GET /api/v1/company/stock-balances?asOf=yyyy-MM-dd&format=csv|xlsx|pdf&lang=ar|en` (same filters as the screen: item, group, warehouse, search, includeZero), through the shared export service (audited, `ExportGate`, row limits `MaxExportRows`/`MaxPdfRows`: refusal `409 export_too_large` before any file, `429 export_busy|export_rate_limited`).

## Authorization
Per warehouse: `company.stockbalance.view` AND `company.stockbalance.export` (existing codes, in no preset). No warehouse holding both: `403 forbidden`. A requested warehouse not allowed is not disclosed (empty result).

## Document (`reportId = stock-valuation`)
Columns: itemCode, itemNameAr, itemNameEn, warehouseCode, warehouseNameAr*, warehouseNameEn*, unit, quantity, averageUnitCost, value (`*` not default). Types `Exact` (no rounding). One detail row per item and warehouse, ordered by item code then warehouse code, then one `Total` row carrying only `value` (quantities of different base units are never summed). `rowCount = rows + 1`.
Header: As of (date or `current`). Filters summary: `asOf=...`.

## Not included (blocked, see readiness note)
Selling price, moving average, last purchase price columns; cost-of-sales activation.
