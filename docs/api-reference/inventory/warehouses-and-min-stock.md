# Warehouses and minimum stock (`/api/v1/company/warehouses`, `/api/v1/company/min-stock`)

Status: WIRED (`MapWarehouseEndpoints`, `src/backend/Hasm.Api/Company/WarehouseEndpoints.cs:33-42`; `MapMinStockEndpoints`, `MinStockEndpoints.cs:31-38`). Shared behaviour: [CONVENTIONS](../CONVENTIONS.md). Existing contract: none for these groups. Warehouse scope has NO inheritance from branch scope (`WarehouseEndpoints.cs:22-24`).

## Routes
| METHOD | Path | Permission and scope | Success | Errors | Notes |
|---|---|---|---|---|---|
| GET | /api/v1/company/warehouses | `company.warehouses.view` (rows filtered to warehouses where held) | 200 `{warehouses[],branches[],limit,everCreated,can{create,activate,update[]}}` | 403 | branch names shown only as needed, never address or contact data (`WarehouseEndpoints.cs:53-82`; service `WarehouseManagementService.cs:21-23`) |
| POST | /api/v1/company/warehouses | `company.warehousestructure.create` (company) | 201 warehouse body + ETag | 400, 403, 409 | body 16 KiB; the Trial limit is enforced server-side (`:22-26`; service `:34-35`) |
| GET | /api/v1/company/warehouses/{id} | `company.warehouses.view` (that warehouse) | 200 warehouse body + ETag | 403, 404 | `:84-89`; service `:27-29` |
| PUT | /api/v1/company/warehouses/{id} | `company.warehouses.update` (that warehouse) | 200 warehouse body + ETag | 400, 403, 404, 409, 412, 428 | `If-Match` (service `:38-39`) |
| POST | /api/v1/company/warehouses/{id}/deactivate | `company.warehousestructure.activate` (company) | 200 warehouse body + ETag | 403, 404, 409, 412, 428 | service `:42-43` |
| POST | /api/v1/company/warehouses/{id}/activate | `company.warehousestructure.activate` (company) | 200 warehouse body + ETag | 403, 404, 409, 412, 428 | service `:46-47` |
| GET | /api/v1/company/min-stock/low-stock | `company.stockbalance.view` (applied per warehouse inside the query) | 200 `{total,offset,limit,items[]}` | 400 invalid_guid or invalid_request, 403 | query `warehouseId,offset,limit`; default limit 50, max 200 (`MinStockEndpoints.cs:45-69`) |
| GET | /api/v1/company/min-stock/thresholds | `company.stockbalance.view` (per warehouse) | 200 `{items[],total,offset,limit}` | 400 invalid_guid or invalid_request, 403 | query `itemId,warehouseId,offset,limit` (`:71-77`) |
| PUT | /api/v1/company/min-stock/thresholds/{itemId}/{warehouseId} | `company.items.update` and `company.stockbalance.view` on the warehouse | 200 threshold body + ETag | 400 invalid_if_match, 400 validation_failed, 403, 412, 428 | body `{minQuantity}`, 4 KiB; a missing `If-Match` creates, 428 when one already exists (`:20`, `:29`, `:79-85`) |
| DELETE | /api/v1/company/min-stock/thresholds/{itemId}/{warehouseId} | `company.items.update` and `company.stockbalance.view` on the warehouse | 200 threshold body + ETag | 400 invalid_if_match, 403, 404, 412, 428 | action-route limit 16 KiB (`:37`, `:87-93`) |

## Request fields
### Warehouse create POST and update PUT (record `WarehouseInput`, `WarehouseModel.cs:9`; validator `ConfigurationValidation.TryNormalizeWarehouse`, `:30`)
It applies the branch validator to the shared fields (same limits as the [branches table](../company/branches.md): `code` upper-cased `^[A-Z0-9][A-Z0-9_-]{0,19}$`, at least one of `nameAr` or `nameEn` up to 200 characters, address, city, region, postal code, phone, email and website limits). A missing body gives `body` `required`; field errors are `{field, code}` pairs.

| Field | Create | Update | Limits and codes |
|---|---|---|---|
| `branchId` | required GUID (`required`; the empty GUID also `required`, `:39`) | optional; a value different from the stored branch gives `immutable` (`:42`) | the branch association never changes after creation |
| `code` | required | optional; a different value gives `immutable` | as the branch code rule |
| `nameAr`, `nameEn`, `addressLine1`, `addressLine2`, `city`, `region`, `postalCode`, `phone`, `email`, `website` | as branches | as branches | as branches; the merge on update with the stored row was NOT re-verified |

### Minimum stock threshold PUT (`/min-stock/thresholds/{itemId}/{warehouseId}`, body `{minQuantity}`; `MinStock.cs` `SetAsync`, `:86-113`)
| Field | Rule and codes |
|---|---|
| `minQuantity` | required decimal (`required`); greater than 0 (`must_be_positive`); below 1 000 000 000 (`out_of_range`); no more decimals than the item's base unit allows (`too_many_decimals`). Every error is `400 validation_failed` with `fields[{field,code}]` |
| item in the path | must exist (`404 item_not_found`), be a stockable item type (`itemId` `item_not_stockable`) and be active (`itemId` `item_inactive`) |
| warehouse in the path | must exist (`404 warehouse_not_found`) and be active (`warehouseId` `warehouse_inactive`) |
| same value | an unchanged quantity changes nothing: no revision bump and no audit event (`:128`) |

## Notes
- Warehouse body fields: `id,branchId,code,nameAr,nameEn,isActive,activationEpoch,addressLine1,addressLine2,city,region,postalCode,phone,email,website,revision,createdAtUtc,updatedAtUtc` (`WarehouseEndpoints.cs:44-51`).
- Threshold body: `itemId,itemCode,warehouseId,warehouseCode,baseUnitCode,minQuantity,revision,createdAtUtc,updatedAtUtc` (`MinStockEndpoints.cs:43`). A mistyped GUID filter is refused with `400 validation_failed` field `invalid_guid`, never dropped (`:49`). An unset threshold disables the alert; nothing creates a stock movement, a reservation or a purchase document (`:25`).
- The exact permission checks of the min-stock PUT and DELETE beyond the endpoint comment are in `MinStockManagementService` (`src/backend/Hasm.Infrastructure/Inventory/MinStock.cs:210`): NOT RE-VERIFIED LINE BY LINE here.

## Sources
- `src/backend/Hasm.Api/Company/WarehouseEndpoints.cs:21-89`
- `src/backend/Hasm.Infrastructure/CompanyConfiguration/WarehouseManagementService.cs:21-54`
- `src/backend/Hasm.Api/Company/MinStockEndpoints.cs:22-93`
- `src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs:98-99`, `:138`, `:149`, `:334`
