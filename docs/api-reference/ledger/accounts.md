# Chart of accounts (`/api/v1/company/accounts`)

Status: WIRED (group mapped by `MapAccountEndpoints`, `src/backend/Hasm.Api/Company/AccountEndpoints.cs:35-48`). Shared behaviour: [CONVENTIONS](../CONVENTIONS.md). Existing contract: none for this group.

## Routes
| METHOD | Path | Permission and scope | Success | Errors | Notes |
|---|---|---|---|---|---|
| GET | /api/v1/company/accounts | `company.accounts.view` (company) | 200 `{accounts[],settings,templates[],usageChecksImplemented,can{create,update,activate,recode,restructure,configure}}` | 401, 403 forbidden, 409 company_* | list also returns settings when readable (`AccountEndpoints.cs:62-88`) |
| POST | /api/v1/company/accounts | `company.accounts.create` (company) | 201 account body, `ETag` and `Location` | 400 validation, 403, 409 | body limit 16 KiB (`:32-33`); `CreatedEtag` `:142-151` |
| POST | /api/v1/company/accounts/apply-template | `company.accounts.create` (company) | 201 `{accounts[]}` | 400, 403, 409 | only the generic template exists (`:74`, `:106-112`) |
| PUT | /api/v1/company/accounts/settings | `company.accounts.configure` (company) | 200 settings `{segmentWidth,autoCodes,revision,configured}` + ETag | 400 invalid_if_match, 403, 412, 428 | `If-Match` required (`:114-120`) |
| GET | /api/v1/company/accounts/{id} | `company.accounts.view` (company) | 200 account body + ETag | 403, 404 | `:91-96` |
| PUT | /api/v1/company/accounts/{id} | `company.accounts.update` (company) | 200 account body + ETag | 400, 403, 404, 409, 412, 428 | body `AccountDetailsInput`; `If-Match` (`:130-131`) |
| POST | /api/v1/company/accounts/{id}/recode | `company.accounts.recode` (company) | 200 account body + ETag | 400, 403, 404, 409, 412, 428 | body `AccountCodeInput` (`:132-133`) |
| POST | /api/v1/company/accounts/{id}/move | `company.accounts.restructure` (company) | 200 account body + ETag | 400, 403, 404, 409, 412, 428 | body `AccountMoveInput` (`:134-135`) |
| POST | /api/v1/company/accounts/{id}/deactivate | `company.accounts.activate` (company) | 200 account body + ETag | 403, 404, 409, 412, 428 | no body (`:136-137`) |
| POST | /api/v1/company/accounts/{id}/activate | `company.accounts.activate` (company) | 200 account body + ETag | 403, 404, 409, 412, 428 | no body (`:138-139`) |

## Order of checks
Session and company (`ResolveActor`), then for changing routes the `If-Match` header syntax (`400 invalid_if_match`, `:118`, `:126`), then the permission inside `ChartOfAccountsManagementService` (`403 forbidden`: `ChartOfAccountsManagementService.cs:19-54`), then validation and revision. The syntax check therefore precedes the permission check on `PUT`/`POST` routes that use `Run`.

## Account body (`Body`, `AccountEndpoints.cs:50-58`)
Fields: `id`, `code`, `nameAr`, `nameEn`, `parentId`, `type`, `nature` (lower-case enum names), `statement` (`balance_sheet` | `profit_and_loss`), `isGroup`, `isActive`, `postable`, `hasChildren`, `currencyPolicy`, `currencyCode`, `template`, `revision`, `createdAtUtc`, `updatedAtUtc`. Revision is also the `ETag`.

## Request fields (validators in `ChartModel.cs`; errors answer `400 validation_failed` with `fields[{field,code}]`; absent body gives `body` `required`)
Enums (lower-case in JSON): `type` asset, liability, equity, revenue, expense; `nature` debit, credit; `currencyPolicy` base, any, specific. Types 1-3 are Balance Sheet, 4-5 Profit and Loss; assets and expenses default to debit, the others to credit (`:7-15`, `:127`).

### Create POST (`AccountInput`, `TryNormalizeAccount`, `:161-189`)
| Field | Rule and codes |
|---|---|
| `code` | optional (assigned automatically when absent); trimmed, Arabic-Indic digits mapped to Latin, upper-cased; shape `^[A-Z0-9][A-Z0-9._-]{0,29}$` (`invalid_format`, `:96`, `:102-111`) |
| `nameAr`, `nameEn` | at least one required (both fields report `name_required`); at most 200 characters each (`too_long`) |
| `type` | optional when a parent is given (inherited); other text `invalid_value` |
| `nature` | optional (default by type); other text `invalid_value` |
| `parentId` | optional GUID; the parent and the inherited type are resolved by the service from the stored chart (conflict codes NOT enumerated here) |
| `isGroup` | optional boolean, default false |
| `currencyPolicy`, `currencyCode` | policy default `base`; other text `invalid_value`. `specific` needs `currencyCode` (`required`, or `invalid_format` unless three letters A-Z); any other policy with a `currencyCode` gives `not_allowed` (`:144-158`). Enabled-currency checks are in the service |

### Update PUT (`AccountDetailsInput`, `TryNormalizeAccountDetails`, `:191-210`)
`nameAr`/`nameEn` (same rule), `nature`, `isGroup` (nullable boolean, null = unchanged) and `currencyPolicy`/`currencyCode` (same rule). The type and identity never change. Nature, group flag and currency policy freeze once the account has posting history; because no real posting probe is registered `usageChecksImplemented` stays false (`:52-87`).

### Recode POST (`AccountCodeInput {code}`) and move POST (`AccountMoveInput {parentId}`)
`code` is normalised by the same function as create; the recode and move service rules (duplicate code, cycles, group parents) are in `ChartOfAccountsService` and were NOT re-read here.

### Settings PUT (`ChartSettingsInput`, `TryNormalizeChartSettings`, `:212-222`)
`segmentWidth` required (`required`), 1 to 4 (`out_of_range`); `autoCodes` required boolean (`required`). Defaults when unconfigured: width 2, auto codes on (`:39-43`).

## Gated or inert
`usageChecksImplemented` reports whether every account-usage probe exists (`:76-77`); the endpoint never presents "no history" as verified while it is false. Business-type templates and spreadsheet import are stated by the code comment as not delivered (`:74`).

## Not included
Journal posting (see [journal](journal.md)); deletion of accounts (no delete route exists). The exact validation and conflict error codes are emitted by `ChartOfAccountsService` and are listed in `docs/api-reference/error-codes.md` where present: NOT ENUMERATED PER ROUTE HERE.

## Sources
- `src/backend/Hasm.Api/Company/AccountEndpoints.cs:35-139`
- `src/backend/Hasm.Infrastructure/CompanyConfiguration/ChartOfAccountsManagementService.cs:19-54`
- `src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs:269-275`
- `src/backend/Hasm.Api/Company/CompanyConfigurationEndpoints.cs:65-107`
