# Inventory master data (`/api/v1/company/inventory`)

Status: WIRED (`MapInventoryEndpoints`, `src/backend/Hasm.Api/Company/InventoryEndpoints.cs:30-57`). Shared behaviour: [CONVENTIONS](../CONVENTIONS.md). Units, item groups, items, barcodes and settings. Company-wide RBAC inside `InventoryManagementService`; changes use `If-Match` with the revision; this API creates no stock movement and no accounting entry (`:20-25`). Body limit of document-style routes 64 KiB (`:28`); action routes 16 KiB. Tracking activation is not an API (see [stock tracking](stock-tracking.md)).

## Routes
| METHOD | Path | Permission and scope | Success | Errors | Notes |
|---|---|---|---|---|---|
| GET | /api/v1/company/inventory/capabilities | none beyond a session (reports which permissions are held) | 200 map of booleans `unitsView,...,settingsConfigure` | 401 | service `InventoryManagementService.cs:17-27` |
| GET | /api/v1/company/inventory/settings | `company.inventorysettings.view` (company) | 200 settings + ETag | 403 | service `:32-33` |
| PUT | /api/v1/company/inventory/settings | `company.inventorysettings.configure` (company) | 200 settings + ETag | 400, 403, 409, 412, 428 | service `:35-36` |
| GET | /api/v1/company/inventory/units | `company.units.view` or `company.items.view` | 200 list (paged form when `search`, `offset`, `limit` or `ids` is given) | 400 invalid_request, 403 | query `search,offset,limit,ids` strings validated by `ListParameters` (`:110`; service `:40-45`) |
| POST | /api/v1/company/inventory/units | `company.units.create` | 201 unit + ETag | 400, 403, 409 | service `:48-49` |
| PUT | /api/v1/company/inventory/units/{id} | `company.units.update` | 200 unit + ETag | 400, 403, 404, 409, 412, 428 | service `:51-52` |
| POST | /api/v1/company/inventory/units/{id}/deactivate | `company.units.activate` | 200 unit + ETag | 403, 404, 409, 412, 428 | `:39`; service `:54-55` |
| POST | /api/v1/company/inventory/units/{id}/activate | `company.units.activate` | 200 unit + ETag | 403, 404, 409, 412, 428 | `:40` |
| GET | /api/v1/company/inventory/groups | `company.itemgroups.view` or `company.items.view` | 200 list (paged form as units) | 400 invalid_request, 403 | `:147`; service `:59-64` |
| POST | /api/v1/company/inventory/groups | `company.itemgroups.create` | 201 group + ETag | 400, 403, 409 | service `:67-68` |
| PUT | /api/v1/company/inventory/groups/{id} | `company.itemgroups.update` | 200 group + ETag | 400, 403, 404, 409, 412, 428 | service `:70-71` |
| POST | /api/v1/company/inventory/groups/{id}/deactivate | `company.itemgroups.activate` | 200 group + ETag | 403, 404, 409, 412, 428 | `:44`; service `:73-74` |
| POST | /api/v1/company/inventory/groups/{id}/activate | `company.itemgroups.activate` | 200 group + ETag | 403, 404, 409, 412, 428 | `:45` |
| GET | /api/v1/company/inventory/items | `company.items.view` | 200 item page | 400, 403 | query `search,groupId,active,type,offset,limit` (`:183`; service `:77-78`) |
| GET | /api/v1/company/inventory/items/tracked-with-stock | `company.items.view` | 200 tracked item page | 400, 403 | query `offset,limit` (`:191`; service `:81-82`) |
| POST | /api/v1/company/inventory/items | `company.items.create` | 201 item + ETag | 400, 403, 409 | `:206`; service `:91-92` |
| GET | /api/v1/company/inventory/items/{id} | `company.items.view` | 200 item + ETag | 403, 404 | service `:84-86` |
| PUT | /api/v1/company/inventory/items/{id} | `company.items.update` | 200 item + ETag | 400, 403, 404, 409, 412, 428 | service `:94-95` |
| POST | /api/v1/company/inventory/items/{id}/deactivate | `company.items.activate` | 200 item + ETag | 403, 404, 409, 412, 428 | `:51`; service `:97-98` |
| POST | /api/v1/company/inventory/items/{id}/activate | `company.items.activate` | 200 item + ETag | 403, 404, 409, 412, 428 | `:52` |
| GET | /api/v1/company/inventory/items/{id}/barcodes | `company.items.view` | 200 barcode list | 403, 404 | `:231`; service `:102` |
| POST | /api/v1/company/inventory/items/{id}/barcodes | `company.barcodes.create` | 201 barcode | 400, 403, 404, 409 | service `:111-112` |
| POST | /api/v1/company/inventory/items/{id}/barcodes/{barcodeId}/deactivate | `company.barcodes.activate` | 200 barcode | 403, 404, 409 | `:55`; service `:114-115` |
| POST | /api/v1/company/inventory/items/{id}/barcodes/{barcodeId}/activate | `company.barcodes.activate` | 200 barcode | 403, 404, 409 | `:56` |
| GET | /api/v1/company/inventory/barcode-lookup | `company.items.view` | 200 lookup result | 400, 403, 404 | query `barcode` (`:253`; service `:104-106`) |

## Notes
Exact response bodies (field lists) and the revision or `If-Match` use of the barcode routes were not re-read per route; the item, unit and group bodies are produced by the `*View` records. Where a status such as 404 or 409 is listed it follows the shared result mapping in [CONVENTIONS](../CONVENTIONS.md) (C-3, C-4), not a per-route reading. Unit and group lists accept the repeated `ids` parameter of C-8.

## Sources
- `src/backend/Hasm.Api/Company/InventoryEndpoints.cs:20-260`
- `src/backend/Hasm.Infrastructure/Inventory/InventoryManagementService.cs:17-115`
- `src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs:307-322`, `:319-320`
