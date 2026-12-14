# Branches (`/api/v1/company/branches`)

Status: WIRED. Shared behaviour: [CONVENTIONS](../CONVENTIONS.md). Company from the server session only; authorized inside `BranchManagementService` (RBAC, branch scope, activation epochs). Changes use `If-Match` with the branch revision (428 missing, 412 stale). The Trial limit and invariants are enforced server-side and by PostgreSQL (`src/backend/Hasm.Api/Company/BranchEndpoints.cs:24-30`). Body limit 16 KiB (`:33`). No DELETE route.

## Routes
| METHOD | Path | Permission and scope | Success | Errors | Notes |
|---|---|---|---|---|---|
| GET | /api/v1/company/branches | `company.branches.view` (branch scope: only branches the caller can see are returned) | 200 `{branches[],limit,everCreated,can}` | 403 | `can` = create, activate, designate, and the list of branch ids the caller may update (`:57-79`; service `BranchManagementService.cs:18-23`) |
| POST | /api/v1/company/branches | `company.branchstructure.create` (company) | 201 branch + ETag + Location | 400, 403, 409 | body `BranchInput` (`code,nameAr,nameEn` and the address and contact fields of the body below); the Trial limit may refuse with a conflict-class code (the exact code is NOT RE-VERIFIED) (`:88-94`; service `:34-35`) |
| GET | /api/v1/company/branches/{id} | `company.branches.view` (that branch) | 200 branch + ETag | 403, 404 | `:81-86`; service `:27-29` |
| PUT | /api/v1/company/branches/{id} | `company.branches.update` (that branch) | 200 branch + ETag | 400, 403, 404, 409, 412, 428 | `:96-102`; service `:38-39` |
| POST | /api/v1/company/branches/{id}/deactivate | `company.branchstructure.activate` (company); also `company.branchstructure.designate` when `newMainId` is given | 200 branch + ETag | 400 invalid_if_match, 403, 404, 409, 412, 428 | body `{newMainId}` optional (`:9`, `:104-110`; service `:42-45`) |
| POST | /api/v1/company/branches/{id}/activate | `company.branchstructure.activate` | 200 branch + ETag | 400, 403, 404, 409, 412, 428 | `:112-118`; service `:49-50` |
| POST | /api/v1/company/branches/{id}/make-main | `company.branchstructure.designate` | 200 branch + ETag | 400, 403, 404, 409, 412, 428 | `:120-126`; service `:53-54` |

## Notes
Branch body fields: `id,code,nameAr,nameEn,isActive,isMain,activationEpoch,seeded,addressLine1,addressLine2,city,region,postalCode,phone,email,website,revision,createdAtUtc,updatedAtUtc` (`:48-55`). The meaning of `activationEpoch` is not described in this file.

## Sources
- `src/backend/Hasm.Api/Company/BranchEndpoints.cs:24-139`
- `src/backend/Hasm.Infrastructure/CompanyConfiguration/BranchManagementService.cs:18-61`
- `src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs:251-255`
