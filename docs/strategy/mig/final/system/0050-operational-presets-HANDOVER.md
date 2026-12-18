# System migration 0050: operational role presets (D-677 L-1), Cloud hand-over to Local for Windows Preview 18

Author: Claude Cloud (lead), 2026-12-18. **REGENERATED for Local request P18-0050-1 from the reviewed matrix @ 06ff735b (32 presets, 74 codes); supersedes the package generated from the pre-review matrix @ 91c41456 (commit 94102bdc4: 31 presets, 78 codes, SQL sha256 9b2ac452...53cc, generator d13ae882...35c, kept as history). Changes: cheque-controller removed (id 11 retired); stock-balance-exporter (2e) and numbering-exporter (2f) added; fx-accountant now only fxrevaluation.request (ordinary); inventory-controller loses stockexpiry.correct; report-designer loses numbering.export; storekeeper loses stockbalance.export; commercial-accounting-configurer loses recreate; D-680 and the 0051 reconciliation are unchanged.** Status: **PREPARED, NOT ACTIVATED, NOT YET INDEPENDENTLY REVIEWED, NOT YET OWNER-AUTHORIZED.** Nothing here grants a role to any user, widens Company Administrator, or changes an existing permission identifier.

## 1. What this is
One system migration `0050_operational_presets.sql` seeding the **32 least-privilege preset roles** of `docs/strategy/c0/OPERATIONAL-PRESET-MATRIX-2026-12-18.md` (integration commit `91c41456`), covering **74 of the 79** permissions held by no preset. Five codes stay in no preset (section 7). Pattern: D-254 Option A (as 0046/0049): transactional, paired DISABLE/ENABLE of the two guard triggers, allow-listed by migration identity and SHA-256 in `MigrationGuard.ApprovedTriggerSwitches`. Roles are global presets (`company_id NULL`, `is_active true`); **no role assignment is inserted**, so no existing user receives anything.

Base: `local/preview18-candidate` @ `cd7c4859` (contains system 0049 and company 0083-0085).

## 2. Artifacts and hashes
| Artifact | Path | sha256 |
|---|---|---|
| Migration SQL (generated; 112 tuples = 32 roles + 80 role-permission rows) | `src/backend/Hasm.Infrastructure/SystemDatabase/Migrations/0050_operational_presets.sql` | `4628eaa84ad0528aa021ff2c5bd14e837376afc5a9025d0b8fc6098cd74b154d` |
| Schema generator (`--print`, `--write`, `--check`) | `tools/schema/system-0050-operational-presets.cjs` | `499dcca28c0d2ae6d430b175dddab50bbc1726e261c38d79e7e9b2a213de3bb2` |
| Guard allow-list entry | `src/backend/Hasm.Infrastructure/MigrationSafety/ApprovedTriggerSwitches.cs` | bound to the SQL hash above |
| Code definitions (32 ids `5c1b0f6e-0000-4a00-8000-0000000000{0f..2f}`, 11 retired and never reused) | `src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs` (`PresetRoles`) | n/a |
| CI step | `.github/workflows/backend.yml` ("Verify the system 0050 ... generated schema is current") | n/a |
| Reference table | `docs/api-reference/permissions.md` (regenerated with `docs/evidence/lw-batch1/lw-m15/tools/gen-permissions.js`) | n/a |

The checksum is the SHA-256 of the SQL file bytes. Regenerating the SQL for any reason changes the guard entry and requires the owner authorization to be repeated.

**Protected-path changes needing the owner's exact-hash instruction** (D-254 / CLAUDE.md): the SQL migration, `ApprovedTriggerSwitches.cs`, `tools/schema/*.cjs` and `.github/workflows/backend.yml`. Cloud has not applied, activated or merged any of them.

## 3. Numbering
- System **0050** per D-659 (`docs/strategy/mig/final/system/0050-operational-presets.DRAFT-NOT-READY.md`). The loader refuses gaps; 0049 is in the candidate, so 0050 is the next free number.
- The D-659 stub **0051 (migration permission seed)** is superseded in purpose by `migration-operator` / `migration-approver` here. **Decision for the lead/Local when consolidating:** drop the 0051 stub and renumber 0052-0055 down by one (each hash-bound candidate then changes), or keep 0051 reserved. Cloud renumbered nothing. `MIGRATION-NUMBER-ALLOCATION.md` still has an older "system 0050 = licence state" line, superseded by D-659.
- No company migration in this package. Integration head `91c41456` lacks 0049; this package depends on the TAIL package already in the candidate.

