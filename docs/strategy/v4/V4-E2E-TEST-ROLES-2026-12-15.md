# V4 real-backend E2E: test roles for non-preset permissions (2026-12-15)

Audience: Local V4 phases (reports, bank-reconciliation workbench, recurring runs, allocation read). Source of the route-to-code facts: `V4-ENDPOINT-READINESS-2026-12-15.md` section 1/2 and `PermissionCatalog.cs`. Status: the offline test passes; a real-backend run is NOT VERIFIED (not run on the Cloud VM).

## Mechanism (TEST ONLY)
The harness approval broker (`src/frontend/e2e-fullstack/harness/orchestrate.mjs`, loopback, per-run token) route `POST /seed-fixture-role-permissions` inserts allowlisted permission codes into a NON-preset role of company A (SQL guard: role id, company A, no preset key) in the disposable system database. No production code, preset, `PermissionCatalog`, policy or endpoint is touched; the API creator-holds guard stays as is.
Body: `{ "roleId": "<uuid>", "permissions": ["company.reconciliation.view", ...] }`. `permissions` is optional (omitted = `company.cheques.view` + `company.receivables.view`, the old E2E-017 behaviour). Every code must be in the FIXED allowlist `harness/fixture-permissions.mjs`; anything else answers 400 `invalid_permissions`. SQL is built only from allowlist constants. Unknown role or other company: 404.

## Recipe in a spec (see `specs/e2e-017*.ts`)
1. Create the role through the real API with a code the admin holds: `POST /api/v1/access/roles` `{ name, permissions: ["company.branches.view"] }` (201, keep `id`).
2. Assign it: `POST /api/v1/access/assignments` `{ userId, roleId, scope: "branch", scopeId }` (scope rules: the reconciliation, recurring, printtemplates, stocktracking, reportdesigner and numbering resources are COMPANY scope, so assign with `scope: "company"`; a branch assignment like E2E-017's will NOT grant them; stockbalance is WAREHOUSE scope; cheques, receivables, documentreports and allocations are branch scope) (201).
3. Seed: `await seedFixtureRolePermissions(roleId, ["company.reconciliation.view", "company.recurring.view"])` from `e2e-fullstack/support.ts` (200).
4. Sign in as that user, select company A, call the routes. Seed BEFORE the first authorized call (the assignment/scope epoch is genuine, as in E2E-017).
`seedChequesReceivablesViewPermissions(roleId)` remains as a thin wrapper.

## Allowlist and routes
| Code | Route / screen (readiness id) |
|---|---|
| company.receivables.view | R1, R2, R15 allocations read (403 even if malformed), R22 open items/ageing |
| company.cheques.view | R13 cheque report, R21 cheque due alerts, R22 cheques |
| company.reconciliation.view / .export | R6 commercial reconciliation, R14 bank reconciliation report (+export), R16 workbench reads |
| company.recurring.view | R17 recurring runs read |
| company.printtemplates.print | R18 print library (any printtemplates code). R19 (standard templates) needs `.design`, which is NOT allowlisted: it authorizes creating print templates (a write); R19 is not covered |
| company.stocktracking.view / .export | R11 tracking reports |
| company.stockbalance.view / .export | R12 valuation export (needs both; view is held by Company Admin, export is not) |
| company.documentreports.export | R3, R4 exports |
| company.numbering.export | R8 export |
| company.allocations.view | allocation read surface |
| company.reportdesigner.run | R20 designs list (still 501 `report_designer_not_enabled` until a store exists) |

## Privileged-by-resource codes: MFA and approval consequences
Six allowlisted codes are privileged by resource (`PrivilegedAccess.PrivilegedResources`): `company.reconciliation.view`, `company.reconciliation.export`, `company.recurring.view`, `company.stocktracking.view`, `company.stocktracking.export`, `company.reportdesigner.run`. The seeding bypasses the SA-01 dual approval that the API demands for privileged grants. Consequences read from the code (NOT run): the role counts as privileged, so the user is MFA-mandatory at login (`IdentityStore.cs` line 487, `MfaMandatoryReason.PrivilegedRole`) and later membership/assignment changes need approval (`AccessService.cs` line 602). The harness `signInApi` handles `mfa_required` only for admin, approver and dual (it holds TOTP secrets only for them), so a seeded fixture user without an authenticator (viewer, nobody, a new user) will probably not complete login after seeding: seed a privileged code only for a user that already has an authenticator, or sign in first. This is NOT VERIFIED against a real backend. The other allowlisted codes (cheques.view, receivables.view, printtemplates.print, stockbalance.view/export, documentreports.export, numbering.export, allocations.view) are not privileged by resource.

## Coverage
Preset wording: no preset holds these codes EXCEPT `company.stockbalance.view`, which Company Administrator holds. P2 bank-reconciliation workbench: only the `company.reconciliation.view` GETs are covered (session read, unmatched statement lines, suggestions, difference, flags, report; exports also need `.export`). The operate flows (open session, statement import, match/void, review, acknowledge) need `.match/.import/.review/.acknowledge`, which can NOT be seeded (not allowlisted), so they are NOT covered; without import the disposable database holds no statement lines, so the reads can show only empty or not-found states unless data is created another way.

## What stays impossible
Not allowlisted, so the broker returns 400 (positive rule: only actions view/export/print/run are allowed and the exact list is asserted in the test): every `*.approve`, `*.resolve`, `*.request` (reservation codes), `*.configure`, `*.allocate`, `*.unallocate*`, `*.import/match/review/acknowledge`, `*.retry`, create/update/skip/register/transition, publish/retire/share, migration/fx/access/admin codes. Write routes stay closed or 501 by design (D-214; allocation writes, recurring retry, statement import). Preset policy is unchanged: a default Company Administrator still gets 403 on these routes (assert that as the "ungranted" half, as E2E-017 does). The offline test `harness/fixture-permissions.test.mjs` (`node --test`) fails if an allowlisted code is missing from `PermissionCatalog.cs`, an action outside view/export/print/run appears, the exact list changes, or the role guard (company A, non-preset) is dropped. Adding a code needs a lead/security review.
