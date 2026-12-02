# Export permission delegation: security design (D-355)

**STATUS: PROPOSAL pending independent security review. Nothing in this document is approved except the owner text quoted in section 0. No code, no migration, no schema change and no migration number is created or allocated by this document. The export stays fail-closed (offline grant only) until this design is independently reviewed, accepted and implemented in reviewed slices.**

Written 2026-12-02 against `origin/main` at `60a35daf`; revised after the independent security review of PR 404 (head 9a3e247b, request changes: M1-M5, L1-L8) and merged with the then current `main`. Line numbers below are those of `AccessService.cs` at `60a35daf`. Every code statement was read in the repository on that commit (paths and symbols are quoted so a reviewer can re-check them). Statements that were NOT verified are marked NOT VERIFIED. Assumptions are marked ASSUMPTION.

## 0. Approved text versus proposal

**Approved (owner decision D-355, 2026-12-02, Addendum 2 B2; PR 403 is merged, merge commit 573829be; D-355 is in `docs/DECISIONS.md` and `docs/OWNER-DECISIONS-2026-12-02.md` on `main`, as is D-339).** Owner words: "Approve option C only in its narrowest security-reviewed form. Preserve the general rule that users cannot grant permissions they do not possess. Introduce a strictly controlled, audited delegation mechanism for explicitly allowlisted assignment-only permissions, initially limited to company.stockbalance.export. Requirements: Only appropriately authorized company administrators may delegate this permission. No unrestricted permission-granting bypass. No cross-company, branch or warehouse scope escalation. No self-escalation or indirect escalation through role editing or assignment. No automatic grants to existing role presets. Export access must remain the intersection of view and export authorization. Server-side enforcement, audit records, revocation and adversarial authorization tests are mandatory. Independently review the security design before implementation. If the narrow design cannot satisfy these requirements, retain fail-closed behavior and propose a dedicated controlled role instead."

The eight requirements, numbered here for the decision test of section 4:

| Id | Owner requirement |
|---|---|
| R1 | the general rule "users cannot grant what they do not possess" is preserved |
| R2 | only appropriately authorized company administrators may delegate |
| R3 | no unrestricted permission-granting bypass (the mechanism is an explicit allowlist of assignment-only permissions, initially one code) |
| R4 | no cross-company, branch or warehouse scope escalation |
| R5 | no self-escalation or indirect escalation through role editing or assignment |
| R6 | no automatic grants to existing role presets |
| R7 | export access is the intersection of view and export authorization |
| R8 | server-side enforcement, audit records, revocation, adversarial authorization tests; independent review before implementation; fallback = fail-closed plus a dedicated controlled role |

**Everything in sections 1 to 6 below is a PROPOSAL of the design team**, except the statements of what the code does today (section 1), which are facts about `main`.

## 1. The exact gap and the invariant to preserve (facts about `main`)

### 1.1 The code and where it is held

* `PermissionCatalog.cs:149`: resource `company.stockbalance` is `ScopeKind.Warehouse` with actions View and Export, so `company.stockbalance.export` (`Codes.StockBalanceExport`, line 305) is a warehouse-scoped permission like its view code.
* `PermissionCatalog.cs` (`PresetRoles.Definitions`, Company Administrator entry): the Company Administrator preset is "every catalog code except" an explicit list that includes `StockBalanceExportCodes` (declared next to `ReconciliationCodes`). So the administrator holds `company.stockbalance.view` and does NOT hold the export code. No other preset contains it (D-339; unit test `StockMovementExportPermissionTests.cs` fails if a preset holds it).
* `PrivilegedAccess.cs`: `company.stockbalance` is in `OrdinaryResources` and Export is not in `PrivilegedActions`, so the export code is ORDINARY (not privileged) for MFA purposes today.

### 1.2 The invariant: `EffectivePermissions.CanGrant`

`PermissionCatalog.cs` (`EffectivePermissions.CanGrant`): a set of codes is grantable at a scope only if the actor `Has` every code for every target the grant would cover; unknown codes are never grantable. `AccessService` applies it at six places (lines 387, 437, 474, 560, 649, 748), each inside `BeginAdminAsync` (one transaction, the per-company advisory lock `AdministratorContinuity.LockCompanyAsync`, the actor re-evaluated inside the lock):

| Line (`AccessService.cs`) | Operation | Refusal code |
|---|---|---|
| 387 | `CreateRoleAsync`: `CanGrant(perms, Company)` | `cannot_grant_permission` |
| 437 | `SetRolePermissionsAsync`: `CanGrant(role.Permissions ∪ perms, Company)` (the editor must hold what the role has now and what it will have) | `cannot_grant_permission` |
| 649 | `AssignRoleAsync`: `CanGrant(role.Permissions, scope)` | `cannot_grant_permission` |
| 474, 560, 748 | `DeactivateRoleAsync`, `RevokeMembershipAsync`, `RevokeAssignmentAsync`: the same test is reused as a "may not touch a more privileged target" guard | `cannot_grant_permission` / `target_has_higher_privileges` |

