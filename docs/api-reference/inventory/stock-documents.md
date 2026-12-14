# Stock documents (`/api/v1/company/stock-documents`)

Status: WIRED (`MapStockDocumentEndpoints`, `src/backend/Hasm.Api/Company/StockDocumentEndpoints.cs:31-45`). Shared behaviour: [CONVENTIONS](../CONVENTIONS.md). Stock receipts, issues and transfers up to approval. This API changes no stock quantity and creates no accounting entry (`:23`); posting is [stock-posting-and-adjustments](stock-posting-and-adjustments.md). Authorization is by WAREHOUSE (every involved warehouse).

## Routes
| METHOD | Path | Permission and scope | Success | Errors | Notes |
|---|---|---|---|---|---|
| GET | /api/v1/company/stock-documents/capabilities | any stock-document permission (reports which are held) | 200 `{view,create,update,submit,approve,cancel,post,reverse}` booleans | 401 | `:70-76`; service `StockDocumentManagementService.cs:42-43` |
| GET | /api/v1/company/stock-documents/warehouses | stock-document permissions (warehouses the caller may use) | 200 `{warehouses[]{id,branchId,code,nameAr,nameEn,isActive}}` | 403 | `:78-84`; service `:47` |
| GET | /api/v1/company/stock-documents/items | stock-document permissions | 200 `{items[]{id,code,nameAr,nameEn,units[]}}` | 403 | query `search` (`:86-94`; service `:56`) |
| GET | /api/v1/company/stock-documents | `company.stockdocs.view` (warehouse scope) | 200 `{total,documents[]}` | 403 | query `type,status,warehouseId,from,to,search,offset(default 0),limit(default 50)` (`:96-109`; service `:63`) |
| POST | /api/v1/company/stock-documents | `company.stockdocs.create` (every involved warehouse) | 201 document + ETag + Location | 400, 403, 409 | body 512 KiB (`:27`, `:118-124`; service `:84-89`) |
| GET | /api/v1/company/stock-documents/{id} | `company.stockdocs.view` (any involved warehouse) | 200 document + ETag | 403, 404 | `:111-116`; service `:71-74` |
| PUT | /api/v1/company/stock-documents/{id} | `company.stockdocs.update` (every involved warehouse) | 200 document + ETag | 400, 403, 404, 409, 412, 428 | `If-Match` (`:126-132`; service `:103-107`) |
| POST | /api/v1/company/stock-documents/{id}/submit | `company.stockdocs.submit` | 200 document + ETag | 400 invalid_if_match, 403, 404, 409, 412, 428 | `:41`; service `:111` |
| POST | /api/v1/company/stock-documents/{id}/withdraw | `company.stockdocs.update` | 200 document + ETag | 400, 403, 404, 409, 412, 428 | `:42`; service `:114` |
| POST | /api/v1/company/stock-documents/{id}/approve | `company.stockdocs.approve` (every involved warehouse) | 200 document + ETag | 400, 403, 404, 409, 412, 428 | `:43`; service `:117`, `:133` |
| POST | /api/v1/company/stock-documents/{id}/reject | `company.stockdocs.approve` | 200 document + ETag | 400, 403, 404, 409, 412, 428 | body `{note}` (`:44`; service `:120`) |
| POST | /api/v1/company/stock-documents/{id}/cancel | `company.stockdocs.cancel` | 200 document + ETag | 400, 403, 404, 409, 412, 428 | body `{reason}` (`:45`; service `:139`) |

## Notes
- A document the caller cannot see answers like an unknown id (`StockDocumentManagementService.cs:74`).
- State-changing actions use `Act` (`:134-140`): `If-Match` syntax first (`400 invalid_if_match`), then the service.
- The precise permission of the three lookup routes (`capabilities`, `warehouses`, `items`) is read inside the service and is NOT RE-VERIFIED line by line here.

## Sources
- `src/backend/Hasm.Api/Company/StockDocumentEndpoints.cs:20-141`
- `src/backend/Hasm.Infrastructure/Inventory/StockDocumentManagementService.cs:42-139`
- `src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs:325-333`
