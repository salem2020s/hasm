# Party roles and sales representatives (`/api/v1/company/party-roles`, `/api/v1/company/sales-representatives`)

Status: WIRED (`src/backend/Hasm.Api/Company/PartyRoleEndpoints.cs:31-38`). Shared behaviour: [CONVENTIONS](../CONVENTIONS.md). Company-wide permissions.

## Routes
| METHOD | Path | Permission and scope | Success | Errors | Notes |
|---|---|---|---|---|---|
| GET | /api/v1/company/party-roles | `company.partyroles.view` (company) | 200 `{items[],can{configure}}`; with `search`, `offset`, `limit` or `ids` also `total` (one bounded page, default 50, at most 500, ordered by party code) | 400 invalid_request, 403 | query `kind(1\|2),search,offset,limit,ids` (repeated PARTY ids, at most 100) (`:67-92`; service `PartyRoleService.cs:346-348`) |
| POST | /api/v1/company/party-roles | `company.partyroles.configure` (company) | 200 role body | 400, 403, 409 role_exists, 409 invariant_violation, 409 concurrent_change | body `PartyRoleInput`; no `If-Match` (`:96-97`; service `:349`; conflicts `:65-67`) |
| PUT | /api/v1/company/party-roles/{id} | `company.partyroles.configure` (company) | 200 role body | 400, 403, 404, 409, 412, 428 | `If-Match` (`:98-99`; service `:350`) |
| GET | /api/v1/company/sales-representatives | `company.salesreps.view` (company) | 200 `{items[],can{configure}}` | 403 | `:93-94`; service `:351` |
| POST | /api/v1/company/sales-representatives | `company.salesreps.configure` (company) | 200 representative body | 400 code_taken or user_taken (field errors), 403 | `:100-101`; service `:365`; conflicts `:63-64` |
| PUT | /api/v1/company/sales-representatives/{id} | `company.salesreps.configure` (company) | 200 representative body | 400, 403, 404, 409, 412, 428 | `If-Match` (`:102-103`; service `:372`) |

## Notes
- Role body: `id,partyId,partyCode,partyName,role(1 customer, 2 supplier as numbers),isActive,paymentMode,termDays,creditLimit,controlAccountId,controlAccountCode,representativeId,revision` (`:41-45`). Whether `creditLimit` is a string or a number is set by the view record: NOT DETERMINABLE here.
- Representative body: `id,code,nameAr,nameEn,userId,isActive,revision` (`:46`).
- Create returns 200 (not 201) with the shared `Map`: the code returns the body through `Write` with no created-location helper (`:58-65`).
- Unknown query values yield the standard `invalid_request` body naming the parameter (`ListParameters`, [CONVENTIONS](../CONVENTIONS.md) C-8).

## Request fields: party role (POST and PUT; record `PartyRoleInput`, `PartyRoleService.cs:35`)
Field errors answer `400` with `fields[{field,code}]` (the service refuses the whole body first with `input` `required` when it is missing). Enums are the numbers of the view: `role` 1 customer, 2 supplier; `paymentMode` 1 cash, 2 credit, 3 mixed (`:23-24`).

| Field | Type | Create | Update | Limits and codes |
|---|---|---|---|---|
| `partyId` | GUID | required (`required`; unknown party `party_not_found`, inactive `party_inactive`) | omitted, or the same value; another gives `party_immutable` | - |
| `role` | number 1 or 2 | required (`role_invalid` when absent or undefined) | omitted, or the same; another gives `role_immutable` | - |
| `paymentMode` | number 1, 2 or 3 | required (`payment_mode_invalid` when absent or undefined) | same | - |
| `termDays` | integer | cash: must be absent or 0 (`terms_not_allowed_for_cash`); credit or mixed: required (`required`) and 0 to 3650 (`term_days_invalid`) | same | - |
| `creditLimit` | decimal, optional | optional | optional | 0 to 999 999 999 999 999 with at most 4 decimals (`credit_limit_invalid`) |
| `controlAccountId` | GUID, optional | optional | optional; an UNCHANGED value is not re-validated | must exist (`account_not_found`), be postable (`account_not_postable`) and active (`account_inactive`); customer: an asset account (`customer_account_must_be_asset`), supplier: a liability account (`supplier_account_must_be_liability`) |
| `representativeId` | GUID, optional | optional, customers only (`representative_not_allowed` for a supplier) | same; an unchanged value is not re-validated | must exist (`representative_not_found`) and be active (`representative_inactive`) |
| `isActive` | boolean, optional | default true | omitted keeps the current state | - |

A second role of the same kind for a party answers `409 role_exists`; a concurrent or inconsistent change `409 concurrent_change` (`:65-67`).

## Request fields: sales representative (POST and PUT; record `SalesRepresentativeInput`, `PartyRoleService.cs:27`; validator `RepNames`, `:88-98`)
| Field | Type | Create | Update | Limits and codes |
|---|---|---|---|---|
| `code` | string | required; trimmed and upper-cased; `^[A-Z0-9][A-Z0-9._-]{0,29}$` (`code_invalid`) | optional (the current code is used when omitted); a different value gives `code_immutable` | a duplicate gives `400` field `code` `code_taken` |
| `nameAr` | string | required, 1 to 200 characters after trimming (`name_invalid`) | same | - |
| `nameEn` | string, optional | optional; blank counts as absent | same | at most 200 characters (`name_invalid`) |
| `userId` | GUID, optional | optional | optional; the UPDATE statement sets the column to the value sent on every update (`:136-138`), so send the current link to keep it (the null handling of the helper `Db(Guid?, bool)` was NOT inspected) | a user already linked to another representative gives field `userId` `user_taken` |
| `isActive` | boolean, optional | default true | omitted keeps the current state | - |

## Sources
- `src/backend/Hasm.Api/Company/PartyRoleEndpoints.cs:31-104`
- `src/backend/Hasm.Infrastructure/Parties/PartyRoleService.cs:63-67`, `:342-372`
- `src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs:369-372`
