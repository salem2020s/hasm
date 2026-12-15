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

## Request fields (create POST and update PUT; record `StocktakeInput`, validator `StocktakeValidation.TryNormalize`, `StocktakeModel.cs:133-172`)
Errors answer `400 validation_failed` with `fields[{field,code}]`; texts are trimmed and NFC-normalised, empty becomes absent; a missing body gives `body` `required`.

| Field | Create | Update | Limits and codes |
|---|---|---|---|
| `warehouseId` | required GUID (`required`; the empty GUID counts as absent) | optional; a different value gives `immutable` | must exist (`warehouse_not_found`, `StocktakeService.cs:221`) |
| `countDate` | required `yyyy-MM-dd` (`required`) | same | other text gives `invalid_date` |
| `reference` | optional | optional | at most 100 characters (`too_long`), no control characters (`invalid_characters`) |
| `notes` | optional | optional | at most 1000 characters, same codes |
| `lines[]` | optional | optional | at most 2000 (`too_many`) |
| `lines[i].itemId` | required (`required`) | same | no repeat (`duplicate_item`); must exist (`item_not_found`) and be goods (`item_not_stockable`) |
| `lines[i].unitId` | required (`required`) | same | must exist (`unit_not_found`), be defined for the item (`unit_not_defined_for_item`) and active unless it is the base unit (`unit_inactive`) |
| `lines[i].countedQuantity` | optional (null = not yet counted) | same | zero or positive, at most 10 decimals and 18 integer digits (`invalid_quantity`); further quantity errors come from the service (`:309`) |
| `lines[i].reason` | optional | optional | at most 200 characters, no control characters |
| `lines[i].tracking[]` | only for tracked items | same | tracked items are refused unless the tracking gate is on (`tracked_item_not_supported_yet`); on an untracked item `tracking_not_allowed`; a counted tracked line needs rows (`tracking_required`) and the rows must add up exactly to the counted quantity (`tracking_incomplete`); a tracked count is entered in the base unit (`tracked_count_base_unit_required`) |
| `tracking[m]` row | each row names exactly one of `lotId`, `serialId`, `lotCode`, `serial` (`tracking_row_identification`) | same | `lotCode` at most 50 and `serial` at most 100 characters, upper-cased (`too_long`, `invalid_characters`); `countedQuantity` required and valid (`required`, `invalid_quantity`); a serial counts 1 or 0 (`serial_quantity_not_whole`); `manufacturingDate` and `expiryDate` are `yyyy-MM-dd` (`invalid_date`); a registered lot or serial takes its dates from the register (`tracking_not_allowed`); a repeated lot or serial is refused (`tracking_duplicate`, `serial_duplicate`); an item with expiry needs `expiryDate` (`expiry_date_required`); manufacturing after expiry is `invalid_date`; unknown ids are `tracking_not_found`; mismatches are `lot_attribute_mismatch` or `tracking_kind_mismatch` |

Other bodies: generate-sheet takes `{itemIds[]}` (optional; an empty chosen set `itemIds` `required`, more than 2000 `too_many`, an unknown item `item_not_found`, an uncountable one `item_not_countable`, `:566-602`); reject takes `{note}` (required, at most 500 characters, `:674-675`); cancel takes `{reason}` (required, at most 500 characters, `:688-689`); submit needs at least one line (`lines` `required`, `:617`).

## Notes
Actions use `Act` with `If-Match` syntax checked first (`400 invalid_if_match`, `StocktakeEndpoints.cs:137`, `:145`). A stocktake of an unviewable warehouse answers like an unknown id (service `:769`).

## Sources
- `src/backend/Hasm.Api/Company/StocktakeEndpoints.cs:27-146`
- `src/backend/Hasm.Infrastructure/Inventory/StocktakeService.cs:719-826`
- `src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs:346-351`
