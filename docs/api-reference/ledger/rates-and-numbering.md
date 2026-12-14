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

## Notes
- Rates are strings with 10 decimals (`ExchangeRateEndpoints.cs:26`); direction is fixed: base-currency units for one foreign unit (`:10`). The history is append-only per the catalog comment (`PermissionCatalog.cs:111`).
- The exchange-rate `If-Match` header carries an entry id, not a revision, and is parsed by the shared parser as a non-negative integer (`CompanyConfigurationEndpoints.cs:98-107`).
- Numbering `docType` values accepted and the validation rules are enforced by `NumberingService`: NOT ENUMERATED HERE.

## Not included
Rate sources and automatic rate import (no route exists in this group).

## Sources
- `src/backend/Hasm.Api/Company/ExchangeRateEndpoints.cs:13-76`
- `src/backend/Hasm.Api/Company/NumberingEndpoints.cs:9-43`
- `src/backend/Hasm.Infrastructure/Ledger/ExchangeRateManagementService.cs:13-33`
- `src/backend/Hasm.Infrastructure/Ledger/NumberingManagementService.cs:13-18`
- `src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs:276-279`
