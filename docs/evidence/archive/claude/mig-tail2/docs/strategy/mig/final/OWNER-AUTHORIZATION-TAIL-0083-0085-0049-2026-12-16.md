# Owner authorization TAIL: company 0083, 0084, 0085 and system 0049 (exact bytes at tree 5bfbc62d), 2026-12-16

REQUEST ONLY, nothing applied. This request authorizes the exact bytes listed in section 4 for: company 0083 (migration stage persistence), company 0084 (migration evidence retention), company 0085 (cheque forward fix B: re-presentation and outgoing Returned/Stopped, default OFF), system 0049 (Migration Analyst preset), with their generators, schema dictionaries, runtime-privilege entries, `ApprovedFunctionReplacements` (0085) and `ApprovedTriggerSwitches` (system 0049) entries, `PermissionCatalog.cs`, `docs/api-reference/permissions.md`, `ChequeStateMachine.cs`, `RetentionService.cs`, the `backend.yml` DP-02 registry delta and the pinned tests. Source of every byte: commit `2110aa829a1f0b7afdf7c2c054d57042b38b91f3` (branch `claude/mig-tail-chq`), tree `5bfbc62d34264033248737d448ee79a1ea268928`.

## 0. CURRENT AUTHORIZATION EVIDENCE for 0076-0082 (so nobody reads stale pre-authorization wording)
- Companies 0076 to 0082 (and the r8 registry bytes) are covered by `docs/strategy/mig/final/OWNER-AUTHORIZATION-0076-0082-FINAL-2026-12-15.md` (branch `claude/mig-0076-0082-final`). Per the lead's overnight directive relayed to the author, the owner authorized that Decision 1 (migrations 0076 to 0082, the DP-02 registry bytes `838cf953`, `backend.yml` sha256 prefix `091b61c2`) and the dev base for LB-MASTER-01 is final. The owner's own statement and where it is recorded were NOT inspected by the author by command (NOT VERIFIED here); the lead holds the record.
- Older documents that describe 0076-0082 as "pending authorization", "DRAFT", "NOT AUTHORIZED" or list them as 0083+ stubs (the `company-tail` drafts, the r8/r9 packages, banners in `docs/strategy/mig/final/company-tail/INDEX.md`) are superseded for that status by the line above; this request does not re-ask for 0076-0082 and does not change any of their bytes. The numbering is D-671: 0083 stage persistence, 0084 evidence retention, 0085 cheque forward fix B (these were provisional 0085, 0086 and 0084 in older drafts).
- Files that both requests touch (pinned tests and `backend.yml`, `CompanySchema.cs`, `CompanyRuntimePrivileges.cs`, `CommercialAccountingTestTables.cs` and similar) are authorized here as the FINAL bytes at the tree above (they contain the 0076-0082 bytes of the FINAL request plus the tail delta); for the overlapping files this request REPLACES the r8 bytes of the 0076-0082 request.

