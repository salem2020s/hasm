# Negative stock exception (`/api/v1/company/negative-stock`, `/api/v1/company/stock-documents/{id}/negative-exception`)

Status: WIRED (`MapNegativeStockEndpoints`, `src/backend/Hasm.Api/Company/NegativeStockEndpoints.cs:38-50`). Shared behaviour: [CONVENTIONS](../CONVENTIONS.md). Posting itself stays the stock posting endpoint (`:26`). Optimistic concurrency: the settings `If-Match` is the settings VERSION NUMBER, the approvals `If-Match` is the document revision (`:24-25`).

## Routes
| METHOD | Path | Permission and scope | Success | Errors | Notes |
|---|---|---|---|---|---|
| GET | /api/v1/company/negative-stock/settings | `company.inventorysettings.view` or `company.inventorysettings.configure` (company) | 200 `{settings{versionNo,enabled,requireSecondApprover,note,createdBy,createdAtUtc},canConfigure}` + ETag (version number) | 403 | `:89-98`; service `NegativeStock.cs:679-683` |
| PUT | /api/v1/company/negative-stock/settings | `company.inventorysettings.configure` (company) | 200 settings + ETag | 400 invalid_if_match, 400 validation, 403, 409, 412, 428 | body `{enabled,requireSecondApprover,note}`, 64 KiB (`:30`, `:100-106`; service `:685-686`) |
| GET | /api/v1/company/negative-stock/items | `company.inventorysettings.view` or `company.inventorysettings.configure` | 200 `{items[]}` per-item eligibility flags | 403 | `:108-114`; service `:688-689` |
| PUT | /api/v1/company/negative-stock/items/{itemId} | `company.inventorysettings.configure` | 200 flag body | 400, 403, 404, 409 | body `{eligible,note}`; no `If-Match` (`:116-121`; service `:691-692`) |
| GET | /api/v1/company/negative-stock/obligations | `company.stockdocs.view` on at least one warehouse (rows limited to viewable warehouses) | 200 `{obligations[]}` | 400 invalid_status, 403 | query `status` empty, `open` or `all` (`:123-131`; service `:723-728`) |
| GET | /api/v1/company/negative-stock/close-report | `company.inventoryaccounting.view` or `company.inventoryaccounting.configure` (company) | 200 `{periodEnd,open[],expectedObligationBalance,ledgerObligationBalance,settlementDifferences,ledgerVariance,failedSettlementJournals,reconciled,blocksFinalClose}` | 400 invalid_period_end, 403 | query `periodEnd` `yyyy-MM-dd` (`:133-145`; service `:731-733`) |
| GET | /api/v1/company/stock-documents/{id}/negative-exception | `company.stockdocs.view` (any involved warehouse) | 200 `{exception{plan,enabled,requireSecondApprover,approvalsRequired,validApprovals,posted,approvals[]},canApprove}` | 403 | invisible document answers 403 (`:147-156`; service `:694-704`) |
| POST | /api/v1/company/stock-documents/{id}/negative-exception/approvals | `company.stockdocs.view` and `company.stockdocs.negativeexception` (every involved warehouse) | 200 exception body | 400 invalid_if_match, 403, 409, 412, 428 | body `{reason,manualCosts[]{lineNo,amount,justification}}`; `amount` may be a JSON string or number (`:34-36`, `:158-165`; service `:706-713`) |

## Request fields (service `NegativeStock.cs`; errors answer `400 validation_failed` with `fields[{field,code}]`)
| Route and body | Field | Rule and codes |
|---|---|---|
| PUT settings, `{enabled,requireSecondApprover,note}` (`SaveSettingsAsync`, `:383-391`) | `If-Match` | the settings version number; absent gives `428 precondition_required` (`:385`) |
| | `enabled` | required boolean (`required`) |
| | `requireSecondApprover` | boolean; no rule is applied in the checked lines (its default when omitted was NOT re-verified) |
| | `note` | optional; trimmed, empty becomes absent; at most 500 characters (`too_long`); no control characters (`invalid_characters`). An identical save is a no-op (`:382`) |
| PUT item flag, `{eligible,note}` (`SetItemFlagAsync`, `:439-446`) | `eligible` | required boolean (`required`) |
| | `note` | as the settings note |
| POST approvals, `{reason,manualCosts[]}` (`ApproveAsync`, `:505-527`) | `If-Match` | the document revision; absent gives `428 precondition_required` (`:507`) |
| | `reason` | required, trimmed (`required`); at most 500 characters (`too_long`); no control characters (`invalid_characters`) |
| | `manualCosts[i].lineNo` | required (`required`); a repeated line number gives `duplicate_line` |
| | `manualCosts[i].amount` | required (`required`); greater than 0 (`must_be_positive`); a JSON string or number |
| | `manualCosts[i].justification` | required (`required`); at most 500 characters without control characters (`invalid`) |

Refusals that are not field errors (exception not enabled, transfers and receipts, no line over the stock, ineligible item, no provisional cost, accounts not configured, back-dated) are service conflicts: a plan problem is reported as `409` with `lines[i]` field codes taken from the plan (`:547`); the full list of plan problem codes was NOT re-verified here.

## Notes
- Unlike most groups, an invisible document yields `403 forbidden` (not 404) here (`NegativeStock.cs:677`, `:704`).
- The exception plan fields (`lines[]`, `problems`, `hash`) are listed in `PlanJson` (`:60-69`). Quantity and money fields are as emitted by the view records; their JSON type is NOT DETERMINABLE from the endpoint file, except the manual amount input noted above.

## Sources
- `src/backend/Hasm.Api/Company/NegativeStockEndpoints.cs:23-166`
- `src/backend/Hasm.Infrastructure/Inventory/NegativeStock.cs:675-733`
- `src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs:321-324`, `:333`
