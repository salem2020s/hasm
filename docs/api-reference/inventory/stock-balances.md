# Stock balances and inventory reports (`/api/v1/company/stock-balances`)

Status: WIRED (`MapStockBalanceEndpoints`, `src/backend/Hasm.Api/Company/StockBalanceEndpoints.cs:26-35`). Shared behaviour: [CONVENTIONS](../CONVENTIONS.md). Read-only. `company.stockbalance.view` is warehouse-scoped and applied inside every query before paging and totals (`:20-23`). Related contract: `docs/api-contracts/stock-valuation-export.md`.

## Routes
| METHOD | Path | Permission and scope | Success | Errors | Notes |
|---|---|---|---|---|---|
| GET | /api/v1/company/stock-balances | `company.stockbalance.view` (per warehouse) | 200 `{balances[],total,totalValue,asOf,offset,limit}` | 400 validation_failed (invalid_date, invalid_guid), 400 invalid_request (paging), 403 | query `asOf,itemId,groupId,warehouseId,search,includeZero(true),offset,limit`; default limit 50, max 200 (`:55-66`) |
| GET | /api/v1/company/stock-balances/warehouses | `company.stockbalance.view` (warehouses where held) | 200 `{warehouses[]}` | 403 | `:41-46`; service `StockBalance.cs:373` |
| GET | /api/v1/company/stock-balances/items | `company.stockbalance.view` | 200 `{items[]{id,code,nameAr,nameEn}}` | 403 | query `search` (`:48-53`) |
| GET | /api/v1/company/stock-balances/movement | `company.stockbalance.view`; `company.stockbalance.export` additionally when `format` is not json (per warehouse) | 200 movement JSON, or a file for `format=csv\|xlsx\|pdf` | 400 validation_failed (from/to required or invalid_date, invalid_guid), 400 invalid_request, 403, 429 export_rate_limited, 429 export_busy | `from` and `to` required; paging validated even for export (ignored for export); default limit 50, max 200 (`:68-97`; service `:410`) |
| GET | /api/v1/company/stock-balances/ledger | `company.stockbalance.view` (the warehouse) | 200 `{itemId,warehouseId,openingQuantity,openingValue,closingQuantity,closingValue,total,offset,limit,rows[]}` | 400 validation_failed (itemId, warehouseId required; invalid_date), 400 invalid_request, 403 | default limit 100, max 500 (`:99-112`) |
| GET | /api/v1/company/stock-balances/reconciliation | `company.stockbalance.view` (see note) | 200 `{asOf,costingValue,ledgerValue,difference,accounts[]}` | 400 validation_failed asOf required or invalid_date, 403 | `:114-122` |

## Notes
- Dates are `yyyy-MM-dd` only (`:37`). A mistyped filter id is refused, never dropped (`:61`).
- Quantity, value and cost fields are .NET `decimal` members of the view records (`StockBalance.cs:24-63`: `Quantity`, `Value`, `AverageUnitCost`, `OpeningQuantity`, `Amount`, `LedgerValue`, ...). The ledger route writes them straight into an anonymous object (`StockBalanceEndpoints.cs:111`), so they are emitted as JSON NUMBERS, not strings. The same applies to the other routes that return the records without conversion (the balance and movement routes were not each re-read for a conversion). A client must not round them in binary floating point.
- `reconciliation` (it compares costing with the General Ledger) is stricter than the other routes: it answers 403 unless the caller holds `company.stockbalance.view` on EVERY warehouse of the company (`visible.Count != all.Count`, or no warehouse at all, is `Denied`; `StockBalance.cs:429-433`). A caller with only some warehouses never sees a company-wide difference.
- Enums in the rows: `Method` (costing method) and ledger `Kind`/`Direction` are integers; their meaning tables were NOT re-verified here.
- There is no request body on this group: every input is a query parameter listed in the routes table.
- Export mechanics (admission control, `Retry-After`, `lang`) are as in [ledger reports](../ledger/reports.md).

## Sources
- `src/backend/Hasm.Api/Company/StockBalanceEndpoints.cs:20-123`
- `src/backend/Hasm.Infrastructure/Inventory/StockBalance.cs:365-410`
- `src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs:334-335`