## 1. Validation evidence (all on the exact tree 5bfbc62d34264033248737d448ee79a1ea268928 = tree of `2110aa829a1f0b7afdf7c2c054d57042b38b91f3`)
| Evidence | Result | Source |
|---|---|---|
| PostgreSQL full suite via `scripts/test-pg/cloud-validate.sh` (LOCAL EVIDENCE label, `--trusted-ref`), run 1797400369, branch head `2110aa829a1f0b7afdf7c2c054d57042b38b91f3` | 3978 of 3978 passed, shards 1 to 8 clean (reported by the lead; the author did not run it) | lead's message of 2026-12-16 |
| Same suite on an earlier head, run 1797395293 on `5c25d0bf0b4b4b8658de69daf5891ebe3bf55c8e` | 3978 of 3978 (reported by the lead) | lead's message |
| Unit project `Hasm.Infrastructure.Tests` | 6689 passed, 0 failed, run by the author at `756149f78` (tree identical to `2110aa829a1f0b7afdf7c2c054d57042b38b91f3`: `git diff 756149f78 2110aa829a1f0b7afdf7c2c054d57042b38b91f3` empty) | author, `dotnet test` |
| Integration project compile | 0 errors (author) | author |
| Generators `--check`: all `tools/schema/company-00*.cjs` and `system-*.cjs` | pass at the same tree (author) | author |
| Patch series reproduces the tree | applying `0000`, `0083-protected-change`, `0083-guard-advisory-lock`, `0083-pins-and-tests`, `0084-protected-change`, `0084-pins-and-tests`, `0085-cheque-b-and-system-0049-combined` in this order on `ad1ea8f198dc00171863f346588b929d473dbb7a` gives `git write-tree` = `5bfbc62d34264033248737d448ee79a1ea268928` (author, command run) | author |
| Independent review (Opus, adversarial), `claude/tail-review` @ `e5e1c74b923115968257a6112c93480dece041a3`, record `docs/review-records/tail-0083-0085-0049-review-2026-12-16.md` | reviewed head `5c25d0bf`: APPROVED, no Critical, High or Medium; Lows L1 to L4 fixed in the bytes below, L5 and L6 are listed in section 5 | review record |
| Delta confirmation of `5c25d0bf..2110aa82` (text, comment and test changes only: 0084 and 0085 header text regenerated, `ApprovedFunctionReplacements` checksum and rationale, table-specific TRUNCATE assertions, 0083 TRUNCATE trigger unit pin) | **APPROVED, no Critical/High/Medium** (Opus, separate agent; record `docs/review-records/tail-0083-0085-0049-delta-review-2026-12-16.md` on branch `claude/tail-delta-review` @ `9d1d5fe44ab166fe414db27c2cdda198e65ab9b5`; recomputed the four SHA-256 values, 0084/0085 diffs comment-only, mutation on the new TRUNCATE tests killed). Two Lows, no hash impact unless the SQL header is edited again: D1 (the 0085 header and DESIGN.md do not yet record that a later cheque-identity migration must rebuild register guard `f_35a92cd5` on the 0085 body) and D2 (`ApprovedFunctionReplacements.cs:37` says `f_1f597df0` checks setting, cap and reason; the reason is enforced by CHECK `k_085240f3`). Both are comment text inside hashed bytes: they stay as is unless the owner asks for a corrected request. | lead (recorded 2026-12-16) |
Registry: header 3864 (r8) to **3920**; classes added `MigrationStagePersistenceTests` 18, `MigrationEvidenceTests` 14, `ChequeRepresentOutgoingTests` 24 (DP-02, raise-only, line-level delta in `backend.yml` of the tree); harness total 3920 + 58 `SafetyGateTests` = 3978 = the executed count of run 1797400369. The `backend.yml` comments of the three lines still say "NOT YET EXECUTED": text only, now superseded by the run above; changing them would change the authorized bytes and need a new request. Other registry requests (CLOUD-NIGHT-DATA and the like) are NOT part of this request unless they are already in the tail tree (the author found none in the tree diff).

