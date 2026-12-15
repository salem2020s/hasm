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
- This reference records fields and validation only; it states no tax rule. Enum values are given by their persisted numbers; whether the JSON wire form is the number or the name was NOT verified.

## Request fields (records `src/backend/Hasm.Infrastructure/Taxes/TaxConfigModel.cs:22-34`; checks in `TaxConfigService.cs`)
Field errors are `{field,code}` pairs. A missing body gives field `input` `required`. Codes and names: `code` is trimmed, upper-cased and must match `^[A-Z0-9][A-Z0-9._-]{0,29}$` (`code_invalid`); a duplicate gives `code_taken` (`:51`, `:67`); `nameAr` is required, 1 to 200 characters, and `nameEn` optional up to 200 (`name_invalid`, `:69-71`).

| Route | Field | Type | Rule and code |
|---|---|---|---|
| POST, PUT taxes (`TaxInput`) | `code`, `nameAr`, `nameEn` | string | as above |
| | `isActive` | boolean, optional | null means true on create and UNCHANGED on update (an omitted flag never silently reactivates) |
| POST taxes/{id}/rates (`TaxRateInput`) | `effectiveFrom` | date, required | `required` when omitted |
| | `treatment` | `Standard`=1, `ZeroRated`=2, `Exempt`=3, `NotApplicable`=4 | `treatment_invalid` when undefined |
| | `ratePercent` | decimal | 0 to 1000 with at most 6 decimals (`rate_invalid`); a treatment other than Standard requires 0 (`treatment_rate_mismatch`). Versions are append-only and each must be later than the last; how far ahead of today a version may be dated is limited by `MaxRateLeadDays` (default one year, 0 disables: `TaxConfigOptions`) |
| POST, PUT taxes/classes (`TaxClassInput`) | `kind` | `Item`=1, `Party`=2 | `kind_invalid`; items and parties are classified separately and a class never serves both |
| | `code`, `nameAr`, `nameEn`, `isActive` | | as for a tax |
| POST, PUT taxes/rules (`TaxRuleInput`) | `documentType`, `operation` | string | `^[a-z][a-z0-9_.-]{0,39}$` (`document_type_invalid`, `operation_invalid`) |
| | `itemClassId`, `partyClassId`, `taxId` | GUID | `taxId` required by the record; the class ids are optional |
| | `priority` | integer | 1 to 1000 (`priority_invalid`) |
| | `includesTaxIds` | array of GUID, optional | no duplicates and never the rule's own tax (`base_invalid`) |
| | `validFrom` | date | required (`required`); `validTo`, when given, must not be earlier (`range_invalid`) |
| | `treatmentOverride` | optional | any defined treatment EXCEPT Standard (`treatment_invalid`) |
| | `isActive` | boolean, optional | null means true on create, unchanged on update |
| POST taxes/policy (`TaxPolicyInput`) | `moneyDecimals` | integer | required (`required`); 0 to 6 (`decimals_invalid`) |
| | `mode` | `HalfAwayFromZero`=1, `HalfEven`=2 | `mode_invalid` |
| | `level` | `PerLine`=1, `PerDocument`=2 | `level_invalid` |
| PUT item-classes/{itemId}, party-classes/{partyId} | `classId` | GUID or null | null clears the assignment (the body record was NOT re-read) |

- Success statuses (200 or 201), response field lists, the exact query parameter names of `resolve` and the revision use per route were NOT re-read route by route; rows follow the endpoint comment and the service signatures.

## Sources
- `src/backend/Hasm.Api/Company/TaxEndpoints.cs:25-53`
- `src/backend/Hasm.Infrastructure/Taxes/TaxConfigService.cs:560-596`
- `src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs:367-368`
