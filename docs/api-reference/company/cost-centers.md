# Cost centres (`/api/v1/company/cost-centers`)

Status: WIRED. Shared behaviour: [CONVENTIONS](../CONVENTIONS.md). The cost-centre tree. Company from the server session only; authorized inside `CostCenterManagementService` with company-wide RBAC and separate permissions for re-coding and restructuring. Changes use `If-Match` with the cost-centre revision (`src/backend/Hasm.Api/Company/CostCenterEndpoints.cs:9-12`). Body limit 8 KiB (`:15`). No DELETE route.

## Routes
| METHOD | Path | Permission and scope | Success | Errors | Notes |
|---|---|---|---|---|---|
| GET | /api/v1/company/cost-centers | `company.costcenters.view` (company) | 200 `{costCenters[],can}` | 403 | `can` = create, update, activate, recode, restructure (`:36-55`; service `CostCenterManagementService.cs:17`) |
| POST | /api/v1/company/cost-centers | `company.costcenters.create` | 201 cost centre + ETag + Location | 400, 403, 409 | body `CostCenterInput` (`:64-73`; service `:27`) |
| GET | /api/v1/company/cost-centers/{id} | `company.costcenters.view` | 200 cost centre + ETag | 403, 404 | `:57-62`; service `:21` |
| PUT | /api/v1/company/cost-centers/{id} | `company.costcenters.update` | 200 + ETag | 400, 403, 404, 409, 412, 428 | details only (`CostCenterDetailsInput`) (`:83`; service `:30`) |
| POST | /api/v1/company/cost-centers/{id}/recode | `company.costcenters.recode` | 200 + ETag | 400, 403, 404, 409, 412, 428 | `CostCenterCodeInput` (`:85`; service `:33`) |
| POST | /api/v1/company/cost-centers/{id}/move | `company.costcenters.restructure` | 200 + ETag | 400, 403, 404, 409, 412, 428 | `CostCenterMoveInput` (`:87`; service `:36`) |
| POST | /api/v1/company/cost-centers/{id}/deactivate | `company.costcenters.activate` | 200 + ETag | 400 invalid_if_match, 403, 404, 409, 412, 428 | `:89`; service `:39` |
| POST | /api/v1/company/cost-centers/{id}/activate | `company.costcenters.activate` | 200 + ETag | 400, 403, 404, 409, 412, 428 | `:91`; service `:42` |

## Notes
Cost-centre body fields: `id,code,nameAr,nameEn,parentId,branchId,isGroup,isActive,canReceiveAllocations,hasChildren,revision,createdAtUtc,updatedAtUtc` (`:30-34`). `canReceiveAllocations` is true only for an ACTIVE LEAF: a group never receives allocations (`CostCenterModel.cs:8-17`).

## Request fields (records and validator in `src/backend/Hasm.Infrastructure/Ledger/CostCenterModel.cs:19-75`)
Field errors are `{field, code}` pairs. A missing body gives field `body`, code `required`. Strings are trimmed, normalized (Unicode form C) and an empty string counts as absent.

| Route | Record | Field | Type | Rule and code |
|---|---|---|---|---|
| POST create | `CostCenterInput` | `code` | string | required (`required`); Arabic-Indic and Persian digits are mapped to Latin, letters upper-cased; must match `^[A-Z0-9][A-Z0-9._-]{0,29}$` (`invalid_format`) |
| POST create | | `nameAr`, `nameEn` | string | at least one required (both fields report `name_required`); at most 200 characters each (`too_long`) |
| POST create | | `parentId` | GUID, optional | tree placement; its existence and group rules are checked by the service (codes NOT re-verified here) |
| POST create | | `branchId` | GUID, optional | informational link to a branch; nothing forces it to match (`:8-10`) |
| POST create | | `isGroup` | boolean, optional | default false |
| PUT `{id}` | `CostCenterDetailsInput` | `nameAr`, `nameEn` | string | same name rules as create; `code` and `parentId` are not accepted here |
| PUT `{id}` | | `branchId`, `isGroup` | GUID / boolean | carried by the record; their service rules (for example turning a node with children into a leaf) were NOT re-verified |
| POST `{id}/recode` | `CostCenterCodeInput` | `code` | string | `NormalizeCode` rules as for create; the service-level duplicate-code answer was NOT re-verified |
| POST `{id}/move` | `CostCenterMoveInput` | `parentId` | GUID, optional | new parent; cycle and group checks belong to the service and were NOT re-verified |
| POST `{id}/activate`, `/deactivate` | none | | | `If-Match` only |

## Sources
- `src/backend/Hasm.Api/Company/CostCenterEndpoints.cs:9-93`
- `src/backend/Hasm.Infrastructure/Ledger/CostCenterManagementService.cs:17-42`
- `src/backend/Hasm.Infrastructure/Ledger/CostCenterModel.cs:12-75` (records and validator)
- `src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs:280-285`
