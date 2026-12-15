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

## Request fields (errors answer `400 validation_failed` with `fields[{field,code}]`)
### Posting POST bodies `{lines[]{lineNo,amount}}` (record `StockPostInput`; `StockPosting.cs:134-154`, `ReadSourceAmounts`)
| Case | Rule and codes |
|---|---|
| a document that is NOT a receipt (issue, transfer) | no amounts may be sent: any entry gives `lines` `amounts_not_allowed` (`:139`) |
| a receipt | every document line needs an entered amount exactly once: a null item gives `lines[i]` `required`; a `lineNo` that is not on the document gives `lines[i].lineNo` `line_not_found`; `amount` required (`required`) and not negative (`negative_amount`, zero is allowed by this check); a repeated line gives `lines[i].lineNo` `duplicate_line`; a missing line gives `lines` `amount_required_for_every_line` (`:143-152`) |
| precision | an amount with more decimals than the base currency allows, or an invalid amount, gives `lines` `amount_precision_exceeded` or `invalid_amount` (`:165`) |

### Reversal POST bodies `{effectiveDate,reason}` (record `StockReverseInput`, `StockPosting.cs:42`; document reversal `StockPosting.Reversal.cs:53-63`, adjustment reversal `StockAdjustment.cs:417-423`)
| Field | Rule and codes |
|---|---|
| `effectiveDate` | required (`required`), `yyyy-MM-dd` (`invalid_date`) |
| `reason` | required after trimming (`required`); at most 500 characters (`too_long`); no control characters (`invalid_characters`) (the document reversal is read; the adjustment reversal shows the same first checks and its remaining lines were NOT re-read) |

The stocktake adjustment POST binds no body (the revision is the `If-Match`; `StockAdjustmentEndpoints.cs:58-63`).

## Concurrency
Stock document posting uses `If-Match`. An adjustment is immutable, so its posting and reversal are fenced by their own uniqueness and the company stock lock instead of a revision (`StockAdjustmentEndpoints.cs:25-26`).

## Body notes
Posting body: `id,documentId,docType,effectiveDate,postedAtUtc,postedBy,costOperationId,accountingVersionId,journalEntryId,totalValue,accountingState,replayed,journalStatus,reversal,lines[]` (`StockPostingEndpoints.cs:36-42`). Adjustment body: `id,stocktakeId,stocktakeNumber,branchId,warehouseId,adjustmentDate,number,fiscalYearId,createdBy,createdAtUtc,replayed,lines[],posting` (`StockAdjustmentEndpoints.cs:41-56`). Whether amounts and quantities are JSON strings or numbers is determined by the view records and is NOT DETERMINABLE from these endpoint files.

## Not included
Costing method and valuation rules (see `docs/api-contracts/stock-valuation-export.md`); stock documents and stocktakes themselves (see [stock documents](stock-documents.md) and [stocktakes](stocktakes.md)).

## Sources
- `src/backend/Hasm.Api/Company/StockPostingEndpoints.cs:23-76`
- `src/backend/Hasm.Api/Company/StockAdjustmentEndpoints.cs:22-86`
- `src/backend/Hasm.Infrastructure/Inventory/StockPosting.cs:568-614`
- `src/backend/Hasm.Infrastructure/Inventory/StockAdjustment.cs:506-537`
- `src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs:325-333`, `:346-351`