## 4. The 32 roles
| Id (last byte) | Key | English name | Arabic name (DRAFT, needs editorial review) | Scope | Privileged | Codes |
|---|---|---|---|---|---|---|
| 0f | `cashier` | Cashier | أمين الصندوق | Branch | yes | 8 |
| 10 | `cheque-clerk` | Cheque Clerk | موظف الشيكات | Branch | no | 2 |
| 12 | `sales-clerk` | Sales Clerk | موظف المبيعات | Branch | yes | 3 |
| 13 | `purchasing-clerk` | Purchasing Clerk | موظف المشتريات | Branch | yes | 2 |
| 14 | `purchase-pricing-manager` | Purchase Pricing Manager | مدير تسعير المشتريات | Branch | yes | 1 |
| 15 | `receivables-clerk` | Receivables Clerk | موظف الذمم المدينة | Branch | no | 5 |
| 16 | `allocation-approver` | Allocation Approver | معتمد التخصيصات | Branch | yes | 2 |
| 17 | `storekeeper` | Storekeeper | أمين المستودع | Warehouse | no | 3 |
| 18 | `compensation-planner` | Compensation Planner | مخطط التعويضات | Warehouse | yes | 2 |
| 19 | `compensation-approver` | Compensation Approver | معتمد التعويضات | Warehouse | yes | 1 |
| 1a | `inventory-controller` | Inventory Controller | مراقب المخزون | Company | yes | 6 |
| 1b | `stock-reassignment-approver` | Stock Reassignment Approver | معتمد إعادة تخصيص المخزون | Company | yes | 2 |
| 1c | `purchase-mapping-configurer` | Purchase Mapping Configurer | مُعِدّ ربط المشتريات المحاسبي | Company | yes | 2 |
| 1d | `purchase-mapping-approver` | Purchase Mapping Approver | معتمد ربط المشتريات المحاسبي | Company | yes | 2 |
| 1e | `fx-accountant` | FX Accountant | محاسب العملات الأجنبية | Company | no | 1 |
| 1f | `fx-approver` | FX Approver | معتمد العملات الأجنبية | Company | yes | 2 |
| 20 | `reconciliation-preparer` | Reconciliation Preparer | معدّ التسويات | Company | yes | 4 |
| 21 | `reconciliation-reviewer` | Reconciliation Reviewer | مراجع التسويات | Company | yes | 3 |
| 22 | `print-designer` | Print Designer | مصمم قوالب الطباعة | Company | no | 1 |
| 23 | `print-publisher` | Print Publisher | ناشر قوالب الطباعة | Company | yes | 2 |
| 24 | `print-operator` | Print Operator | مشغّل الطباعة | Company | no | 1 |
| 25 | `report-designer` | Report Designer | مصمم التقارير | Company | yes | 3 |
| 26 | `recurring-operator` | Recurring Operator | مشغّل المستندات المتكررة | Company | yes | 5 |
| 27 | `migration-operator` | Migration Operator | مشغّل الترحيل | Company | yes | 3 |
| 28 | `migration-approver` | Migration Approver | معتمد الترحيل | Company | yes | 3 |
| 29 | `commercial-accounting-configurer` | Commercial Accounting Configurer | مُعِدّ الربط المحاسبي التجاري | Company | yes | 2 |
| 2a | `commercial-accounting-approver` | Commercial Accounting Approver | معتمد الربط المحاسبي التجاري | Company | yes | 2 |
| 2b | `flow-mode-configurer` | Flow Mode Configurer | مُعِدّ نمط التدفق | Company | yes | 2 |
| 2c | `flow-mode-approver` | Flow Mode Approver | معتمد نمط التدفق | Company | yes | 2 |
| 2d | `attachment-quota-administrator` | Attachment Quota Administrator | مسؤول حصة المرفقات | Company | yes | 1 |
| 2e | `stock-balance-exporter` | Stock Balance Exporter | مصدّر أرصدة المخزون | Warehouse | no | 1 |
| 2f | `numbering-exporter` | Numbering Exporter | مصدّر بيانات الترقيم | Company | no | 1 |


Per-role codes: the matrix and `tools/schema/system-0050-operational-presets.cjs`. Each preset has exactly **one scope kind** (a role's codes at a Branch/Warehouse assignment are inert unless the resource's scope matches, `EffectivePermissions.Has`). Warehouse: stock-balance-exporter, storekeeper, compensation-planner, compensation-approver. Branch: cashier, cheque-clerk, sales-clerk, purchasing-clerk, purchase-pricing-manager, receivables-clerk, allocation-approver. All others Company. Arabic names are a DRAFT for editorial review (no human sign-off exists); `Role.Name` is a single English DB string and the frontend has no preset-label localization yet.