Further guards in the same flows: `cannot_modify_self` (in `AssignRoleAsync` and `RevokeAssignmentAsync`), preset roles and their permissions are immutable (`SetRolePermissionsAsync` line 433, database trigger `f_73f996bc` of migration 0004), assignments are revoked and never deleted (trigger `f_69804ba6`), `access.assignments.create` is a company-wide requirement, the endpoint `POST /api/v1/access/assignments` requires fresh MFA (`AccessEndpoints.cs`, `MfaFreshPolicy`).

### 1.3 Why the export code cannot be granted today

Because the Company Administrator does not hold `company.stockbalance.export`, every ordinary route is closed to everyone: an administrator cannot create a role containing it (line 387), cannot add it to a role (437), and cannot assign a role containing it (649). Today the code can reach a user only by direct SQL with the privileged database account: `Hasm.Admin` has NO command for this code (its offline commands cover the preset roles only), and the tests insert the role-permission rows directly (`StockMovementExportTests.cs`, lines 27 and 43). This is the same fail-closed state as the cash voucher and purchasing codes (the comment above `CashVoucherCodes` in `PermissionCatalog.cs`, D-254). D-339 recorded the gap as an open owner item; D-355 answers it. The owner text of section 4 of `docs/OWNER-DECISIONS-2026-12-02.md` ("authorized company administrators may assign it explicitly through the approved RBAC model") is currently not achievable.

### 1.4 What the export enforces at query time (already implemented)

`StockBalance.cs`, `StockBalanceManagementService.MovementExportAsync`: it loads the caller's effective permissions, computes `visible` (warehouses where the caller `Has` `company.stockbalance.view`, `VisibleAsync`) and keeps `allowed = visible ∩ { w : Has(export, Warehouse(w)) }`; `allowed.Count == 0` is `forbidden`; the query is restricted INSIDE the database query to `allowed`. So R7 (intersection) is already enforced server-side per warehouse. Permissions are read from the database on every request (`LoadEffectiveAsync`; the doc comment states "Evaluated on every call (no cache)"); the session carries only user and company (`SessionContext`), never permissions.

### 1.5 Reading of the `docs/PHASE-3.8E*.md` files

There are no `docs/PHASE-3.8E*.md` files on `main` or on `origin/feature/phase-3-8e-export-permission`; the 3.8E record of this gap is D-339 (`docs/DECISIONS.md`) and `docs/OWNER-DECISIONS-2026-12-02.md` section 4.

### 1.6 Two facts that shape the design

1. **Possession is not enough once a holder exists.** Today nobody can hold the code except by an offline grant, so the "must possess" rule is vacuous for it. But after any grant, a holder who also has `access.roles.create`/`update` or `access.assignments.create` company-wide would, by the unchanged rule, be able to pass the code on (they possess it). A delegation mechanism that merely made the code obtainable would turn the code into an ordinary transferable permission. The design therefore MUST make the allowlisted code non-transferable by the ordinary paths even for holders (section 2.2).
2. **The legacy access-audit table has `CHECK (event_code BETWEEN 1 AND 7)`** (migration 0004, constraint `k_4e027754` on `t_dcb6ad92`), and `AccessEvent` ends at 7. New access event codes therefore cannot be written without a schema change; the migration runner refuses DROP (CLAUDE.md, integration principles). The no-schema design reuses events 6 and 7 (section 2.7).

## 2. Proposed mechanism (PROPOSAL)

### 2.1 Overview

A code-only, allowlisted notion "assignment-only permission": a permission that can reach a user ONLY through one dedicated, audited delegation action, and never through role creation, role editing, ordinary role assignment, presets or any other path. Initial allowlist: exactly `company.stockbalance.export`. A compile-time constant, in the catalog code; no database table, no configuration, no API to extend it. Adding a second code later is a code change with its own review.

### 2.2 What "assignment-only" means (the choke point)

Single choke point: `EffectivePermissions.CanGrant`. Proposed semantics:

