# Taxes (`/api/v1/company/taxes`)

Status: WIRED (`MapTaxEndpoints`, `src/backend/Hasm.Api/Company/TaxEndpoints.cs:34-53`). Shared behaviour: [CONVENTIONS](../CONVENTIONS.md). Company-wide `company.tax.view` for reads and resolution, `company.tax.configure` for writes (`:25-28`). Changes of taxes, classes and rules use `If-Match` with the entity revision; rate and policy versions are append-only. There is NO delete endpoint. Body limit 64 KiB (`:32`). This reference states no tax rule: which tax applies is decided by the configuration the routes expose, and no authoritative tax source is part of this API (NOT DETERMINABLE FROM CODE).

## Routes
| METHOD | Path | Permission and scope | Success | Errors | Notes |
|---|---|---|---|---|---|
| GET | /api/v1/company/taxes | `company.tax.view` (company) | 200 taxes | 403 | service `TaxConfigService.cs:575` |
| POST | /api/v1/company/taxes | `company.tax.configure` (company) | tax body | 400, 403, 409 | service `:582` |
| PUT | /api/v1/company/taxes/{id} | `company.tax.configure` | tax body | 400, 403, 404, 409, 412, 428 | `If-Match`; service `:583` |
| POST | /api/v1/company/taxes/{id}/rates | `company.tax.configure` | tax body with the appended rate | 400, 403, 404, 409 | append-only rate version, no `If-Match` in the service signature (`:584`) |
| GET | /api/v1/company/taxes/classes | `company.tax.view` | 200 classes | 403 | service `:576` |
| POST | /api/v1/company/taxes/classes | `company.tax.configure` | class body | 400, 403, 409 | service `:585` |
| PUT | /api/v1/company/taxes/classes/{id} | `company.tax.configure` | class body | 400, 403, 404, 409, 412, 428 | service `:586` |
| GET | /api/v1/company/taxes/item-classes | `company.tax.view` | 200 assignments | 403 | service `:577` |
| GET | /api/v1/company/taxes/party-classes | `company.tax.view` | 200 assignments | 403 | service `:578` |
| PUT | /api/v1/company/taxes/item-classes/{itemId} | `company.tax.configure` | assignment result | 400, 403, 404 | classId may be null (clears); service `:587` |
| PUT | /api/v1/company/taxes/party-classes/{partyId} | `company.tax.configure` | assignment result | 400, 403, 404 | service `:588` |
| GET | /api/v1/company/taxes/rules | `company.tax.view` | 200 rules | 403 | service `:579` |
| POST | /api/v1/company/taxes/rules | `company.tax.configure` | rule body | 400, 403, 409 | service `:589` |
| PUT | /api/v1/company/taxes/rules/{id} | `company.tax.configure` | rule body | 400, 403, 404, 409, 412, 428 | service `:590` |
| GET | /api/v1/company/taxes/policy | `company.tax.view` | 200 current policy (may be empty) | 403 | service `:580` |
| POST | /api/v1/company/taxes/policy | `company.tax.configure` | policy body (new append-only version) | 400, 403, 409 | service `:591` |
| GET | /api/v1/company/taxes/resolve | `company.tax.view` | 200 resolution (nothing is stored) | 400, 403 | query for document type, operation, item, party and tax date (service `:594-595`) |

## Notes
- Resolving reads configuration under the view permission and stores nothing (`TaxConfigService.cs:593`).
- Success statuses (200 or 201), response field lists, the exact query parameter names of `resolve` and the revision use per route were NOT re-read route by route; rows follow the endpoint comment and the service signatures.

## Sources
- `src/backend/Hasm.Api/Company/TaxEndpoints.cs:25-53`
- `src/backend/Hasm.Infrastructure/Taxes/TaxConfigService.cs:560-596`
- `src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs:367-368`
