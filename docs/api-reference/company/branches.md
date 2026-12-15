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
Branch body fields: `id,code,nameAr,nameEn,isActive,isMain,activationEpoch,seeded,addressLine1,addressLine2,city,region,postalCode,phone,email,website,revision,createdAtUtc,updatedAtUtc` (`:48-55`). `activationEpoch` advances on every activation-state change; branch-scoped access assignments are effective only while the branch is active AND the epoch they recorded equals this value (`BranchModel.cs:13-17`). `seeded` is 4 for the main branch created by migration 0004, otherwise null.

## Request fields (create POST and update PUT; record `BranchInput`, validator `ConfigurationValidation.TryNormalizeBranch`)
Field errors answer with `{field, code}` pairs. A missing body gives `body` `required`. All fields are strings; they are trimmed and an empty string counts as absent.

| Field | Create | Update | Limits and codes |
|---|---|---|---|
| `code` | required (`required`); upper-cased; `^[A-Z0-9][A-Z0-9_-]{0,19}$` (`invalid_format`) | optional; a different value gives `immutable` (case-insensitive compare) | a duplicate or the Trial limit is a service-level conflict (exact code NOT re-verified) |
| `nameAr`, `nameEn` | at least one required (both fields report `name_required`) | same | at most 200 characters each (`too_long`) |
| `addressLine1`, `addressLine2` | optional | optional | at most 200 (`too_long`) |
| `city`, `region` | optional | optional | at most 100 (`too_long`) |
| `postalCode` | optional | optional | at most 20 (`too_long`) |
| `phone` | optional | optional | at most 30 (`too_long`); digits, `+ ( ) - .` and spaces, 5 to 30 characters (`invalid_format`) |
| `email` | optional | optional | at most 254 (`too_long`); shape `x@y.z` without spaces (`invalid_format`) |
| `website` | optional | optional | at most 200 (`too_long`); an absolute `http` or `https` URL with a host and no user info (`invalid_url`) |

Update replaces the whole data set: an omitted optional field is stored as absent (the validator builds `BranchData` from the body alone; the merge with the stored row was NOT re-verified). Deactivate takes an optional body `{newMainId}` (a GUID).

## Sources
- `src/backend/Hasm.Api/Company/BranchEndpoints.cs:24-139`
- `src/backend/Hasm.Infrastructure/CompanyConfiguration/BranchManagementService.cs:18-61`
- `src/backend/Hasm.Infrastructure/CompanyConfiguration/BranchModel.cs:4-20`, `BranchValidation.cs:7-57`, `ConfigurationValidation.cs:20-41`
- `src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs:251-255`
