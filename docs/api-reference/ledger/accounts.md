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

## Gated or inert
`usageChecksImplemented` reports whether every account-usage probe exists (`:76-77`); the endpoint never presents "no history" as verified while it is false. Business-type templates and spreadsheet import are stated by the code comment as not delivered (`:74`).

## Not included
Journal posting (see [journal](journal.md)); deletion of accounts (no delete route exists). The exact validation and conflict error codes are emitted by `ChartOfAccountsService` and are listed in `docs/api-reference/error-codes.md` where present: NOT ENUMERATED PER ROUTE HERE.

## Sources
- `src/backend/Hasm.Api/Company/AccountEndpoints.cs:35-139`
- `src/backend/Hasm.Infrastructure/CompanyConfiguration/ChartOfAccountsManagementService.cs:19-54`
- `src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs:269-275`
- `src/backend/Hasm.Api/Company/CompanyConfigurationEndpoints.cs:65-107`
