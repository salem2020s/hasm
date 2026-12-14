# Company selection and access control (`/api/v1/companies`, `/api/v1/session/company`, `/api/v1/access/*`)

Status: WIRED. Shared behaviour: [CONVENTIONS](../CONVENTIONS.md). The company is NEVER taken from the request: it comes from the server-side session (set only through `POST /api/v1/session/company` after a membership check) and is re-validated on every call. Every operation is authorized inside `AccessService`; the endpoints only translate results (`src/backend/Hasm.Api/Access/AccessEndpoints.cs:62-66`). Body limit 16 KiB (`:69`).

Authentication tiers (`:75-98`):
- `/companies` and `/session/company` need an authenticated session only, so a user can always leave or change company.
- Everything under `/access` needs the MFA-verified policy.
- Creating a role, replacing a role's permissions, granting membership, assigning a role and setting the MFA policy additionally need a FRESH second factor (default 15 minutes, configuration key `Hasm:Auth:MfaFreshnessMinutes`).
- A privileged change can consume an `approvalRequestId` of the independent-approval framework (filed and approved offline by two different identity administrators); it is ignored for a change that is not privileged (`:14-20`).

Result mapping (`:104-114`): 403 with the service code or `forbidden`, 404 `not_found`, 400 with the service code or `invalid_request`, 428 `precondition_required`, 412 `revision_conflict` with `currentRevision`, otherwise 409 with the service code. `ResolveActor` answers `401 unauthenticated`, `409 company_selection_changed`, `409 company_not_selected` (`:119-130`).

## Routes
| METHOD | Path | Permission and scope | Success | Errors | Notes |
|---|---|---|---|---|---|
| GET | /api/v1/companies | authenticated session only | 200 `{companies[{id,nameAr,nameEn}]}` | 401 | the caller's accessible companies (`:172-177`) |
| POST | /api/v1/session/company | authenticated session; membership checked | 200 `{companyId}` | 400 invalid_request, 401 mfa_step_up_required or unauthenticated, 403 forbidden or mfa_enrolment_required | body `{companyId}`; an unknown company, no membership, a revoked membership and an unavailable company all answer the same 403; a refused selection keeps the previous company (`:179-193`) |
| DELETE | /api/v1/session/company | authenticated session | 204 | 401 | clears the selected company (`:195-200`) |
| GET | /api/v1/access/me | MFA-verified session; selected company | 200 `{companyId,grants[]}` | 401, 409 | the caller's own effective grants (`:204-214`) |
| GET | /api/v1/access/permissions | `access.roles.view` (company) | 200 `{resources[]}` | 403 | the permission catalog by resource, scope and actions (`:216-225`) |
| GET | /api/v1/access/roles | `access.roles.view` | 200 `{roles[]}` | 403 | role fields id, name, preset, presetKey, active, permissions (`:229-236`; `AccessService.cs:425`) |
| POST | /api/v1/access/roles | `access.roles.create`; fresh MFA | 201 role | 400, 403, 409 | body `{name,permissions[],approvalRequestId}` (`:238-244`; service `:433`) |
| PUT | /api/v1/access/roles/{id}/permissions | `access.roles.update`; fresh MFA | 200 role | 400, 403, 404, 409 | body `{permissions[],approvalRequestId}` (`:246-252`; service `:483`) |
| POST | /api/v1/access/roles/{id}/deactivate | `access.roles.delete` | 204 | 403, 404, 409 | `:254-259`; service `:560` |
| GET | /api/v1/access/members | `access.members.view` | 200 `{members[]}` | 403 | fields userId, login, displayName, state, grantedAtUtc (`:263-269`; service `:578`) |
| POST | /api/v1/access/members | `access.members.create`; fresh MFA | 201 `{userId,login,displayName}` | 400, 403, 404, 409 | body `{login,approvalRequestId}` (`:271-278`; service `:594`) |
| DELETE | /api/v1/access/members/{userId} | `access.members.delete` | 204 | 403, 404, 409 | query `approvalRequestId` consumed only when the revocation removes MFA-policy coverage (`:280-286`; service `:649`) |
| GET | /api/v1/access/assignments | `access.assignments.view` | 200 `{assignments[]}` | 403 | query `userId` optional (`:290-296`; service `:710`) |
| POST | /api/v1/access/assignments | `access.assignments.create`; fresh MFA | 201 assignment | 400 invalid_request, 403, 404, 409 | body `{userId,roleId,scope,scopeId,approvalRequestId}`; scope is one of `company`, `branch`, `warehouse`, `costcenter` (`:298-305`; service `:739`) |
| DELETE | /api/v1/access/assignments/{id} | `access.assignments.delete` | 204 | 403, 404, 409 | query `approvalRequestId` as for members (`:307-313`; service `:841`) |
| GET | /api/v1/access/audit | `access.audit.view` | 200 `{entries[]}` | 403 | query `limit` (default 100), `before` (id cursor); entry fields id, occurredAtUtc, actorUserId, targetUserId, roleId, event, detail (`:317-326`; service `:912`) |
| GET | /api/v1/access/mfa-policy | `access.mfapolicy.view` | 200 policy + ETag | 403 | `policy` is `off`, `roles` or `all`; fields policy, roleIds, revision, updatedAtUtc (`:142-158`; `Identity/MfaPolicyService.cs:51`) |
| PUT | /api/v1/access/mfa-policy | `access.mfapolicy.update`; fresh MFA | 200 policy + ETag | 400 invalid_request or invalid_if_match, 403, 409, 412, 428 | body `{policy,roleIds[],approvalRequestId}` (`:160-168`; service `:150`) |

## Notes
- The business rules that make a role, assignment or revocation conflict (for example last-administrator protection) live in `AccessService` and are NOT DESCRIBED here beyond the generic 409.
- No secret, token or TOTP value appears in any example of this file.

## Sources
- `src/backend/Hasm.Api/Access/AccessEndpoints.cs:13-327`
- `src/backend/Hasm.Infrastructure/Access/AccessService.cs:421-912`
- `src/backend/Hasm.Infrastructure/Identity/MfaPolicyService.cs:51`, `:150`
- `src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs:231-243`