## 2. Protected files in this request (exact authorized bytes = the file at `2110aa829a1f0b7afdf7c2c054d57042b38b91f3`; section 4 pins each by `commit:path`)
Protected (CLAUDE.md "Never self-merged" and migration/schema rules, D-254): `.github/workflows/backend.yml`; everything under `src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/` and `SystemDatabase/Migrations/`; `tools/schema/**`; `MigrationSafety/ApprovedFunctionReplacements.cs` and `ApprovedTriggerSwitches.cs`; `CompanyRuntimePrivileges.cs`; the generated `CompanySchema*.cs` dictionaries. Not protected files but part of the validated set and authorized together: `PermissionCatalog.cs`, `docs/api-reference/permissions.md`, `ChequeStateMachine.cs`, `RetentionService.cs` (the `ReadEvidenceHoldCodeAsync` reader), and the tests. `tools/verify/**`, `.github/required-checks.json`, CODEOWNERS and CLAUDE.md are NOT touched.
| File | r8 `ad1ea8f1` | authorized `2110aa82` | Action |
|---|---|---|---|
| `.github/workflows/backend.yml` | `b6bb2a7d89d3` | `ea24845ef191` | REPLACE r8 bytes |
| `docs/api-reference/permissions.md` | `e747d1b90ce8` | `814f0d3ea760` | REPLACE r8 bytes |
| `src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs` | `8bd557ba3df6` | `efd65dff09a6` | REPLACE r8 bytes |
| `src/backend/Hasm.Infrastructure/Backup/RetentionService.cs` | `004f1ec8badf` | `9dc24fa3d0de` | REPLACE r8 bytes |
| `src/backend/Hasm.Infrastructure/CompanyDatabase/CompanyRuntimePrivileges.cs` | `18af7d7473ee` | `ef59f5834155` | REPLACE r8 bytes |
| `src/backend/Hasm.Infrastructure/CompanyDatabase/CompanySchema.ChequeRepresentOutgoing.cs` | `(absent)` | `19bc95a2f8cd` | new file |
| `src/backend/Hasm.Infrastructure/CompanyDatabase/CompanySchema.MigrationEvidence.cs` | `(absent)` | `6c2288167314` | new file |
| `src/backend/Hasm.Infrastructure/CompanyDatabase/CompanySchema.MigrationStage.cs` | `(absent)` | `6b9af895a99b` | new file |
| `src/backend/Hasm.Infrastructure/CompanyDatabase/CompanySchema.cs` | `500895738b9a` | `562b89295ed5` | REPLACE r8 bytes |
| `src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/0083_company_migration_stage.sql` | `(absent)` | `6d4fd67f7d06` | new file |
| `src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/0084_company_migration_evidence.sql` | `(absent)` | `359d27818c9f` | new file |
| `src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/0085_company_cheque_represent_outgoing_states.sql` | `(absent)` | `4b80af97a8da` | new file |
| `src/backend/Hasm.Infrastructure/Ledger/ChequeStateMachine.cs` | `2599533a812a` | `d6c1c5eb4d9f` | REPLACE r8 bytes |
| `src/backend/Hasm.Infrastructure/MigrationSafety/ApprovedFunctionReplacements.cs` | `f6179d3f1d2e` | `d9bb05d520e2` | REPLACE r8 bytes |
| `src/backend/Hasm.Infrastructure/MigrationSafety/ApprovedTriggerSwitches.cs` | `61e9476ae677` | `bc5610e53e59` | REPLACE r8 bytes |
| `src/backend/Hasm.Infrastructure/SystemDatabase/Migrations/0049_migration_analyst_preset.sql` | `(absent)` | `0b288b1ebbe1` | new file |
| `tests/integration/Hasm.Database.IntegrationTests/AccessApiTests.cs` | `f4a4d4a504b5` | `2bc4c8f1b582` | REPLACE r8 bytes |
| `tests/integration/Hasm.Database.IntegrationTests/AccessDatabaseTests.cs` | `50e1ba8d9dd8` | `031c24672264` | REPLACE r8 bytes |
| `tests/integration/Hasm.Database.IntegrationTests/BranchTests.cs` | `bc07aa07bea0` | `44ff76261a1c` | REPLACE r8 bytes |
| `tests/integration/Hasm.Database.IntegrationTests/CashPresetRolesTests.cs` | `8a79b01999d7` | `13a869a8ab46` | REPLACE r8 bytes |
| `tests/integration/Hasm.Database.IntegrationTests/ChartTests.cs` | `34a58dcfe939` | `f323c8411b6b` | REPLACE r8 bytes |
| `tests/integration/Hasm.Database.IntegrationTests/ChequeRegisterTests.cs` | `173f5b15d44d` | `b2cbbe80e77e` | REPLACE r8 bytes |
| `tests/integration/Hasm.Database.IntegrationTests/ChequeRepresentOutgoingTests.cs` | `(absent)` | `bf7d59afbf05` | new file |
| `tests/integration/Hasm.Database.IntegrationTests/CommercialAccountingTestTables.cs` | `b504b6864d51` | `7ec0e8fb6b52` | REPLACE r8 bytes |
| `tests/integration/Hasm.Database.IntegrationTests/CommercialDocumentCloserPresetTests.cs` | `95199c628f86` | `5162afe7d887` | REPLACE r8 bytes |
| `tests/integration/Hasm.Database.IntegrationTests/CompanyConfigurationTests.cs` | `447ab157bc57` | `6be623879ed0` | REPLACE r8 bytes |
| `tests/integration/Hasm.Database.IntegrationTests/CompanyProvisioningTests.cs` | `2d93330dabb0` | `22980deb4ae8` | REPLACE r8 bytes |
| `tests/integration/Hasm.Database.IntegrationTests/CompanyRuntimeIsolationTests.cs` | `94a24d50119b` | `f588af813250` | REPLACE r8 bytes |
| `tests/integration/Hasm.Database.IntegrationTests/CompanyRuntimeTests.cs` | `fb3a7e6efaa3` | `1e7293380429` | REPLACE r8 bytes |
| `tests/integration/Hasm.Database.IntegrationTests/ExecutionIntegrityTests.cs` | `d3c471053073` | `cb86ef07c486` | REPLACE r8 bytes |
| `tests/integration/Hasm.Database.IntegrationTests/FiscalTests.cs` | `d72b0b16d60c` | `a3596ca29349` | REPLACE r8 bytes |
| `tests/integration/Hasm.Database.IntegrationTests/MigrationEvidenceTests.cs` | `(absent)` | `8b581b7d909d` | new file |
| `tests/integration/Hasm.Database.IntegrationTests/MigrationStagePersistenceTests.cs` | `(absent)` | `0a0c0f11465c` | new file |
| `tests/integration/Hasm.Database.IntegrationTests/PlanExecutionCatalogTests.cs` | `a95157132e14` | `2fdcb8ca903e` | REPLACE r8 bytes |
| `tests/integration/Hasm.Database.IntegrationTests/PurchaseFoundationTests.cs` | `b78133b650bb` | `729ddd570146` | REPLACE r8 bytes |
| `tests/integration/Hasm.Database.IntegrationTests/SystemDatabaseTests.cs` | `ae71d063d63a` | `d20af6d58fc9` | REPLACE r8 bytes |
| `tests/integration/Hasm.Database.IntegrationTests/WarehouseTests.cs` | `8e5606065186` | `4d0365f88225` | REPLACE r8 bytes |
| `tests/unit/Hasm.Infrastructure.Tests/AccessModelTests.cs` | `39cf1d9a9de8` | `990995aeaba8` | REPLACE r8 bytes |
| `tests/unit/Hasm.Infrastructure.Tests/CashPresetRoleTests.cs` | `19d6a7a3d2d6` | `0d7af2dfccb4` | REPLACE r8 bytes |
| `tests/unit/Hasm.Infrastructure.Tests/ChequeRepresentOutgoingSchemaTests.cs` | `(absent)` | `853ab6be369e` | new file |
| `tests/unit/Hasm.Infrastructure.Tests/CompanyConfigurationUnitTests.cs` | `d9d0e770ad3d` | `87a54024c1ae` | REPLACE r8 bytes |
| `tests/unit/Hasm.Infrastructure.Tests/CompanySchemaTests.cs` | `079e8dae1433` | `de9ecd0875b6` | REPLACE r8 bytes |
| `tests/unit/Hasm.Infrastructure.Tests/MigrationAnalystPresetTests.cs` | `(absent)` | `d7f1aa150032` | new file |
| `tests/unit/Hasm.Infrastructure.Tests/MigrationEvidenceSchemaTests.cs` | `(absent)` | `01b1411f6473` | new file |
| `tests/unit/Hasm.Infrastructure.Tests/MigrationGuardTests.cs` | `98950bf06f55` | `8d27005b3f39` | REPLACE r8 bytes |
| `tests/unit/Hasm.Infrastructure.Tests/MigrationStageColumnUpdatePinTests.cs` | `(absent)` | `e869b147ff0f` | new file |
| `tests/unit/Hasm.Infrastructure.Tests/MigrationStagePersistenceSchemaTests.cs` | `(absent)` | `a0908405a7a6` | new file |
| `tests/unit/Hasm.Infrastructure.Tests/MigrationTriggerSwitchAllowlistTests.cs` | `da14759400a6` | `57868e5a8ecc` | REPLACE r8 bytes |
| `tests/unit/Hasm.Infrastructure.Tests/PrivilegedAccessTests.cs` | `07facfc1888c` | `094045489963` | REPLACE r8 bytes |
| `tests/unit/Hasm.Infrastructure.Tests/RetentionExecutorTests.cs` | `a1c138b7329c` | `54e880bcc95e` | REPLACE r8 bytes |
| `tests/unit/Hasm.Infrastructure.Tests/TrackingLedgerSchemaDerivationTests.cs` | `22bf3ccf0d41` | `75236eac1eaa` | REPLACE r8 bytes |
| `tools/schema/company-0024-attachments.cjs` | `f67e62218424` | `ee3c1ed8d92a` | REPLACE r8 bytes |
| `tools/schema/company-0028-commercial.cjs` | `96aec5f3a044` | `84ca6d84d6ce` | REPLACE r8 bytes |
| `tools/schema/company-0030-document-links.cjs` | `6682badd829d` | `cdfc3ffa508e` | REPLACE r8 bytes |
| `tools/schema/company-0046-purchase-foundation.cjs` | `b479f784de00` | `06725d614ff3` | REPLACE r8 bytes |
| `tools/schema/company-0067-receipt-valuation.cjs` | `3a5440ef734d` | `f168782ffa15` | REPLACE r8 bytes |
| `tools/schema/company-0071-cheque-register.cjs` | `530fbba13c78` | `c76e8338d85a` | REPLACE r8 bytes |
| `tools/schema/company-0073-recurring-run-ledger.cjs` | `959f8cd2b4f4` | `6fdbc2ec5f16` | REPLACE r8 bytes |
| `tools/schema/company-0083-migration-stage.cjs` | `(absent)` | `8be926d8ffec` | new file |
| `tools/schema/company-0084-migration-evidence.cjs` | `(absent)` | `44d1aedfb622` | new file |
| `tools/schema/company-0085-cheque-represent-outgoing-states.cjs` | `(absent)` | `bda730180740` | new file |
| `tools/schema/lib-b6-generator.cjs` | `fe9c5a85ee89` | `c2d8b5d59a02` | REPLACE r8 bytes |
| `tools/schema/system-0049-migration-analyst-preset.cjs` | `(absent)` | `eb3c92d01aea` | new file |

