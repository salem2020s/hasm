# Pricing (`/api/v1/company/pricing`)

Status: WIRED (`MapPricingEndpoints`, `src/backend/Hasm.Api/Company/PricingEndpoints.cs:30-49`). Shared behaviour: [CONVENTIONS](../CONVENTIONS.md). Company-wide `company.pricing.view` for reads and quotes, `company.pricing.configure` for writes, `company.pricing.override` for a manual override in a quote (`:20-24`). Changes of lists, entries, rules and groups use `If-Match` with the entity revision; the policy uses `If-Match` with the policy VERSION (0 = none saved yet) and is append-only. There is NO delete endpoint (`:23-24`). A quote stores nothing (`:24`). Body limit 64 KiB (`:28`).

## Routes
| METHOD | Path | Permission and scope | Success | Errors | Notes |
|---|---|---|---|---|---|
| GET | /api/v1/company/pricing/policy | `company.pricing.view` (company) | 200 policy | 403 | service `PricingConfigService.cs:502` |
| POST | /api/v1/company/pricing/policy | `company.pricing.configure` (company) | 200 or 201 policy (new version) | 400, 403, 409 version_conflict, 412, 428 | `If-Match` = policy version (service `:507`; `:55`) |
| GET | /api/v1/company/pricing/price-lists | `company.pricing.view` | 200 list | 403 | |
| POST | /api/v1/company/pricing/price-lists | `company.pricing.configure` | price list body | 400 code_taken, 403, 409 | service `:508` |
| PUT | /api/v1/company/pricing/price-lists/{id} | `company.pricing.configure` | price list body | 400, 403, 404, 409, 412, 428 | service `:509` |
| GET | /api/v1/company/pricing/price-lists/{id}/entries | `company.pricing.view` | 200 entries | 403, 404 | |
| POST | /api/v1/company/pricing/price-lists/{id}/entries | `company.pricing.configure` | entry body | 400 tier_exists, 400 reference_not_found, 403, 409 | service `:510`; `:53`, `:56` |
| PUT | /api/v1/company/pricing/entries/{id} | `company.pricing.configure` | entry body | 400, 403, 404, 409, 412, 428 | service `:511` |
| GET | /api/v1/company/pricing/discounts | `company.pricing.view` | 200 rules | 403 | |
| POST | /api/v1/company/pricing/discounts | `company.pricing.configure` | rule body | 400 ambiguous_rule, 403, 409 | service `:512`; `:52` |
| PUT | /api/v1/company/pricing/discounts/{id} | `company.pricing.configure` | rule body | 400, 403, 404, 409, 412, 428 | service `:513` |
| GET | /api/v1/company/pricing/customer-groups | `company.pricing.view` | 200 list (paged form with `search`, `offset`, `limit`, `active`) | 400 invalid_request, 403 | service `:516` |
| POST | /api/v1/company/pricing/customer-groups | `company.pricing.configure` | group body | 400 code_taken, 403, 409 | service `:518` |
| PUT | /api/v1/company/pricing/customer-groups/{id} | `company.pricing.configure` | group body | 400, 403, 404, 409, 412, 428 | service `:519` |
| GET | /api/v1/company/pricing/customer-assignments | `company.pricing.view` | 200 assignments | 403 | |
| PUT | /api/v1/company/pricing/customer-assignments/{partyId} | `company.pricing.configure` | assignment body | 400, 403, 404, 412 revision_conflict, 428 | service `:520`; `:54` |
| POST | /api/v1/company/pricing/quote | `company.pricing.view`; `company.pricing.override` additionally when an override is sent | 200 sealed snapshot (nothing stored) | 400, 403 | service `:523-526` |

## Request fields (service `PricingConfigService.cs`; errors answer `400 validation_failed` with `fields[{field,code}]`; an absent body gives `input` `required`, the quote gives `request` `required`)
Codes are `^[A-Z0-9][A-Z0-9._-]{0,29}$` after trim and upper-casing; currencies are three letters A-Z (`:37-38`). Enums are integers: `marginAction` 1 warn, 2 require approval, 3 block; `discountPrecedence` 1 specificity then priority, 2 priority then specificity (`PricingModel.cs:10`, `:24`); the `listPrecedence` meanings were NOT re-read.

| Route and body | Field | Rule and codes |
|---|---|---|
| POST policy (`PricingPolicyInput`, `:92-106`) | `priceDecimals`, `moneyDecimals` | required; 0 to the engine maximum (`out_of_range`) |
| | `marginAction`, `listPrecedence`, `discountPrecedence` | required; must be a defined enum value (`invalid_value`) |
| | `minMarginPercent` | optional; from -1000 to 100 with at most 4 decimals (`out_of_range`) |
| price list POST/PUT (`PriceListInput`, `:159-189`) | `nameAr` | required, 1 to 200 characters, no control characters (`name_invalid`) |
| | `nameEn` | optional, at most 200 characters (`name_invalid`) |
| | `code` | create: pattern above (`code_invalid`); a taken code gives `code_taken` |
| | `currency` | create: three letters (`currency_invalid`) |
| | `priority` | required, 0 to 1 000 000 (`required`, `out_of_range`) |
| | `validFrom`, `validTo` | `validFrom` required; `validTo` not before it (`before_valid_from`) |
| | `isActive`, `customerId`, `customerGroupId` | optional; reference checks are service-level (`reference_not_found`; whether a list may name both a customer and a group was NOT re-read) |
| price entry POST/PUT (`PriceEntryInput`, `:270-288`) | `itemId` / `itemGroupId` | exactly one of the two (`itemId` `item_or_group_required`) |
| | `unitId` | required (`required`) |
| | `minQuantity` | required; 0 or more, below 1 000 000 000, at most 10 decimals (`required`, `out_of_range`) |
| | `unitPrice` | required; 0 to 1 000 000 000 000, at most 6 decimals (`required`, `out_of_range`); an existing tier gives `tier_exists` |
| discount rule POST/PUT (`DiscountRuleInput`, `:363-371`) | `percent` | required; 0 to 100, at most 4 decimals (`required`, `out_of_range`) |
| | `nameAr`, `nameEn`, `code`, `priority`, `validFrom`, `validTo` | as price lists |
| | `minQuantity` | optional quantity rule as above |
| | `customerId`, `customerGroupId`, `itemId`, `itemGroupId` | optional scope; an identical active scope, priority, minimum quantity and start gives `ambiguous_rule` |
| customer group POST/PUT, assignment PUT | code, names, `isActive`; assignment by party | rules are in `PricingConfigService.Groups.cs:76-148` and were NOT re-read here |
| POST quote | the request body | shape and rules are in the engine request (`:434-448`) and were NOT re-read here; an override needs `company.pricing.override` |

## Notes
- This is a POST for the quote because the request carries a body; it writes nothing.
- Database-guard refusals are mapped to `409 invariant_violation` (`:57`). Field-level codes appear as `400` field errors (`{field, code}`): `code_taken`, `ambiguous_rule` (an active rule with the same scope, priority, minimum quantity and start already exists), `tier_exists`, `reference_not_found`.
- Success statuses (200 vs 201), response field lists and the exact `If-Match` use per route were NOT re-read route by route; the table follows the endpoint comment and the service. Money fields are `decimal` members of the view records; their JSON form was NOT re-verified for this group.

## Sources
- `src/backend/Hasm.Api/Company/PricingEndpoints.cs:20-49`
- `src/backend/Hasm.Infrastructure/Pricing/PricingConfigService.cs:51-57`, `:487-526`
- `src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs:357-359`
