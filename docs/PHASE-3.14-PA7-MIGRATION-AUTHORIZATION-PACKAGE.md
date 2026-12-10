# Phase 3.14 PA-7: Class B system migration authorization package (system migration 0046, Cash Approver preset)

Status: **PACKAGE FOR THE OWNER'S INDIVIDUAL AUTHORIZATION OF THE EXACT SQL (ODP-01 B, D-254 Option A, ODP-03 C / D-528). NOT AUTHORIZED. NOT FOR MERGE.** Branch `feature/3.14-pa7-local` (based on `origin/main` `881e022a`). The migration file exists ONLY on this branch; it must not be merged to `main` or applied to any database (production, development or test other than the disposable 5433 cluster) until the owner authorizes this exact diff. No PR is open. Nothing is activated: D-214 stays closed (no review row exists, so no voucher or transfer approval can run in any company), no existing role gains a permission, the preset is assigned to nobody, and no Admin command or API route for it exists.

## 1. Identity of the diff
| Item | Value |
|---|---|
| Final number (next free SYSTEM number on `origin/main`: the listing of `src/backend/Hasm.Infrastructure/SystemDatabase/Migrations/` ends at `0045_admin_approval.sql`, verified on the base) | **0046** (allocated by merge order; no other system migration is known to be open; not yet recorded in `docs/INTEGRATION-STATUS.md`, which is outside this branch's scope: record it at authorization). The SQL contains no generated name, so a renumber changes the file name, the generator constant `MIGRATION_FILE`, the allowlist entry (version, name, checksum) and the pinned counts, not the logic |
| Exact SQL file | `src/backend/Hasm.Infrastructure/SystemDatabase/Migrations/0046_cash_approver_preset.sql` (23 lines, 2600 bytes) |
| sha256 of the SQL file (LF) | `a92baf0b0f7c271afe555cf9c35d2f9d8eca425152fa88fe4f74e0f93c2d8a6b` (equals `MigrationScript.Checksum` and the allowlist entry) |
| Generator (single source, `--write` / `--check`, `--check` passes) | `tools/schema/system-0046-cash-approver-preset.cjs`, sha256 `c74c081ea6210f7f74986d208108f88f788ed30956d7d0047aeafbedf49deced`. No new physical name exists (only existing role and permission tables), so no `SystemSchema.*.cs` file is generated |
| Other files of the draft | `PermissionCatalog.cs` (`PresetRoles.CashApproverId` = `5c1b0f6e-0000-4a00-8000-00000000000d`, the definition; Company Administrator exclusion lists untouched), `MigrationSafety/ApprovedTriggerSwitches.cs` (ONE new allowlist entry, bound to number, name, checksum and the two triggers: a SAFEGUARD CHANGE, explicit owner approval and security review required), tests (below) |
| The diff is | purely ADDITIVE: one new role row and six permission rows; no existing row, role, function, trigger or constraint is replaced or modified |

## 2. What it does (impact)
* Creates ONE preset role `cash-approver` ("Cash Approver", company-less preset, active) and seeds six permission rows: `company.cashvouchers.approve`, `.reverse`, `.view` and `company.cashtransfers.approve`, `.reverse`, `.view`. Content follows the audit (a) suggested content (ASSUMPTION there, now a proposal for the owner): approve and reverse for vouchers AND transfers, view of the documents it decides on, nothing else.
* Least privilege: no create, update, submit or cancel code of either document (so the holder can never be the creator, editor or submitter through this role: separation of duties by role design, ON TOP of the PostgreSQL rule of migrations 0064 and 0065 that refuses the creator, last editor and submitter as approver for every writer), no cash account code, no purchasing, journal or approval-framework code. PRIVILEGED (approve and reverse are privileged: mandatory MFA).
* Not in Company Administrator (its definition and exclusion lists are unchanged; pinned by test). Assigned to nobody by the migration: no existing user gains a permission. The only later path is an audited offline grant (a post-authorization slice: the Admin `grant-cash-approver` and `revoke-cash-approver` commands through the 0045 independent-approval framework, NOT built here).
* The paired DISABLE/ENABLE TRIGGER pattern (D-254): both preset immutability triggers (role table `t_359332ac/r_d3408f58`, role-permission table `t_3e3d4119/r_2601e368`) are paused for exactly these inserts inside the migration's own transaction and re-enabled before it ends; the runner verifies the re-enable. Allowlisted by identity and checksum (one entry; any edit, renumber or additional switched trigger is refused).
* Inert: holding the codes activates nothing. The cash approval gate function of 0064/0065 is closed in every company (no review rows), and PostgreSQL refuses approval rows without it for every writer, owner included.
* Forward-only: the loader refuses DROP; undoing it would need a new, separately authorized migration. Before activation nothing depends on the role; the only reversal available is not applying the file (branch-only until authorized). Operationally, after merge, an unassigned role is harmless and any assignment is revocable offline.
* Isolation: a SYSTEM database change (roles are system data, shared by companies; assignments are per company), so there is no per-company database effect and no row-level-security claim.

## 3. Open points for the owner (none decided here)
* P-1 Content: one preset for both documents (proposed) or two (a voucher approver and a transfer approver)? A single preset means one grant approves both; two presets allow finer separation at the cost of more roles.
* P-2 Whether the preset should also carry the soft-closed posting permission (`company.journalsoftclosed.post`) once PA-1 is confirmed: NOT included (PA-1 not decided; a later additive migration can add a permission row).
* P-3 The Admin grant and revoke commands and the audit codes are a separate post-authorization slice; they need the approval framework of 0045 and are not drafted.
* P-4 CI: a `--check` step for this generator in the generator verification part of `backend.yml` is a workflow edit under the CI-change rule (owner instruction required); NOT edited.

## 4. Evidence (executed vs NOT executed)
| Check | Result |
|---|---|
| `node tools/schema/system-0046-cash-approver-preset.cjs --check` | PASS (matches the committed SQL) |
| Unit tests, `Hasm.Infrastructure.Tests` (whole project) | PASS 3480/3480 (includes the new `CashApproverPresetTests` 5: exact content, no create/update/submit/cancel/cash-account code, privileged, sole holder of the four approve/reverse codes, Company Administrator and the other cash presets unchanged, migration seeds exactly the definition, two INSERTs, no UPDATE/DELETE/DROP/GRANT/CREATE/TRUNCATE, matched trigger pairs, allowlist entry equals the real checksum) |
| Existing unit pins updated (counts and sole-holder rules; nothing weakened, no expected count lowered): `AccessModelTests` (approve/reverse/view now asserted held by the Cash Approver only; create/update/submit/cancel still in no preset), `CashVoucherUnitTests`/`CashTransferUnitTests`, `CashPresetRoleTests` (12 presets), `CompanySchemaTests` (system set 1..46), `MigrationTriggerSwitchAllowlistTests` (29 entries) | PASS (in the 3480) |
| PostgreSQL on the isolated 5433 cluster (`run-oneshot.sh --force-shared`), filtered: `SystemDatabaseTests` (46 migrations applied once, idempotent re-run, concurrent initializers), `CashPresetRoles*` (upgrade test: 4 new roles including this one, 14 new permission rows, no pre-existing row, assignment or membership changed, every trigger re-enabled, roles immutable again), `CommercialDocumentCloserPreset*`, `ApprovalFrameworkTests`, `PrivilegeRouteInventory*` | PASS 61/61 (subset: NOT a verification of the suite) |
| **NOT RUN**: the full PostgreSQL suite and registry verification; API classes that count system roles beyond the filters above; frontend, Playwright and Tauri (no frontend change); hosted GitHub CI (no PR, nothing pushed to a PR); the independent database-safety and security review (Class B requirement); the Admin grant/revoke commands and their tests (not built); a grant-and-approve end-to-end drill (not possible: D-214 closed, nothing activated) | NOT VERIFIED |
| Separation-of-duties facts relied on, NOT re-proved here | PostgreSQL refuses the creator, last editor and submitter as approver (0064/0065, tested in their packages) |

## 5. Registry delta (not applied)
New unit class `CashApproverPresetTests` (5 tests; the unit-test project is not in the PostgreSQL EXPECTED registry, so no `backend.yml` registry line is needed for it). Integration changes: pinned system migration counts raised 45 to 46 in `SystemDatabaseTests` and the unit pin in `CompanySchemaTests`; allowlist count 28 to 29 in `MigrationTriggerSwitchAllowlistTests`. No class added to or removed from the PostgreSQL `EXPECTED` registry of `.github/workflows/backend.yml`; the file is untouched; no count edited.

## 6. The exact SQL (the whole new file, `0046_cash_approver_preset.sql`)
```sql
-- Migration 0046 (DRAFT, branch-only, NOT authorized): the Cash Approver preset (Phase 3.14 follow-up PA-7; docs/PHASE-3.14-PRE-ACTIVATION-GAP-AUDIT.md (a); owner decisions D-254 Option A and ODP-03 C / D-528; plan docs/X4-PRESET-ROLES-PLAN.md).
-- Cash Approver: approve and reverse of cash vouchers AND cash transfers, with the view of the two documents it decides on (company.cashvouchers.view, company.cashtransfers.view). It holds NO create, update, submit or cancel code of either document and no
-- cash account code: the approver is by construction a different person from the creator, editor and submitter (separation of duties; PostgreSQL additionally refuses the creator, last editor and submitter as approver, migrations 0064 and 0065).
-- PRIVILEGED (approve and reverse are privileged), so mandatory MFA applies. NOT part of Company Administrator (which stays unwidened) and NOT assigned to anybody by this migration: no existing role and no existing user gains a permission.
-- INERT: holding the codes activates nothing; cash voucher and transfer approval stay closed behind the D-214 review gate (not opened by this migration).
-- Preset roles and their permissions are immutable through the application, so BOTH immutability triggers are paused for exactly this versioned change (a role row and its permission rows are inserted), inside this transaction, and re-enabled before it ends
-- (an entry of MigrationGuard.ApprovedTriggerSwitches binds this exact file by number, name and checksum). Forward-only: the loader refuses DROP. Generated by tools/schema/system-0046-cash-approver-preset.cjs; do not edit by hand.
ALTER TABLE t_359332ac DISABLE TRIGGER r_d3408f58;
ALTER TABLE t_3e3d4119 DISABLE TRIGGER r_2601e368;

INSERT INTO t_359332ac (c_59b19fa5, c_0f3f541d, c_65735af7, c_bb4f89f0, c_64bdf264, c_9f7e535b, c_c093e1d1, c_1dd9dad5) VALUES
    ('5c1b0f6e-0000-4a00-8000-00000000000d', NULL, 'cash-approver', 'Cash Approver', true, now(), NULL, now());

INSERT INTO t_3e3d4119 (c_0258a1a8, c_27be2f9e) VALUES
    ('5c1b0f6e-0000-4a00-8000-00000000000d', 'company.cashtransfers.approve'),
    ('5c1b0f6e-0000-4a00-8000-00000000000d', 'company.cashtransfers.reverse'),
    ('5c1b0f6e-0000-4a00-8000-00000000000d', 'company.cashtransfers.view'),
    ('5c1b0f6e-0000-4a00-8000-00000000000d', 'company.cashvouchers.approve'),
    ('5c1b0f6e-0000-4a00-8000-00000000000d', 'company.cashvouchers.reverse'),
    ('5c1b0f6e-0000-4a00-8000-00000000000d', 'company.cashvouchers.view');

ALTER TABLE t_359332ac ENABLE TRIGGER r_d3408f58;
ALTER TABLE t_3e3d4119 ENABLE TRIGGER r_2601e368;
```
