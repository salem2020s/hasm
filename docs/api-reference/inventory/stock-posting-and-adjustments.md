# Stock document posting and stock adjustments (`/api/v1/company/stock-documents/{id}/posting`, `.../reversal`, `/api/v1/company/stocktakes/{id}/adjustment`, `/api/v1/company/stock-adjustments`)

Status: WIRED as mapped (`MapStockPostingEndpoints`, `src/backend/Hasm.Api/Company/StockPostingEndpoints.cs:44-50`; `MapStockAdjustmentEndpoints`, `StockAdjustmentEndpoints.cs:32-39`). Whether these routes produce journal entries in production depends on the posting gates (D-214); the endpoint files document the journal entry as a balanced DRAFT entry (`StockPostingEndpoints.cs:26`). The gate state itself is NOT DETERMINABLE FROM THESE FILES. Shared behaviour: [CONVENTIONS](../CONVENTIONS.md). Authorization is by WAREHOUSE on every involved warehouse.

## Routes
| METHOD | Path | Permission and scope | Success | Errors | Notes |
|---|---|---|---|---|---|
| GET | /api/v1/company/stock-documents/{id}/posting | `company.stockdocs.view` (any involved warehouse) | 200 posting body | 403, 404 not_posted | `StockPostingEndpoints.cs:52-59`; service `StockPosting.cs:611-614` |
| POST | /api/v1/company/stock-documents/{id}/posting | `company.stockdocs.view` (any) and `company.stockdocs.post` (every involved warehouse) | 200 posting body; idempotent: a repeat returns the original posting (`replayed`) | 400 invalid_if_match, 403, 404, 409, 412, 428 | `If-Match` = document revision; body `{lines[]{lineNo,amount}}`, limit 128 KiB (`:30-33`, `:68-75`; service `:591-596`) |
| POST | /api/v1/company/stock-documents/{id}/reversal | `company.stockdocs.view` (any) and `company.stockdocs.reverse` (every involved warehouse) | 200 posting body with `reversal{...}` | 400, 403, 404, 409 | body `{effectiveDate,reason}`, 16 KiB (`:49`, `:61-66`; service `:601-606`) |
| POST | /api/v1/company/stocktakes/{id}/adjustment | `company.stocktake.view` and `company.stockdocs.create` (the stocktake's warehouse) | 200 adjustment body; generates or returns the one adjustment of the stocktake | 400 invalid_if_match, 403, 404, 409, 412, 428 | `If-Match` = the stocktake revision (`StockAdjustmentEndpoints.cs:22-24`, `:58-64`; service `StockAdjustment.cs:514-518`) |
| GET | /api/v1/company/stock-adjustments/{id} | `company.stocktake.view` or `company.stockdocs.view` (warehouse) | 200 adjustment body | 403, 404 | `:66-71`; service `:512` |
| POST | /api/v1/company/stock-adjustments/{id}/posting | `company.stockdocs.post` (warehouse) | 200 adjustment body with `posting{...}` | 400, 403, 404, 409 | body `{lines[]{lineNo,amount}}` for surplus lines, 512 KiB; idempotent; no `If-Match` (`:30`, `:73-79`; service `:534`) |
| POST | /api/v1/company/stock-adjustments/{id}/reversal | `company.stockdocs.reverse` (warehouse) | 200 adjustment body | 400, 403, 404, 409 | body `{effectiveDate,reason}`; once (`:81-86`; service `:537`) |

## Concurrency
Stock document posting uses `If-Match`. An adjustment is immutable, so its posting and reversal are fenced by their own uniqueness and the company stock lock instead of a revision (`StockAdjustmentEndpoints.cs:25-26`).

## Body notes
Posting body: `id,documentId,docType,effectiveDate,postedAtUtc,postedBy,costOperationId,accountingVersionId,journalEntryId,totalValue,accountingState,replayed,journalStatus,reversal,lines[]` (`StockPostingEndpoints.cs:36-42`). Adjustment body: `id,stocktakeId,stocktakeNumber,branchId,warehouseId,adjustmentDate,number,fiscalYearId,createdBy,createdAtUtc,replayed,lines[],posting` (`StockAdjustmentEndpoints.cs:41-56`). Whether amounts and quantities are JSON strings or numbers is determined by the view records and is NOT DETERMINABLE from these endpoint files.

## Not included
Costing method and valuation rules (see `docs/api-contracts/stock-valuation-export.md`); stock documents and stocktakes themselves (see [stock documents and stocktake](stock-documents-and-stocktake.md) when present).

## Sources
- `src/backend/Hasm.Api/Company/StockPostingEndpoints.cs:23-76`
- `src/backend/Hasm.Api/Company/StockAdjustmentEndpoints.cs:22-86`
- `src/backend/Hasm.Infrastructure/Inventory/StockPosting.cs:568-614`
- `src/backend/Hasm.Infrastructure/Inventory/StockAdjustment.cs:506-537`
- `src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs:325-333`, `:346-351`
