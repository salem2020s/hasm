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

## Request fields (validators `InventoryValidation`, `InventoryModel.cs:64-247`; errors answer `400 validation_failed` with `fields[{field,code}]`; a missing body gives `body` `required`; texts are trimmed and NFC-normalised, empty becomes absent, no control characters: `invalid_characters`; too long: `too_long`)
Enums: `ValuationMethod` 1 FIFO, 2 moving average; `ItemType` 1 goods, 2 service; `BarcodeKind` 1 EAN-13, 2 EAN-8, 3 UPC-A, 4 internal (`:25-30`).

### Units (`UnitInput`, `TryNormalizeUnit`, `:113-127`)
| Field | Create | Update |
|---|---|---|
| `code` | required (`required`); upper-cased; `^[A-Z0-9][A-Z0-9_-]{0,19}$` (`invalid_format`) | a different value gives `immutable` |
| `nameAr`, `nameEn` | at least one required (both report `name_required`); at most 100 characters each | same |
| `decimals` | required (`required`); 0 to 6 (`out_of_range`) | a different value gives `immutable` |

### Item groups (`ItemGroupInput`, `TryNormalizeGroup`, `:129-142`)
`code` as units (same pattern, immutable on update); names at least one, at most 200; `valuation` optional, 1 or 2 (`invalid_method`; absent = inherit, resolved up the parent chain then the company default, `ResolveValuation`); `parentId` optional, the empty GUID gives `parentId` `invalid`. Parent existence and cycle rules are service-level and were NOT re-read here.

### Items (`ItemInput`, `TryNormalizeItem`, `:148-192`)
| Field | Rule and codes |
|---|---|
| `code` | optional on create (generated as `ITM-` plus six digits when absent); else upper-cased `^[A-Z0-9][A-Z0-9_-]{0,29}$` (`invalid_format`); immutable on update |
| `nameAr`, `nameEn` | at least one required (`name_required`); at most 200 characters |
| `itemType` | create: required (`required`), 1 or 2 (`invalid`); update: a different value gives `immutable` |
| `groupId` | required (`required`; the empty GUID too) |
| `baseUnitId` | create: required; update: a different value gives `immutable` |
| `purchaseUnitId`, `salesUnitId` | optional; must be the base unit or one of the alternates (`unit_not_defined_for_item`) |
| `isLot`, `isSerial`, `hasExpiry` | optional booleans (default false); a service item cannot be tracked (`itemType` `service_cannot_be_tracked`). Tracking activation itself is gated (see stock tracking) |
| `notes` | optional; at most 1000 characters |
| `alternateUnits[]` | at most 20 (`too_many`); each `unitId` required (`required`), not the base unit (`equals_base_unit`), no repeat (`duplicate`); `factor` required (`required`), positive, at most 10 decimals and 18 integer digits (`invalid_factor`, `IsValidFactor`) |

### Barcodes (`BarcodeInput`, `TryNormalizeBarcode`, `:210-235`)
`barcode` required (`required`), trimmed and upper-cased, `^[A-Z0-9][A-Z0-9._/-]{0,49}$` (`invalid_format`); `kind` optional, 1 to 4 (`invalid`): when given as EAN-13, EAN-8 or UPC-A the code must be digits of length 13, 8 or 12 (`invalid_length_or_digits`) with a valid GS1 check digit (`invalid_check_digit`); when omitted the kind is detected (13, 8 or 12 digits with a valid check digit become that kind, anything else is internal). `unitId` is the unit the barcode stands for (its checks are service-level, NOT re-read).

### Settings (`InventorySettingsInput {defaultValuation}`)
`defaultValuation` is 1 or 2 or absent; its validation is in the settings service and was NOT re-read here.

## Notes
Exact response bodies (field lists) and the revision or `If-Match` use of the barcode routes were not re-read per route; the item, unit and group bodies are produced by the `*View` records. Where a status such as 404 or 409 is listed it follows the shared result mapping in [CONVENTIONS](../CONVENTIONS.md) (C-3, C-4), not a per-route reading. Unit and group lists accept the repeated `ids` parameter of C-8.

## Sources
- `src/backend/Hasm.Api/Company/InventoryEndpoints.cs:20-260`
- `src/backend/Hasm.Infrastructure/Inventory/InventoryManagementService.cs:17-115`
- `src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs:307-322`, `:319-320`
