# Exchange rates and document numbering (`/api/v1/company/exchange-rates`, `/api/v1/company/numbering`)

Status: WIRED (`MapExchangeRateEndpoints`, `src/backend/Hasm.Api/Company/ExchangeRateEndpoints.cs:17-24`; `MapNumberingEndpoints`, `NumberingEndpoints.cs:13-18`). Shared behaviour: [CONVENTIONS](../CONVENTIONS.md). Existing contract: `docs/api-contracts/numbering-register.md` covers the numbering register (a different group).

## Routes
| METHOD | Path | Permission and scope | Success | Errors | Notes |
|---|---|---|---|---|---|
| GET | /api/v1/company/exchange-rates | `company.exchangerates.view` (company) | 200 `{direction,baseCurrency,baseMinorUnits,currencies[],can{create}}` | 403 | `direction` is the constant `base_per_foreign_unit` (`ExchangeRateEndpoints.cs:34-49`; service `ExchangeRateManagementService.cs:13-15`) |
| GET | /api/v1/company/exchange-rates/history | `company.exchangerates.view` (company) | 200 `{rates[]}` | 403 | query `currency,from,to,limit(default 100)` (`:51-57`; service `:20-21`) |
| GET | /api/v1/company/exchange-rates/resolve | `company.exchangerates.view` (company) | 200 `{rateId,currencyCode,rate,validFrom}` | 400 invalid_date, 403, 404 | `date` required (`:59-66`; service `:24-26`) |
| POST | /api/v1/company/exchange-rates | `company.exchangerates.create` (company) | 201 `{id,currencyCode,rate,validFrom,enteredAtUtc,enteredBy,note}` | 400 invalid_if_match, 400 validation, 403, 409, 412, 428 | body limit 4 KiB; `If-Match` is the currency's latest entry id (0 when none) (`:10-12`, `:68-75`; service `:32-33`) |
| GET | /api/v1/company/numbering | `company.numbering.view` (company) | 200 `{rules[],can{configure}}` | 403 | `NumberingEndpoints.cs:26-34`; service `NumberingManagementService.cs:13-14` |
| PUT | /api/v1/company/numbering/{docType} | `company.numbering.configure` (company) | 200 rule `{docType,prefix,separator,width,perBranch,perFiscalYear,revision,configured,numbersIssued}` + ETag | 400, 403, 409, 412, 428 | body limit 4 KiB; `If-Match` is the rule revision (`:36-42`; service `:17-18`) |

## Request fields (errors answer `400 validation_failed` with `fields[{field,code}]`; absent body gives `body` `required`)
### Exchange rate POST (record `ExchangeRateInput`; `ExchangeRateValidation.TryNormalize`, `ExchangeRateModel.cs:42-61`)
| Field | Rule and codes |
|---|---|
| `currencyCode` | required (`required`); trimmed and upper-cased, exactly three letters A to Z (`invalid_format`). Service conflicts: no base currency selected (`409 base_currency_not_selected`), the base currency itself (`currency_is_base`), a currency not enabled for the company (`currency_not_enabled`) |
| `rate` | required decimal (`required`); strictly positive (`must_be_positive`); at most 9 999 999 999.9999999999 (`out_of_range`); at most 10 decimals, never rounded (`too_many_decimals`). Direction is base-currency units per one foreign unit |
| `validFrom` | required date (`required`); 2000-01-01 to 2100-12-31 (`out_of_range`) |
| `note` | optional; trimmed; at most 200 characters (`too_long`) |
| `If-Match` | the currency's latest entry id (0 when none); a different id gives `412 revision_conflict`; a new entry equal in `validFrom` and `rate` to the current one gives `409 rate_unchanged` (`ExchangeRateService.cs:122-124`) |

### Numbering rule PUT `/numbering/{docType}` (record `NumberingRuleInput`; `NumberingValidation.TryNormalize`, `NumberingModel.cs:69-84`)
| Field | Rule and codes |
|---|---|
| `{docType}` in the path | must be one of: `journal_entry`, `stock_receipt`, `stock_issue`, `stock_transfer`, `stocktake`, `stock_adjustment`, `purchase_order`, `tracking_reassignment`, `cash_voucher`, `cash_transfer` (`DocumentTypes.All`, `NumberingModel.cs:38`); any other gives `404 document_type_not_found` (`NumberingService.cs:125`). The sales types (quotation, sales order, delivery note, sales invoice, sales return) are deliberately NOT in this list until their registration step |
| `prefix` | optional, trimmed; at most 20 characters of letters, digits, `.`, `_`, `-` (`invalid_format`) |
| `separator` | optional, trimmed; at most 3 characters of letters, digits, `.`, `_`, `/`, `-` (`invalid_format`) |
| `width` | required (`required`); 1 to 12 (`out_of_range`) |
| `perBranch`, `perFiscalYear` | required booleans (`required`). Changing either after numbers were issued gives `409 numbering_scope_locked` (`:140`) |
| `If-Match` | the rule revision (0 = never configured); a different value gives `412 revision_conflict`; an identical rule changes nothing (`:139`) |

Defaults shown for an unconfigured type: separator `-`, width 6, `perBranch` false, `perFiscalYear` true, default prefix per type (`NumberingModel.cs:54`).

## Notes
- Rates are strings with 10 decimals (`ExchangeRateEndpoints.cs:26`); direction is fixed: base-currency units for one foreign unit (`:10`). The history is append-only per the catalog comment (`PermissionCatalog.cs:111`).
- The exchange-rate `If-Match` header carries an entry id, not a revision, and is parsed by the shared parser as a non-negative integer (`CompanyConfigurationEndpoints.cs:98-107`).
- Numbering `docType` values and validation: see Request fields above.

## Not included
Rate sources and automatic rate import (no route exists in this group).

## Sources
- `src/backend/Hasm.Api/Company/ExchangeRateEndpoints.cs:13-76`
- `src/backend/Hasm.Api/Company/NumberingEndpoints.cs:9-43`
- `src/backend/Hasm.Infrastructure/Ledger/ExchangeRateManagementService.cs:13-33`
- `src/backend/Hasm.Infrastructure/Ledger/NumberingManagementService.cs:13-18`
- `src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs:276-279`
