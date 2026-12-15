# V4 real-backend E2E: test roles for non-preset permissions (2026-12-15)

Audience: Local V4 phases (reports, bank-reconciliation workbench, recurring runs, allocation read). Source of the route-to-code facts: `V4-ENDPOINT-READINESS-2026-12-15.md` section 1/2 and `PermissionCatalog.cs`. Status: the offline test passes; a real-backend run is NOT VERIFIED (not run on the Cloud VM).

## Mechanism (TEST ONLY)
The harness approval broker (`src/frontend/e2e-fullstack/harness/orchestrate.mjs`, loopback, per-run token) route `POST /seed-fixture-role-permissions` inserts permission codes into a NON-preset role of company A (SQL guard: role id, company A, no preset key) in the disposable system database. No production code, preset, `PermissionCatalog`, policy or endpoint is touched; the API creator-holds guard stays as is.
Body: `{ "roleId": "<uuid>", "permissions": ["company.reconciliation.view", ...] }`. `permissions` is optional (omitted = `company.cheques.view` + `company.receivables.view`, the old E2E-017 behaviour). Every code must be in the FIXED allowlist `harness/fixture-permissions.mjs`; anything else answers 400 `invalid_permissions`. SQL is built only from allowlist constants. Unknown role or other company: 404.

## Recipe in a spec (see `specs/e2e-017*.ts`)
1. Create the role through the real API with a code the admin holds: `POST /api/v1/access/roles` `{ name, permissions: ["company.branches.view"] }` (201, keep `id`).
2. Assign it: `POST /api/v1/access/assignments` `{ userId, roleId, scope: "branch", scopeId }` (or company scope; branch-scoped codes need the matching scope) (201).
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
| company.printtemplates.design / .print | R18 print library (any printtemplates code), R19 standard templates (design) |
| company.stocktracking.view / .export | R11 tracking reports |
| company.stockbalance.view / .export | R12 valuation export (needs both; view is held by Company Admin, export is not) |
| company.documentreports.export | R3, R4 exports |
| company.numbering.export | R8 export |
| company.allocations.view | allocation read surface |
| company.reportdesigner.run | R20 designs list (still 501 `report_designer_not_enabled` until a store exists) |

## What stays impossible
Not allowlisted, so the broker returns 400: every `*.approve`, `*.resolve`, `*.request` (reservation codes), `*.configure`, `*.allocate`, `*.unallocate*`, `*.import/match/review/acknowledge`, `*.retry`, create/update/skip/register/transition, publish/retire/share, migration/fx/access/admin codes. Write routes stay closed or 501 by design (D-214; allocation writes, recurring retry, statement import). Preset policy is unchanged: a default Company Administrator still gets 403 on these routes (assert that as the "ungranted" half, as E2E-017 does). The offline test `harness/fixture-permissions.test.mjs` (`node --test`) fails if an allowlisted code is missing from `PermissionCatalog.cs` or a forbidden class is added. Adding a code needs a lead/security review.