## 5. Verification actually executed (2026-12-18, Cloud VM, dotnet 10.0.116)
- `node tools/schema/system-0050-operational-presets.cjs --check`: OK. `gen-permissions.js` regenerated; the doc/catalog conformance test passes.
- `dotnet test tests/unit/Hasm.Infrastructure.Tests` (full): **Passed 8863, Failed 0, Skipped 9, Total 8872** (skips pre-existing). Includes the new `OperationalPresetTests` (independent transcription of the matrix: 32 presets, 74 codes, ids, one scope kind per preset, privileged classification, preparer/approver separation pairs, `backdatedposting.override` in no preset, Company Administrator unchanged, the 13 earlier presets unchanged, migration text equals definitions, no forbidden verbs, guard entry bound to the checksum).
- `dotnet build tests/integration/Hasm.Database.IntegrationTests`: 0 errors (the PostgreSQL pins below compile).
- **NOT RUN:** every PostgreSQL integration test (only through `scripts/test-pg/cloud-validate.sh --sha <40-hex>`, with `--trusted-ref` passed by the lead for its own integration commit, or Local's `local-pg-test.sh`); `Hasm.Api.Tests`; hosted CI; Windows/Tauri.

## 6. Existing pins moved (intent preserved, nothing weakened)
- 13 earlier unit tests that assert "this code is in no preset" now assert "in no **pre-0050** preset" through the test helper `LegacyPresets` (excludes only ids 0f..2d); the new holders are pinned code by code in `OperationalPresetTests`. `CashPresetRoleTests`: preset count 13 to 45. `CompanySchemaTests`: system versions end at 50. `permissions.md` regenerated.
- PostgreSQL pins moved statically (NOT RUN): `SystemDatabaseTests` (journal 49 to 50, versions list incl. 50), `CashPresetRolesTests` (roles 13 to 45, added 5 to 37, permission rows +15 to +95), `CommercialDocumentCloserPresetTests` (roles 14 to 46, rows +9 to +89). `AccessDatabaseTests` compares against `PresetRoles.Definitions.Count` dynamically.
- **To run on the exact integration commit:** AccessDatabaseTests, SystemDatabaseTests, CashPresetRolesTests, CommercialDocumentCloserPresetTests, the migration-analyst/TAIL tests, the D-214 composition test. A dedicated PostgreSQL seed test class (exact roles, 80 rows, no assignments, rerun is a no-op, pre-existing rows byte-identical) is **not written yet**; if added, its expected count goes into the `backend.yml` registry (DP-02 raise-only, protected path).

## 7. Compatibility and safeguards checked
- Company Administrator definition and exclusions untouched; no existing preset changed; no permission identifier added, removed or renamed; no auto-grant (SQL inserts only roles and role-permission rows).
- Preparer/approver separation: the two sides of one duty sit in different presets (cashier vs cash-approver; purchase-mapping configurer vs approver; fx-accountant vs fx-approver; reconciliation preparer vs reviewer; commercial-accounting and flow-mode configurer vs approver; migration-operator vs migration-approver; compensation planner vs approver), pinned by test. The database independence guards (creator is not approver) remain the enforcement; presets only make the split assignable.
- **Five codes in no preset (reviewed matrix @ 06ff735b, P18-T2 M1/M2, D-677 (s2) and (s4)):** `company.backdatedposting.override` (its own owner request), `company.fxclassification.configure` (no checker; needs the (s4) catalogue codes), `company.cheques.transition` (needs an approval step, Q-CASH-007), `company.stockexpiry.correct` and `company.commercialaccounting.recreate` (no independent approval exists). They fail closed: nobody holds them. Cloud did not change any policy; the matrix and its review decide.

## 8. Local-owned work NOT done here (non-protected product code)
1. **Scoped offline grant path.** `Hasm.Admin` `grant-*` (`AccessService.GrantPresetApproverOfflineAsync`) is company-wide only and the 0046/0049 presets have no command. Branch- and warehouse-scoped presets need a scoped grant, e.g. `grant-preset --key <preset-key> --scope company|branch|warehouse --scope-id <id>` (and `revoke-preset`), refusing a scope kind that differs from the preset's.
2. `ApprovalRouting` (Routed for every privileged preset, `Ok` for cheque-clerk, receivables-clerk, storekeeper, print-designer, print-operator), `UpdateOpenMarkerGuard` and `PrivilegeRoutingTests` entries.
3. Role-label localization (section 4 table is a draft) and view-code companion assignments (matrix open points).
4. Optional PostgreSQL seed test class (section 6).

## 9. Open design points inherited from the matrix (recorded, not changed)
`cashier` holds privileged `update` codes because unclassified drafts are privileged (D-096, `PrivilegedAccess.cs`); `compensation-planner` executes a plan it created (alternative: `execute` with the approver); `report-designer` bundles `numbering.export`; D-677 section 4 wants `fxclassification.approve` and spot-confirmation codes that do not exist yet (not among the 79); FourPerson migration duty needs two users in each of the two migration presets.

## 10. Integration instructions for Local
1. Merge the package into the Preview 18 candidate (based on `cd7c4859`; expected clean).
2. Re-run `node tools/schema/system-0050-operational-presets.cjs --check` and compare the SQL sha256 with section 2 (any difference voids the hash binding).
3. Run the unit project and the PostgreSQL pins of section 6 through the sanctioned entries; record executed vs expected counts.
4. Obtain the independent exact-head review (full diff, separate session) and put the SQL hash, generator hash and guard entry into the consolidated owner authorization request. **Do not apply or activate** before the owner authorizes those exact hashes.
5. Settle the 0051 question (section 3) before the consolidated request.