* `CanGrant` returns **false for any set containing an assignment-only code, regardless of what the actor holds**. A holder of the code therefore cannot create, edit or assign a role containing it (lines 387, 437, 649 all refuse with `cannot_grant_permission`). R1 stays literally true: nobody may grant what they lack, and in addition the ordinary paths refuse to grant the code at all.
* The two removal sites that mean "may the actor remove this target" (560, 748; 474 `DeactivateRoleAsync` is NOT moved, see below) must NOT use the escalation test for the allowlisted code, otherwise a delegation could never be revoked or a delegatee's membership removed (`target_has_higher_privileges` would block it, because the administrator does not hold the code). They use a second method, proposed name `CanRemove`, that ignores assignment-only codes and applies the unchanged possession test to every other code. Removing power is not escalation.
* **Order inside `CanGrant` (M5):** the allowlist refusal comes BEFORE the "coarser resource is inert" `continue` (`PermissionCatalog.cs` lines 520-521); otherwise a role containing the code assigned at Branch or CostCenter scope would pass as inert and the carrier (or a mixed role) could be assigned there. The refusal applies at every scope kind.
* **`DeactivateRoleAsync` (line 474) is NOT moved to `CanRemove` for the carrier (M3):** it explicitly refuses the carrier role id (`carrier_role_protected`), so a holder of `access.roles.delete` cannot kill every delegation. Other roles keep the unchanged test. `CanRemove` serves only the two removal sites that target assignments or members (lines 560 and 748).
* No preset contains the code (unchanged, R6). The Company Administrator exclusion list and the unit test that fails if any preset holds it stay as they are; one more test asserts `CanGrant([export])` is false even for an actor holding it.
* (Defence in depth, M1: at delegation time `CanGrant(role.Permissions \ allowlist, scope)` is also applied to the carrier's non-allowlisted codes, which is vacuously true for a correct carrier.) The ordinary role listing may show a role containing the code (it is a normal role row); it cannot be edited or assigned by ordinary actions.

### 2.3 Who may delegate

Existing permissions only, no new super-permission. The delegation action `DelegateAssignmentOnlyPermissionAsync(actor, company, targetUser, code, scope)` requires, all inside `BeginAdminAsync` (company advisory lock, actor re-read inside the lock):

1. the code is on the allowlist (else `permission_not_delegable`);
2. the actor holds `access.assignments.create` company-wide (same requirement as `AssignRoleAsync`, line 632);
3. the actor holds `company.stockbalance.view` for the requested scope (section 2.4), checked with the unchanged possession test on the VIEW code: the delegator can only delegate export over data they may see themselves (this is the "scopes the delegator administers" rule; ASSUMPTION: "administers" is read as "may view");
4. the actor is a usable Company Administrator of this company, i.e. holds the preset Company Administrator role company-wide (the definition already used by `AdministratorContinuity`). Owner text says "appropriately authorized company administrators"; this is the literal reading and the conservative default. Open question Q1 asks whether (2) and (3) alone suffice.
5. the target is not the actor (`cannot_modify_self`, same as ordinary assignment: no self-delegation);
6. the HTTP endpoint (proposed `POST /api/v1/access/delegations`) uses `MfaFreshPolicy` exactly like `POST /access/assignments`.

The Access Manager preset (assignments create/delete, members, roles view) fails (3) and (4): it cannot delegate. The export holder cannot delegate onward unless they are themselves a qualifying administrator (then it is the administrator rule acting, audited).

### 2.4 Scope rules

* Allowed scopes: `Warehouse(id)` or `Company`. The resource is Warehouse-scoped, so a Branch- or CostCenter-scoped grant is inert in `EffectivePermissions.Has` (the grant scope must equal the target kind); the action refuses them (`scope_not_supported`) instead of recording an inert grant.
* A Warehouse scope is accepted only if the company data confirms the warehouse exists in THIS company and is active (`ScopeStateAsync`, as `AssignRoleAsync` lines 637-644), and the activation epoch is recorded on the assignment (`WarehouseScopeEpoch`); a later deactivation or reactivation makes the grant inert for good (`ScopedGrantIsLiveAsync`). No new mechanism.
* A Company scope is accepted only if the actor can view company-wide: `CanGrant([company.stockbalance.view], Company)` (the unchanged test on the view code; the allowlist rule of 2.2 applies only to the delegated code). A delegator who can see only warehouse W can delegate only at W. No widening is possible: the requested scope is checked against the delegator's own view scope, not against anything the target holds.
* The company comes only from the session (`ResolveActor`), never from the request; the assignment row, the carrier role and the target membership are all looked up with the company filter, so another company's objects are indistinguishable from nonexistent ones (R4, no IDOR).

### 2.5 Intersection with view, at query time

Unchanged and already enforced (section 1.4): the delegation grants only the export code and never view. At every export request, `allowed = visible ∩ exportable` is computed from fresh effective permissions, per warehouse. Consequences: export delegated company-wide but view only at W yields W; export at W with view company-wide yields W; export without view yields `forbidden`; losing view later silently makes the export inert. The delegation action does not require the target to hold view at delegation time (ASSUMPTION; inert grants are harmless, and requiring it would add an order dependency); the UI should show "no view access: export inactive" (Q3).

### 2.6 Data model: no schema change is needed (preferred design)

The existing tables are reused; a "delegation" is an ordinary `RoleAssignment` row (user, company, role, scope, granted_by, granted_at, revoked_at, revoked_by, scope epoch) of a **carrier role**:

* Carrier role: a custom (non-preset) role of the company, identified **ONLY by a deterministic id** derived from (company id, permission code) (a name-based UUID, so it cannot collide across companies or codes). It is created lazily by the delegation action with the existing role and role-permission statements (the immutability triggers of migration 0004 restrict preset roles only). Audited as `RoleCreated` (event 3) with detail `delegation carrier; permissions: company.stockbalance.export`. **At every delegation, inside the company lock, the action re-reads the row with that id and requires: `company_id` equals the session company, `preset_key` is NULL, `IsActive`, and its permission set is exactly `{code}`; otherwise it fails closed with `carrier_role_unavailable` (M1).** A look-alike custom role with a different id is never a carrier, whatever its name or content; a pre-existing offline-created role holding the code is not a carrier either (it has its assignments stay revocable (the role itself cannot be deactivated, see A39), never editable or assignable).
* **No name dependency (M2).** Role names are unique per company, case-insensitively, including inactive roles (`k_8bc611fb`, migration 0004), and roles cannot be deleted or renamed, so a fixed name could be squatted by any holder of `access.roles.create`, which would permanently deny delegation. The carrier's name is therefore derived from its id (for example `delegation-` plus the id in the form the name check accepts); on a name collision the action retries with a RANDOM unpredictable suffix of at least 8 random hex characters (the name-based id and so a derived name or a sequential suffix can be pre-computed and squatted in advance, because the namespace is public and members can read the company id), within `MaxRoleNameLength` (100) and the name check, with a bounded number of retries and fail closed (`carrier_role_unavailable`) after the bound; the name is display text only and never an identity. A test pins this (A33).
* Because of 2.2, no ordinary action can edit, assign, deactivate or recreate the carrier role, so its content cannot drift: `SetRolePermissionsAsync` refuses (`role.Permissions` contains the code); `AssignRoleAsync` refuses; ordinary `DeactivateRoleAsync` on a carrier role is refused (`carrier_role_protected`); the carrier is never deactivated, the kill switch of 2.8 revokes assignments and leaves it active.
* Uniqueness: the existing one-active-assignment index (`UniqueActive`) makes a repeat delegation of the same (user, role, scope) a `Conflict already_assigned`; stale-epoch assignments are retired and audited exactly as `AssignRoleAsync` does.
* Same-company check: the trigger `f_69804ba6` already refuses an assignment of a role of another company.

**Why this satisfies "no schema":** provenance (who, when) is `granted_by/granted_at`, revocation is `revoked_by/revoked_at`, scope is `scope_kind/scope_id/epoch`, and "this is a delegation" is derived from the carrier role. **What it cannot represent:** an expiry date, a reason text, a distinction between a delegation and an offline-granted assignment of the carrier role (the listing and the detective query of 2.10 therefore report the active assignments of the carrier AND of ANY role containing an allowlisted code, so offline grants and pre-existing mixed roles are visible too), and a dedicated audit event code (section 2.7).

**Fallback data model (only if the reviewer rejects reuse): minimal table.** A table `delegated_permission_grant(id, company_id, user_id, permission_code, scope_kind, scope_id, scope_epoch, granted_by, granted_at, revoked_by, revoked_at, UNIQUE active (company, user, code, scope))` read by `LoadEffectiveAsync` as a third grant source (like the cost-center table), with append-only/revoke-only triggers, plus widening `k_4e027754` or a new audit table for new event codes. **Migration status (explicit): any RBAC schema change, including this table and any change to the access-audit constraint, is NOT covered by D-354 (that scoped authorization lists only the S4d-6 and S4d3-5 accounting migrations). It needs its own explicit owner migration approval, the system-database contiguous numbering, an independent database-safety review and the standard migration tests. No number is allocated here.** The no-schema design is preferred precisely because it needs none.

### 2.7 Audit records

Reuse the existing audit pipeline unchanged: `WriteAuditAsync` writes the legacy `AccessAudit` row and the hash-chained company-stream event in the same transaction; a failure to write the chained event abandons the mutation (`WriteAuditAsync` doc comment). Event codes are limited to 1..7 by the legacy constraint (section 1.6), so:

| Operation | Event | Actor | Target user | Role | Detail (proposed, structured text, no secrets) |
|---|---|---|---|---|---|
| carrier role created (first delegation in a company) | `RoleCreated` (3) | delegator | none | carrier role | `delegation carrier; permissions: company.stockbalance.export` |
| delegation | `RoleAssigned` (6) | delegator | delegatee | carrier role | `delegated: company.stockbalance.export; scope: warehouse <id>` or `scope: company` |
| revocation by action | `RoleAssignmentRevoked` (7) | revoker | delegatee | carrier role | `delegation revoked: company.stockbalance.export; scope: ...` |
| revocation by membership removal / stale epoch | existing `RoleAssignmentRevoked` rows (unchanged code paths) | | | | |

The prefix `delegated:` / `delegation revoked:` is a human-readable marker only: consumers (reports, the detective query of 2.10) identify delegations by `role_id` = the carrier id, never by the text. The detail is server-generated; no user free text reaches the access-audit detail. A dedicated event name is not available without a schema change; if the reviewer requires one it is part of the fallback migration (Q5). Refused attempts are NOT audited by the existing access flows (`Denied` writes nothing). No existing non-access pipeline was found that records them without a schema change (NOT VERIFIED beyond the access and report-export code read); this design keeps the convention (ASSUMPTION), refusals are covered by the adversarial tests, and the acceptance record must state this limitation. Q4 stays open. Use of the export itself is already audited by `ReportAuditEvents` 1110 (exported), 1111 (refused), 1112 (failed) (`ReportExport.cs`), so every export by a delegatee is attributable.

### 2.8 Revocation

* Dedicated action `RevokeDelegationAsync(actor, company, assignmentId)` (or the ordinary `RevokeAssignmentAsync` made to accept carrier assignments through `CanRemove`): requires `access.assignments.delete` company-wide; revoking does NOT require the delegator to hold view at the scope (removal is always allowed); `cannot_modify_self` applies; the assignment is looked up with the company filter; the row is revoked (never deleted), audited as `RoleAssignmentRevoked`.
* `RevokeMembershipAsync` revokes all assignments of the member in the same transaction (existing code), so a removed member cannot be resurrected by re-adding the membership.
* Immediate effect: permissions are read from the database on every request with the company advisory lock serializing the mutation; sessions hold no permission claims (section 1.4). The next request after the commit is refused. Known residual: an export already past its authorization check keeps streaming from its snapshot (the document owns a repeatable-read snapshot); revocation does not abort it. The window is one request; it must be stated in the review record (Q6 asks whether abort-on-revoke is wanted).
* **Kill switch (M3).** An explicit audited action "revoke all delegations of this permission": requires the Company Administrator preset company-wide and fresh MFA; it REVOKES every active carrier assignment of the company (one `RoleAssignmentRevoked` event-7 row each, with the marker) and leaves the carrier role ACTIVE, so delegation remains possible afterwards and no deactivated carrier can ever exist; there is no resurrection path (revoked rows are never reactivated; a later delegation creates a new row). Ordinary role deactivation refuses the carrier (2.2).
* A user disabled or locked after a delegation and later re-enabled regains the export if the assignment was not revoked (the disabled state only suspends evaluation, `requireActiveUser`); this is stated behavior (A36), not a defect. Revoke explicitly to end the delegation.

### 2.9 Escalation analysis (R5)

| Path | Analysis under the proposal |
|---|---|
| Self-escalation by the delegator | `cannot_modify_self`; the carrier assignment never goes to the actor |
| Role edit adding the code to another role | `CanGrant` false for the code even for holders (2.2) |
| Role create containing the code | same |
| Edit of the carrier role itself | refused (role holds the code; preset-like immutability for the carrier role is behavioral, enforced by the choke point) |
| Ordinary assignment of the carrier role | refused by `CanGrant` (2.2) |
| Transitive re-delegation by a delegatee | the action requires `access.assignments.create` company-wide, Company Administrator and view-at-scope; possession of export is neither required nor sufficient |
| Preset copy / new preset | presets are code and migrations; the Company Administrator exclusion and the unit test stay; no code path copies a role's permissions with a different `CanGrant` |
| Indirect self-escalation through a third administrator (M4) | RESIDUAL, see 2.10 |
| Impersonation | no act-as or impersonation feature exists in `src/backend` (grep for impersonat/act-as: no match; NOT VERIFIED beyond that search); any future one must not carry delegation rights |
| Concurrent edits | all mutations take the company advisory lock and re-read the actor inside it (`BeginAdminAsync`); a delegator who loses administrator rights or view between request and commit is evaluated after the lock; uniqueness index gives `already_assigned` |
| Deactivated or locked user | `LoadEffectiveAsync(requireActiveUser: true)` yields no grants for a non-active user; delegation to a non-active-member is refused (`member_not_found`) |
| Revoked/removed member re-added | assignments were revoked with the membership; nothing resurrects |
| Warehouse deactivated or reactivated | epoch mismatch makes the grant inert permanently (`ScopedGrantIsLiveAsync`) |
| Cross-company | company from the session; role, assignment, membership, warehouse looked up with the company filter; carrier role per company; the trigger refuses cross-company role assignment |
| License / Trial limits | no license or Trial check exists in `src/backend/Hasm.Infrastructure/Access/*.cs` (grep: none). The delegation creates no member, role count aside from one system carrier role per company, and no new feature; Trial role cap: CLOSED, none exists (Q7) |
| Direct SQL / administrative tool | out of scope: the offline administrative path is unchanged and privileged by definition |
| Frontend | the `auth.canAny('company.stockbalance.export')` button is a convenience; the server decides (D-339) |

### 2.10 Residual of R5: reciprocal delegation (M4) and OWNER ITEM

`cannot_modify_self` blocks only the direct path. A Company Administrator A can make B a Company Administrator (`AssignRoleAsync` passes `CanGrant` at line 649: A holds everything that preset holds) and B can then delegate export to A. This is inherent to ANY delegable grant between administrators who may administer each other; the design cannot remove it without removing the delegation. It is bounded: the export is ordinary, non-privileged read data of stock the administrator can already view (the intersection rule), every step is audited, and it needs two accounts. Proposed mitigations: (a) a **detective** audit query over the access audit and assignment tables: report any delegation whose target holds an assignment `granted_by` the delegator, or whose target delegated to the delegator (reciprocal), and any delegator/target pair where the target's Company Administrator assignment was granted by the delegator; (b) OPTIONAL preventive rule, default OFF pending the reviewer: refuse a delegation whose target is the `granted_by` of the delegator's own active Company Administrator assignment. Test A31 pins the behavior.

**R5 status: MET WITH RESIDUAL. Owner acceptance of this residual is required and is an OWNER ITEM; this document does not accept it.** If the owner declines it, the owner-text fallback applies: a dedicated controlled role, which needs a system migration NOT covered by D-354 and new `Hasm.Admin` commands (none exists today for this code).

## 3. Adversarial test plan (PROPOSAL; written before implementation, all server-side)

Unit (`AccessModelTests` style, no database) and integration (`Hasm.Database.IntegrationTests`, the isolated 5433 cluster only; `AccessApiTests` style for the HTTP layer). Expected refusals are the code in the last column.

| # | Attack | Expected |
|---|---|---|
| A1 | holder of export (offline-granted) with roles.create creates a role containing the code | `cannot_grant_permission`, no row |
| A2 | holder with roles.update adds the code to a custom role | `cannot_grant_permission`, role unchanged |
| A3 | holder with assignments.create assigns the carrier role by `AssignRoleAsync` | `cannot_grant_permission` |
| A3b | ordinary `AssignRoleAsync` of the carrier, and of a mixed role containing the code, at Branch and at CostCenter scope (the allowlist refusal comes before the inert-skip) | `cannot_grant_permission`, no row |
| A4 | administrator (no export) creates/edits/assigns a role with the code | `cannot_grant_permission` (unchanged) |
| A5 | `CanGrant([export])` for an actor holding it company-wide | false (unit) |
| A6 | non-administrator with assignments.create and view delegates | refused (`forbidden`) |
| A7 | Access Manager preset delegates | refused |
| A8 | administrator delegates to self | `cannot_modify_self` |
| A9 | delegator with view only at warehouse W delegates company-wide | refused |
| A10 | delegator with view at W delegates at warehouse V | refused |
| A11 | delegation at Branch or CostCenter scope | `scope_not_supported`, no row |
| A12 | scope id of another company's warehouse / unknown / inactive warehouse | `scope_not_verifiable`, no row |
| A13 | company id in the body differs from the session company | ignored (session wins); other company's objects 404 |
| A14 | delegate a code not on the allowlist (e.g. `company.cashvouchers.update`, a view code) | `permission_not_delegable` |
| A15 | delegatee re-delegates | refused (needs administrator rights) |
| A16 | edit the carrier role's permissions (add view, add another code, remove the export code) | refused |
| A17 | ordinary deactivation of the carrier role by an actor without the dedicated action | `carrier_role_protected` (as A34); the carrier is never deactivated |
| A18 | delegate to a deactivated, locked, revoked-member or non-member user | `member_not_found`; a user disabled after delegation has no effective export |
| A19 | delegation without fresh MFA | step-up required (HTTP) |
| A20 | revoke and check the next request | export `forbidden` at once (same test, no token refresh); no stale cache |
| A21 | revoke membership, re-add membership | no export; assignment stays revoked |
| A22 | warehouse deactivated then reactivated | delegation inert after reactivation |
| A23 | export with delegation but without view; with view only at W and export company-wide; export only at W and view company-wide | `forbidden`; rows of W only; rows of W only; no row, count, subtotal or total of other warehouses (intersection, all three formats) |
| A24 | two concurrent delegations of the same (user, scope); delegate versus concurrent revocation; delegate versus concurrent loss of administrator rights of the delegator | exactly one succeeds / serialized outcome consistent with the post-lock state, no orphan or duplicate row |
| A25 | revoke another company's assignment id | 404 `assignment_not_found` |
| A26 | revoke with an administrator lacking the code (the `target_has_higher_privileges` trap) | succeeds (CanRemove) |
| A27 | revoke membership of a delegatee by an administrator | succeeds (CanRemove), assignments revoked |
| A28 | preset invariants | no preset contains the code; Company Administrator definition equals its seed; no system migration touched |
| A29 | audit | exactly one `RoleAssigned` with the marker per delegation, `RoleAssignmentRevoked` per revocation, audit failure rolls the mutation back (existing pattern), detail contains no secrets; chain verifies |
| A31 | administrator A makes B a Company Administrator, B delegates export to A | succeeds (residual, 2.10); the detective query reports it; if the optional preventive rule is adopted: refused |
| A32 | carrier content drift (an extra or missing permission), inactive carrier, look-alike custom role with another id | `carrier_role_unavailable`, no row; the look-alike is never used |
| A33 | a holder of `access.roles.create` pre-creates the role name the carrier would use, in any letter case | delegation still works (name derived from the id or suffixed) |
| A34 | a non-administrator holder of `access.roles.delete` deactivates the carrier | `carrier_role_protected` |
| A35 | kill switch | every active carrier assignment revoked with one event-7 row each, carrier stays active, re-delegation works, old rows stay revoked |
| A36 | delegatee disabled then re-enabled | export returns while the assignment is active (stated behavior) |
| A37 | fresh MFA enforced identically on the desktop bearer-token path | step-up required on both |
| A38 | an Access Manager revokes an administrator's delegation (Q9 default) | allowed (removal), audited |
| A39 | a pre-existing mixed custom role containing the code | neither editable nor assignable; ordinary deactivation REFUSED for everyone (`CanGrant` is false for the allowlisted code; accepted and documented; `CanRemove` is NOT extended to deactivation or to the carrier id); its assignments remain revocable through `CanRemove` |
| A40 | static test: no writer of the role-permission or assignment tables exists outside `AccessService` (and the administrative tool) | test fails on any other writer |
| A30 | the existing `StockMovementExportTests` / `StockMovementExportPermissionTests` | unchanged and green |

Mandatory server-side tests also include a catalog-shape test that fails if the allowlist has any code other than `company.stockbalance.export` without an accompanying review-record entry (test pins the list).

## 4. Decision test: does the narrow design satisfy every owner requirement?

| Req | Satisfied? | How / limits |
|---|---|---|
| R1 possession rule preserved | Yes | `CanGrant` is unchanged for every non-allowlisted code; for the allowlisted code it is stricter (never grantable ordinarily) |
| R2 appropriately authorized administrators only | Yes, with ASSUMPTION | Company Administrator preset plus `access.assignments.create` plus view-at-scope; Q1 asks whether the preset requirement stays |
| R3 no unrestricted bypass | Yes | compile-time allowlist of one code; one dedicated action; no configuration or API to add codes |
| R4 no cross-company/branch/warehouse escalation | Yes | session company, company-filtered lookups, warehouse or company scope only, scope bounded by the delegator's own view scope, epoch-bound |
| R5 no self or indirect escalation | MET WITH RESIDUAL (owner acceptance required) | direct and role-based paths closed (2.9; A1-A3, A8, A15-A16); reciprocal delegation through a third administrator remains (2.10, A31) |
| R6 no automatic preset grants | Yes | unchanged exclusion and unit test; no preset or migration is touched |
| R7 intersection | Yes | already enforced per warehouse in `MovementExportAsync`; A23 pins it |
| R8 server enforcement, audit, revocation, tests, review | Yes, with two limitations | audit uses existing events 6/7 with a marker because new codes need a schema change (2.7), and refusals are not audited; in-flight export is not aborted on revocation (2.8) |

**Result: the narrow design satisfies every requirement without a schema change, with R5 met only with the residual of 2.10, which the owner must accept.** Limitations, not requirement failures: no dedicated audit event code (a schema change if the reviewer demands one); no expiry or reason field; the carrier role is identified by its deterministic id rather than flagged; a one-request revocation window. If the independent reviewer concludes that a requirement cannot be met (for example, that reusing events 6/7 is not an acceptable audit record, or that the choke-point change in `CanGrant` is too invasive for the access core), the owner text applies: **retain fail-closed behavior and propose a dedicated controlled role**.

**Fallback (dedicated controlled role), trade-offs.** A preset "Stock Report Exporter" holding only `company.stockbalance.export` (and possibly view), seeded by a reviewed system migration with the paired-trigger pattern (as migration 0041 did for the Commercial Document Closer) and assigned OFFLINE through the administrative tool (a NEW command `grant-stock-report-exporter <login> <company-id>`, audited with no actor; no admin command exists for this code today). Pros: no change to `CanGrant` or any authorization code; same audit codes; precedent exists (0036, 0041). Cons: needs a system migration (own explicit owner approval, NOT covered by D-354); a company administrator still cannot delegate through the application (every grant needs the infrastructure operator, which is the very gap D-339 reported); scope is company-wide only unless the offline tool is given a warehouse-scope option (new code in the tool); no application-level revocation unless the tool also gets `revoke-`; an `export-only` offline path to the privileged database account for a routine business task. Until one of the two is built, the export remains offline-grant-only.

## 5. Open questions (conservative defaults)

| Q | Question | Conservative default adopted by this proposal |
|---|---|---|
| Q1 | Must the delegator be a Company Administrator (preset), or is company-wide `access.assignments.create` plus view-at-scope enough? | Require the preset (literal reading of "company administrators") |
| Q2 | Is "scopes the delegator administers" = "scopes the delegator may view"? | Yes (ASSUMPTION), view code checked with the unchanged possession test |
| Q3 | Should delegation require the target to already hold view at the scope? | No; inert without view; the UI shows the inactive state |
| Q4 | Must refused delegation attempts be audited? | No (matches current access flows); revisit in review |
| Q5 | Is reuse of audit events 6 and 7 with a marker an acceptable audit record, or is a dedicated event code (schema change, own migration approval) required? | Reuse 6/7, no schema change |
| Q6 | Must revocation abort an export already streaming? | No; document the one-request window |
| Q7 | Do Trial or license limits cap the role count or members, so that one carrier role per company matters? | CLOSED: the Trial restrictions (`ConfigurationPolicies.cs`) contain no role cap, and the users cap (2) is `NotEnforced`; the design adds one role per company and no user |
| Q8 | Should a delegation have an expiry date? | No (not in the owner text; no expiry column without a schema change) |
| Q9 | Who may revoke: any holder of company-wide `access.assignments.delete` (for example an Access Manager) or of `access.members.delete`, or only Company Administrators? Note: the kill switch's Administrator plus MFA requirement does not stop wholesale revocation, because assignments can be revoked one by one and `RevokeMembershipAsync` removes delegatees (`CanRemove` ignores the code) | `access.assignments.delete` company-wide, removal always allowed (removal of power is not escalation, matches ordinary revocation); the alternative is to require Company Administrator for carrier-assignment revocation too. OWNER ITEM |
| Q10 | Kill switch (revoke all carrier assignments; the carrier is never deactivated): allow with roles.update, or require Company Administrator? | Company Administrator plus fresh MFA, audited (M3) |
| Q11 | Is the export code to be classified as privileged (MFA) now that it is delegable? | No change (ordinary), the delegation action needs fresh MFA. NOTE FOR THE OWNER: because the code stays non-privileged, a delegatee may have no central MFA requirement (`IdentityStore.GetMfaRequirementAsync`) while able to bulk-export stock values; the default is kept and shown to the owner |

## 6. Implementation slicing (PROPOSAL; none starts before the independent review of this document)

0. **Independent security review of this document** (separate agent or session, full diff, recorded in `docs/review-records/`; verdict and findings; Opus-class for an RBAC change, per CLAUDE.md). Owner decisions needed only if the review selects the schema or fallback route.
1. **Choke point (no migration).** Allowlist constant; `CanGrant` refuses allowlisted codes; `CanRemove` for the TWO removal sites only (lines 560 and 748; `DeactivateRoleAsync` at line 474 is NOT moved, it refuses the carrier id and keeps `CanGrant` for other roles); unit tests A5, A26, A27 and the pinned-allowlist test; no behavior change for any other code (all existing access tests unchanged and green).
2. **Delegation and revocation actions (no migration).** Carrier role creation, `DelegateAssignmentOnlyPermissionAsync`, `RevokeDelegationAsync`, kill switch, new refusal codes with Arabic and English texts (D-310), service-level and PostgreSQL integration tests A1-A29, A3b and A31-A40 on the 5433 cluster.
3. **HTTP endpoints** (`POST /api/v1/access/delegations`, `DELETE /api/v1/access/delegations/{id}`, listing), fresh MFA, API tests A19, A13, A25.
4. **Shared frontend** (one React screen for Web and Tauri, UI-1 design system, existing `Tabs` rules, both locales; visual and localization QA): delegate and revoke, listing with scope, inactive-without-view indicator; shared component tests; typecheck, production build, Tauri compilation check.
5. **Regression and exact-head CI**, independent full-diff review of each slice, DECISIONS row at acceptance (not before).

Slice 0 to 3 need no migration. A schema route (fallback table, new audit codes) would be a separate slice 1b that cannot start without its own explicit migration approval (not D-354).

## 6b. Owner items raised by this design

1. Acceptance (or refusal) of the R5 residual of 2.10 (reciprocal delegation between administrators). Refusal means the dedicated controlled role of section 4, with a system migration not covered by D-354 and new `Hasm.Admin` commands.
2. Q11: the delegable export code stays non-privileged (no central MFA requirement for the delegatee).
3. Q9: may non-administrators (Access Manager and other holders of `access.assignments.delete` or `access.members.delete`) revoke delegations? Default yes (removal is always allowed); alternative: Company Administrator only for carrier assignments.
4. Q4: refused delegation attempts are not audited (the existing access flows write nothing for refusals).
5. Q5 if the reviewer insists on a dedicated audit event code (a schema change needing its own approval).

## 7. What this document does not do

It changes no code, no catalog, no preset, no migration and no protected file; it creates no DECISIONS row (it is a proposal; the decision is D-355 and the acceptance of a reviewed design will be recorded when it happens); it does not widen the export to any other report or code.