Plus the patches of section 4 (they reproduce this tree exactly; the lead may apply either the patches in order or the files).

## 3. Owner decisions required
Decision T (this request): exact-hash authorization of the section 4 bytes (recommended yes, after the delta confirmation record exists). Recommended defaults: apply nothing before the delta record; apply as one batch with the dev base.

## 3a. Separation and conditions (none waived)
- **NOT authorized by this request, SEPARATE items:**
  1. The `pg_advisory_xact_lock` guard line (`MigrationGuard.cs`, one entry in `AllowedSystemFunctions`; `docs/MIGRATION-GUARD.md`; the patch `0083-guard-advisory-lock.patch`). Company 0083 uses that call, so **0083 cannot load without this separate decision**; the validated tree contains it. Opus L5: the check allows any arguments while the documentation says `(<bigint>)`; recommendation: narrow the check to a single bigint argument (or align the documentation) in a follow-up edit of the same protected file BEFORE authorizing, which would be a byte change and a new request for the guard files only. Independent security approval exists as a judgment only (not a recorded authorization). The two guard files are listed with hashes in section 4a for reference and are NOT in the `hashes` block. The unit pins in `MigrationGuardTests.cs` that mention the call are part of the tree below.
  2. The snapshot-persistence migration request (`claude/lbm-n2n3`).
  3. The system renumbering proposal (0049 preset, then 0050 DR stores, 0051 session revoke reason) and system 0050 to 0055 generally.
  4. The Trial counter candidate (provisional 0086, D-569 gated, never activated, not in this tree).
