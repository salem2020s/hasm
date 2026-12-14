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

## Sources
- `src/backend/Hasm.Api/Company/PartyRoleEndpoints.cs:31-104`
- `src/backend/Hasm.Infrastructure/Parties/PartyRoleService.cs:63-67`, `:342-372`
- `src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs:369-372`
