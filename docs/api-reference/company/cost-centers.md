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
Cost-centre body fields: `id,code,nameAr,nameEn,parentId,branchId,isGroup,isActive,canReceiveAllocations,hasChildren,revision,createdAtUtc,updatedAtUtc` (`:30-34`). Input field names beyond these were NOT RE-VERIFIED.

## Sources
- `src/backend/Hasm.Api/Company/CostCenterEndpoints.cs:9-93`
- `src/backend/Hasm.Infrastructure/Ledger/CostCenterManagementService.cs:17-42`
- `src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs:280-285`