- **Conditions:** do not apply or merge anything if any validation above fails or the delta record requests changes; any byte change needs a new request; no production activation (all new tables are INERT: nothing writes them in production, the re-presentation setting starts empty and means disabled, no runtime UPDATE/DELETE/TRUNCATE); no posting, no journal entry, no receivable, payable or bank effect; D-214 and D-569 stay unchanged; the licensing 0055 trust-on-first-use is not touched; system 0049 grants the preset to nobody.
- **Decision 1 style separation from any launch:** this request authorizes bytes only. Launching Local workers or the dev base is a separate decision of the owner through the runtime; the lead launches nothing from this request.

## 4. Machine-checked hashes
Patches (docs branch `claude/mig-tail1`) then the final tree bytes per `commit:path`.
```hashes
cdaaa81552b6db9ded7ef3da5e40fb71d22471e0eeec10c25410c0677df6b6b0  6324  docs/strategy/mig/final/tail1/patches/0000-generator-exclusions-0076-0079.patch
30e706ca53b75041fa20d4c843305c5643b3aeda8be163580f5fdaa536ab3c94  78784  docs/strategy/mig/final/tail1/patches/0083-protected-change.patch
2751d14b34b228d286e35781fe2d9464e34cb654004bef6a4d5e7e8a92bb2889  94595  docs/strategy/mig/final/tail1/patches/0083-pins-and-tests.patch
25bc5e1c4a3788b0670acef037b5cd6cf65da95ea2d142595b46987509c1e5f1  52155  docs/strategy/mig/final/tail1/patches/0084-protected-change.patch
2878abd0ecd66e97bf7fe102370350274d340bf42c4110b0a51b00518850b365  72430  docs/strategy/mig/final/tail1/patches/0084-pins-and-tests.patch
2cab5850cb904b4a07dc9c3da35d50dbb266b309d906098395c5312518b36851  197814  docs/strategy/mig/final/tail1/patches/0085-cheque-b-and-system-0049-combined.patch
ea24845ef191045eee32c8082e125405eb982449b9ae61f2fabf6b1d25d5455d  85530  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:.github/workflows/backend.yml
814f0d3ea760fb120a977953bde3b77ba18507efdb0348d86cdae58140068fc4  33021  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:docs/api-reference/permissions.md
efd65dff09a6e8462fd651a75ff8a311d06779f3fa0ce60147da61afab2bcbc5  73166  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs
9dc24fa3d0dec60cafdf1bbe3b849bff3d09516417e2e1d5bb41472f9205bd1e  56961  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:src/backend/Hasm.Infrastructure/Backup/RetentionService.cs
ef59f5834155eece84870ba6faed577010e7786b0269fe281d1f04209ebb529e  55740  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:src/backend/Hasm.Infrastructure/CompanyDatabase/CompanyRuntimePrivileges.cs
19bc95a2f8cd52ee6e22fba65ee5453ea94b7ada8552d32ca30906db190eb25c  8373  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:src/backend/Hasm.Infrastructure/CompanyDatabase/CompanySchema.ChequeRepresentOutgoing.cs
6c22881673149d1c5d33883746571978deb3e955a10e4909f05aedfb4a97152c  6092  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:src/backend/Hasm.Infrastructure/CompanyDatabase/CompanySchema.MigrationEvidence.cs
6b9af895a99b5cd283c49b22418bf92d7ba9205933f2d0ae453daa7ed5de40a7  13634  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:src/backend/Hasm.Infrastructure/CompanyDatabase/CompanySchema.MigrationStage.cs
562b89295ed5409ba2cb894d5a7c87f8e1e5bd81fd71fbd2476805be53619a53  7443  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:src/backend/Hasm.Infrastructure/CompanyDatabase/CompanySchema.cs
6d4fd67f7d061e548fbc7b842b15c5d7b869a37d61caed470ee9a02ebec15f1b  24736  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/0083_company_migration_stage.sql
359d27818c9f97025f054ba5a2b9107d5301ff07f7aca96902c355f2645b73db  11900  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/0084_company_migration_evidence.sql
4b80af97a8daccc4c01fddcf29b389b68218db8fc3198a4640e68c946301f72a  19780  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/0085_company_cheque_represent_outgoing_states.sql
d6c1c5eb4d9f1d09a09ce10b303a749d08cf33eb664c91c96651a9a903ee2164  3471  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:src/backend/Hasm.Infrastructure/Ledger/ChequeStateMachine.cs
d9bb05d520e2f93798ef50b49ac509f5df4e59cbed06e60ddedfc0de59df1bba  5914  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:src/backend/Hasm.Infrastructure/MigrationSafety/ApprovedFunctionReplacements.cs
bc5610e53e59ce19f79c473e6ac9944a078665fc5aaef50b1bf55b96be1a95ae  9472  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:src/backend/Hasm.Infrastructure/MigrationSafety/ApprovedTriggerSwitches.cs
0b288b1ebbe1ea33a98082f72be0e6d348c2231714c88c947cbb73a491316a43  2108  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:src/backend/Hasm.Infrastructure/SystemDatabase/Migrations/0049_migration_analyst_preset.sql
2bc4c8f1b582d6e3acdeff6e37faaa980260eb6bc32fce0d583becd6d2969e17  44205  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:tests/integration/Hasm.Database.IntegrationTests/AccessApiTests.cs
031c246722647764ed17b2db91961067a0d69ae1d07d7fdfff4702ff51bd1b32  64258  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:tests/integration/Hasm.Database.IntegrationTests/AccessDatabaseTests.cs
44ff76261a1c13cb7cf4e56f59fbbb9570334939d278c74d48e6d89e79d75c04  40526  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:tests/integration/Hasm.Database.IntegrationTests/BranchTests.cs
13a869a8ab4612d2181ee1f1be2699792a2824e6b6dd471d356f8c2c1664dae9  29486  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:tests/integration/Hasm.Database.IntegrationTests/CashPresetRolesTests.cs
f323c8411b6bbeb11d91d9e87aeaa05577339346ecc1df82cd166d6f47d8bc7d  43229  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:tests/integration/Hasm.Database.IntegrationTests/ChartTests.cs
b2cbbe80e77eb99ed86f7a0e59e65c1b715dce3569c073cbbad651cd3e867801  29868  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:tests/integration/Hasm.Database.IntegrationTests/ChequeRegisterTests.cs
bf7d59afbf05c157d50d94cb7e0c9d7b2f8de4b36695ffd49beb68eeb37968ec  33953  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:tests/integration/Hasm.Database.IntegrationTests/ChequeRepresentOutgoingTests.cs
7ec0e8fb6b5298cbd877be257748159c6afd4dd08c4ae3c31e05bebdf3348c4b  8012  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:tests/integration/Hasm.Database.IntegrationTests/CommercialAccountingTestTables.cs
5162afe7d88780c92116eb81124c9c9d52cf7f54d035a06445b90097572a2a28  26019  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:tests/integration/Hasm.Database.IntegrationTests/CommercialDocumentCloserPresetTests.cs
6be623879ed081244388732426ab0cd51024239839e5600341542c03f19df3c0  41192  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:tests/integration/Hasm.Database.IntegrationTests/CompanyConfigurationTests.cs
22980deb4ae82795303a8dfd5defc9eb32f1774d8366153b90b68e5c08c9681d  19070  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:tests/integration/Hasm.Database.IntegrationTests/CompanyProvisioningTests.cs
f588af8132504511bada226afc0d475c6d18ea065ca375a606eed35e549196b7  48001  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:tests/integration/Hasm.Database.IntegrationTests/CompanyRuntimeIsolationTests.cs
1e729338042921b9ee49eae397c4c35eb8aaa5f744a5a543241a6053553624f2  27096  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:tests/integration/Hasm.Database.IntegrationTests/CompanyRuntimeTests.cs
cb86ef07c486fc8d3a1144489f8cfce7ad76dab70a376b6c80845d292da1ce3b  50667  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:tests/integration/Hasm.Database.IntegrationTests/ExecutionIntegrityTests.cs
a3596ca2934943a759203e6416c0771f5ef39433656755366c14218d27ed31ec  59357  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:tests/integration/Hasm.Database.IntegrationTests/FiscalTests.cs
8b581b7d909dc13437f84140cd67cf7679f95b3dd9f684acc0ad50b38c275457  24646  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:tests/integration/Hasm.Database.IntegrationTests/MigrationEvidenceTests.cs
0a0c0f11465c0dffccb847e78fdcd2720defb18089427d423a34778724923ce6  33024  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:tests/integration/Hasm.Database.IntegrationTests/MigrationStagePersistenceTests.cs
2fdcb8ca903efcd893b64e2793326bd7692b4cdad250a21d5f36b163c6fb05aa  20091  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:tests/integration/Hasm.Database.IntegrationTests/PlanExecutionCatalogTests.cs
729ddd5701465169b18527dd1c0a2f5fcf95ea0e53e22cdbb9c9795da936f98d  45285  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:tests/integration/Hasm.Database.IntegrationTests/PurchaseFoundationTests.cs
d20af6d58fc9d5a91c22ca7155c194941e14445dc91e2c9e2fc6e8494a90b88b  7078  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:tests/integration/Hasm.Database.IntegrationTests/SystemDatabaseTests.cs
4d0365f88225fe8999cfc790f349cf58cd2bfca5e067cc9b84f57fd8e7358640  21994  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:tests/integration/Hasm.Database.IntegrationTests/WarehouseTests.cs
990995aeaba8372afd191a72dcb51c5cd0ffa073553c6cf29be106a4ac80e914  22612  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:tests/unit/Hasm.Infrastructure.Tests/AccessModelTests.cs
0d7af2dfccb4d4d586a36d6ad01718e7e0eb27932caca2c1fd8fae60d886bf69  4959  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:tests/unit/Hasm.Infrastructure.Tests/CashPresetRoleTests.cs
853ab6be369e7d5e4a0779a08387668a8b0156928a9ef5a9536db27a9c69b185  20217  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:tests/unit/Hasm.Infrastructure.Tests/ChequeRepresentOutgoingSchemaTests.cs
87a54024c1aeb48e194e5699cb09026d66c10808864001301859d61c9a286018  39416  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:tests/unit/Hasm.Infrastructure.Tests/CompanyConfigurationUnitTests.cs
de9ecd0875b672e38e079e9b30f2583518dae10f8de60fb9c26f6307d78964da  2957  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:tests/unit/Hasm.Infrastructure.Tests/CompanySchemaTests.cs
d7f1aa1500320b995b615fd97c2c7f119c732bc4b26f6e98b2f0b42c299088a2  3037  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:tests/unit/Hasm.Infrastructure.Tests/MigrationAnalystPresetTests.cs
01b1411f64736779b09dc588794715ceb430143e55ae9f3b6fec68e50acfd43e  7788  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:tests/unit/Hasm.Infrastructure.Tests/MigrationEvidenceSchemaTests.cs
8d27005b3f39c417be6a63830c91ad7d26344079b7a17ebbb76a381484a4b8cc  56120  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:tests/unit/Hasm.Infrastructure.Tests/MigrationGuardTests.cs
e869b147ff0fcec55d70060b5708d27d5399857d8a6114861764182d2e3c5168  2346  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:tests/unit/Hasm.Infrastructure.Tests/MigrationStageColumnUpdatePinTests.cs
a0908405a7a62be11f50b074cbea3bfa6fe58cd31593f56b82bb7d5eef08ebce  21815  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:tests/unit/Hasm.Infrastructure.Tests/MigrationStagePersistenceSchemaTests.cs
57868e5a8eccec9eced89fa869ed239a82447439723ffe6be9046a31fcb1c41d  11007  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:tests/unit/Hasm.Infrastructure.Tests/MigrationTriggerSwitchAllowlistTests.cs
09404548996356563f9118ea2896e562c7831d639b969ceb04322e69b9409a74  17943  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:tests/unit/Hasm.Infrastructure.Tests/PrivilegedAccessTests.cs
54e880bcc95e252d3b8986aa8d130d1eebe97f5387501be7ab57fc697229192c  41171  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:tests/unit/Hasm.Infrastructure.Tests/RetentionExecutorTests.cs
75236eac1eaac6b9fd1023e2d66fb369bc76863b969b7eca206ebad6730c8f88  16419  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:tests/unit/Hasm.Infrastructure.Tests/TrackingLedgerSchemaDerivationTests.cs
ee3c1ed8d92a349decebfeda14ad0bc2c96efca7f45150e3e66f600ce27cc270  11329  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:tools/schema/company-0024-attachments.cjs
84ca6d84d6ce2b5ecaee30da025b8ef6badbf8a29d281df3f5600512336c582d  20418  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:tools/schema/company-0028-commercial.cjs
cdfc3ffa508ea9bf4cd36a1b99e265f7f221232b45231a0532f57598c217fa72  16212  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:tools/schema/company-0030-document-links.cjs
06725d614ff3b8f0a4a444d4b9e6f8920929fbaebaa75190cf95e186d462b330  21970  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:tools/schema/company-0046-purchase-foundation.cjs
f168782ffa1547f3e64ac2f835b69e63ce4b3d910d0e9b09da479772c2a78b2c  34952  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:tools/schema/company-0067-receipt-valuation.cjs
c76e8338d85a0fde93b08c1b9b3717206d060c3e44218acd8d0f18d473f52567  24845  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:tools/schema/company-0071-cheque-register.cjs
6fdbc2ec5f167077857025fcb0362794486d0fc135334ac5804504d4c0ea2266  6885  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:tools/schema/company-0073-recurring-run-ledger.cjs
8be926d8ffecc522cf3b427e69b72c768fed6425779599dbeb0a807a018248c0  28879  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:tools/schema/company-0083-migration-stage.cjs
44d1aedfb622539737baadb73f98e9bf292dbd84dc021a7374970f4b5e2deb00  14406  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:tools/schema/company-0084-migration-evidence.cjs
bda73018074046761df25d969cae706e979eebf726fb577b6a7de439b82579ae  22977  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:tools/schema/company-0085-cheque-represent-outgoing-states.cjs
c2d8b5d59a0214c096a29d128baf4531e708be71b51a60059117a0f710e98ee8  5953  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:tools/schema/lib-b6-generator.cjs
eb3c92d01aea14aea05ad7abc8ecc7423779cca5368b4309698f6ffb539e1ba2  5441  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:tools/schema/system-0049-migration-analyst-preset.cjs
```

## 4a. Reference only, NOT authorized here (separate guard item)
`06227655bf7ec57daa97e34b9be29984e95551f6a33f3d035c4e58f46fb643ec  33707  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:src/backend/Hasm.Infrastructure/SystemDatabase/MigrationGuard.cs`
`1e251766377672859fc8e6c542a59eccd4e0f99e78f17d6b496f7978bfddd292  35804  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:docs/MIGRATION-GUARD.md`
`f68914d9bb6686750fbcb1fb2e4bb247b98ae3aa1a3ef6325edde3fa3f62ad6c  11182  docs/strategy/mig/final/tail1/patches/0083-guard-advisory-lock.patch`

## 5. Findings carried and NOT VERIFIED
- Opus L5 (guard check allows any arguments) and L6 (wiring follow-up: nothing in production writes the new tables yet; `RetentionService` reads the evidence hold) remain open, recorded in the review record.
- NOT VERIFIED by the author: the PostgreSQL runs (reported by the lead; the delta reviewer could not see the run logs either), hosted CI, `ci-guard`, Windows or native behaviour (none involved).
- Not run by anyone: hosted GitHub Actions on this tree.
