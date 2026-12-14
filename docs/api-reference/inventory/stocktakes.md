# Stocktakes (`/api/v1/company/stocktakes`)

Status: WIRED (`MapStocktakeEndpoints`, `src/backend/Hasm.Api/Company/StocktakeEndpoints.cs:33-46`). Shared behaviour: [CONVENTIONS](../CONVENTIONS.md). Warehouse-scoped. Adjustment generation (`POST /api/v1/company/stocktakes/{id}/adjustment`) is documented in [stock-posting-and-adjustments](stock-posting-and-adjustments.md).

## Routes
| METHOD | Path | Permission and scope | Success | Errors | Notes |
|---|---|---|---|---|---|
| GET | /api/v1/company/stocktakes/capabilities | stocktake permissions held (reported as booleans) | 200 capabilities | 401 | service `StocktakeService.cs:728-732` |
| GET | /api/v1/company/stocktakes/warehouses | `company.stocktake.view` and `company.stockdocs.create` (per warehouse) | 200 warehouses list | 403 | service `:731` |
| GET | /api/v1/company/stocktakes/items | stocktake permissions | 200 items list | 403 | endpoint `:36`; exact check NOT RE-VERIFIED |
| GET | /api/v1/company/stocktakes | `company.stocktake.view` (warehouse scope) | 200 `{total,stocktakes[]}` | 403 | query `status,warehouseId,from,to,search,offset(default 0),limit(default 50)` (`:103-107`) |
| POST | /api/v1/company/stocktakes | `company.stocktake.create` (the warehouse) | 201 stocktake + ETag | 400, 403, 409 | body limit 1 MiB (`:27`; service `:778`) |
| GET | /api/v1/company/stocktakes/{id} | `company.stocktake.view` (the warehouse) | 200 stocktake + ETag | 403, 404 | service `:769`, `:785` |
| PUT | /api/v1/company/stocktakes/{id} | `company.stocktake.update` | 200 stocktake + ETag | 400, 403, 404, 409, 412, 428 | `If-Match` (service `:790`) |
| POST | /api/v1/company/stocktakes/{id}/generate-sheet | `company.stocktake.update` | 200 stocktake + ETag | 400, 403, 404, 409, 412, 428 | body `StocktakeSheetInput`, 1 MiB (`:41`; service `:793`) |
| POST | /api/v1/company/stocktakes/{id}/submit | `company.stocktake.submit` | 200 stocktake + ETag | 400 invalid_if_match, 403, 404, 409, 412, 428 | `:42`; service `:796` |
| POST | /api/v1/company/stocktakes/{id}/withdraw | `company.stocktake.update` | 200 stocktake + ETag | 400, 403, 404, 409, 412, 428 | `:43`; service `:799` |
| POST | /api/v1/company/stocktakes/{id}/approve | `company.stocktake.approve` (the warehouse) | 200 stocktake + ETag | 400, 403, 404, 409, 412, 428 | `:44`; service `:812`, `:820` |
| POST | /api/v1/company/stocktakes/{id}/reject | `company.stocktake.approve` | 200 stocktake + ETag | 400, 403, 404, 409, 412, 428 | body `{note}` (`:45`; service `:823`) |
| POST | /api/v1/company/stocktakes/{id}/cancel | `company.stocktake.cancel` | 200 stocktake + ETag | 400, 403, 404, 409, 412, 428 | body `{reason}` (`:46`; service `:826`) |

## Notes
Actions use `Act` with `If-Match` syntax checked first (`400 invalid_if_match`, `StocktakeEndpoints.cs:137`, `:145`). A stocktake of an unviewable warehouse answers like an unknown id (service `:769`).

## Sources
- `src/backend/Hasm.Api/Company/StocktakeEndpoints.cs:27-146`
- `src/backend/Hasm.Infrastructure/Inventory/StocktakeService.cs:719-826`
- `src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs:346-351`
