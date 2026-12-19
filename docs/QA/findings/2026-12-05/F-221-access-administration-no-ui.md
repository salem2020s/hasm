# F-221 User, membership, role and role-assignment administration has no UI and no api-client functions

- **Finding ID:** F-221
- **Severity:** High
- **Classification:** Confirmed defect (approved requirement SRS 4 delivered backend-only)
- **Area:** 4 - features implemented technically but not reachable/usable by end users
- **Source commit:** 3dfb0f15bc244dc202b387bff3e3d8ab585c56a0

## Affected components
- `src/backend/Hasm.Api/Access/AccessEndpoints.cs:70-87` (permissions, roles CRUD, members, assignments, audit)
- `src/backend/Hasm.Api/Auth/AuthEndpoints.cs:35-37` (`POST /api/v1/admin/users`, `POST /api/v1/admin/users/{id}/state`)
- `src/frontend/packages/api-client/src/index.ts:1131-1138` (only `accessMe`, `getMfaPolicy`, `putMfaPolicy`, `listAccessRoles`)
- `src/frontend/apps/web/src/App.tsx:98-144` (route table has no users/roles/members/assignments route)

## Evidence
Backend exposes:
```
access.MapGet("/permissions"...); access.MapGet("/roles"...); access.MapPost("/roles"...);
access.MapPut("/roles/{id:guid}/permissions"...); access.MapPost("/roles/{id:guid}/deactivate"...);
access.MapGet("/members"...); access.MapPost("/members"...); access.MapDelete("/members/{userId:guid}"...);
access.MapGet("/assignments"...); access.MapPost("/assignments"...); access.MapDelete("/assignments/{id:guid}"...);
access.MapGet("/audit"...)
admin.MapPost("", CreateUser); admin.MapPost("/{id:guid}/state", SetState);
```
A route-by-route comparison of every backend `Map*` against every URL string in the api-client (script run during this audit) lists all of these as having no client function; only `/access/me`, `/access/roles` (read), `/access/mfa-policy` are called. `grep -rn "createUser\|grantMembership\|assignRole\|listMembers" src/frontend/apps` finds nothing outside tests. The preset `access-manager` and `access-auditor` roles (`PermissionCatalog.cs` presets: MembersView/Create/Delete, AssignmentsView/Create/Delete) therefore hold permissions that no screen exercises. `docs/DEVELOPMENT.md:582` confirms the only paths are `POST /api/v1/admin/users`, `Hasm.Admin bootstrap-admin`, `grant-company-admin` and `POST /api/v1/access/members`. SRS section 4 requires "RBAC with roles and detailed permissions and company/branch/warehouse scopes"; ROADMAP Phase 4.1 (lines 418-427) lists only MFA, AD/Kerberos, emergency account and second approval, i.e. no phase delivers a user/role administration screen. `docs/OWNER-DECISION-PACKAGE-2026-12-05.md` section 1 mentions only in passing that "there is no frontend roles editor", as a side remark of the preset-exclusion question, not as a decision about the missing screens. ROADMAP.md:595 lists only the cost-center role-assignment screen as open.

## Impact
An installation's second and later users, their company membership, role assignments (including branch/warehouse/cost-center scope), custom roles, deactivation of users and the access audit view can be operated only by hand-written authenticated HTTP calls (with CSRF header and MFA-fresh step-up for assignments) or offline `Hasm.Admin` commands. A normal company administrator cannot onboard staff or restrict them to a branch/warehouse from the product; per-scope RBAC (an SRS pillar) is not usable by end users.

## Recommended action
Plan an access-administration slice in the shared frontend (Users and memberships, Roles and permissions, Assignments with scope picker, Access audit), implementing existing endpoints only, with Tabs, step-up (`MfaFresh`) handling as in the MFA policy screen, and Web/Tauri parity. Record it in ROADMAP (Phase 4.1 follow-up) so it is not forgotten.

## Owner approval required
Yes for sequencing/scope (a new roadmap slice; ROADMAP phases are owner-reserved). The screen itself introduces no accounting rule.

## Confidence
High that no UI exists; medium on severity (depends on whether Release 1 intends CLI-only onboarding).

## Proposed verification tests
- api-client tests for each access/admin endpoint (If-Match, step-up retry).
- Component tests (AR RTL / EN LTR) for assigning a role at branch scope and for refusal codes (`cannot_grant_permission`, `cannot_modify_self`, `preset_role_immutable`).
- Playwright full-stack: administrator creates a user, grants membership and role, user signs in and sees only permitted menu entries.

## Duplicate check
Grepped OWNER-DECISION-PACKAGE-2026-12-05.md, INTEGRATION-STATUS.md, DECISIONS.md, ROADMAP.md, RESTART-HANDOFF.md, PHASE-4.1.md, WINDOWS-PREVIEW-2026-12-05.md for "user administration|roles screen|role editor|access administration|no screen|API-only". Only the side remark above (package section 1) and the cost-center assignment screen (ROADMAP:595) appear; no record that the general screen is planned or accepted as deferred. Not covered by other findings in the folder.
