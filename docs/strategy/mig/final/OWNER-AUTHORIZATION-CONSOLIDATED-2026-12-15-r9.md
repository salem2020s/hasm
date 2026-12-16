# Owner authorization package r9 (consolidated: r8 set 0076 to 0082 + generator exclusions + TAIL-1 0083/0084), 2026-12-15

REQUEST ONLY: r9 is not an authorization and nothing in it is applied. It is READY FOR EXACT-HASH OWNER AUTHORIZATION only after (1) r8 Run A, (2) the TAIL-1 PostgreSQL run of the tree named in section 5 and (3) a delta review of the changed 0084 patches pass; until then every line is a candidate. Prepared by the database/migration workstream. Renumbering accepted in principle by the owner: stage persistence 0085 to **0083**, evidence retention 0086 to **0084**; chain 0076..0084 contiguous (proved by the `CompanySchemaTests` version list [1..84] passing in the tested tree, and by the loader's gap rule).

## 1. Content and apply order (to integration after the inherited-change reconciliation below, then to main only by merged PR)
1. r8 set unchanged (r8 document, same hashes: S6 delta-8 patch 0076, chain 0077 to 0082, pins, PostgreSQL test patches incl. the three r8 test fixes, DP-02 lines). r8 Run B on real PostgreSQL: FULL SUITE PASS (3922 executed, 0 failed; evidence `/root/hasm-cloud-validate/1797370192`). Run A: pending.
2. `tail1/patches/0000-generator-exclusions-0076-0079.patch` (protected `tools/schema`): REQUIRED WITH r8, not optional: without it the generator `--check` steps of company 0028, 0030, 0046, 0067 (already on the integration head, because of the 0076 SQL) and 0073 (once 0079 exists) fail in hosted CI (review finding M2). It adds exact file-name exclusions and a `referencedBy` option in `lib-b6-generator.cjs`; drift of any authorized file still fails `--check` (reviewer mutation test).
3. TAIL-1, each its OWN authorization line: `0083-protected-change` (migration stage persistence SQL, dictionary, generator, runtime catalog entries, check step), `0083-guard-advisory-lock` (MigrationGuard: allow ONLY the transaction-scoped `pg_advisory_xact_lock(...)` plain call; owner open to it, subject to independent security approval of THIS exact diff: the TAIL-1 Opus review recommends accepting; NOT authorized to apply), `0083-pins-and-tests`, `0084-protected-change` (migration evidence retention SQL, dictionary, generator, catalog entries, check step, and the retention reader below), `0084-pins-and-tests`.
4. Review M1 resolution: the evidence legal-hold table keeps the logical name `MigrationEvidenceHold`; `RetentionService.KnownHoldTables` lists it and the reader now returns `attachment_hold` when the NEWEST event of any stage is a place (fail closed: unreadable or, at migration level 0084 or later, missing table gives `hold_check_failed`; below 0084 no table means no hold); pinned in `RetentionExecutorTests`. Review L1 (comment fragment) and L3 (unit pins of the exact stage and profile-request column-update lists; quoted-identifier clause of the guard) fixed. L2 (guard: refuse `CREATE FUNCTION` of any `pg_` name) and L4 stay recorded follow-ups.

## 2. Inherited protected changes on `origin/feature/batch-1-2-cloud` (commit bbe2d590a; see `INHERITED-PROTECTED-CHANGES-bbe2d590a.md`): exact files and exact authorized bytes
Rule: before any PR to `main` each differing file is replaced by the authorized bytes (equivalently: revert the inherited commit's protected files, then apply the r8 chain, 0000 and TAIL-1 patches in order); files that are not part of the authorized set at all must be reverted. Hash columns are the first 16 hex characters of the sha256 (integration head at the time of writing, then `origin/validation/r8-run-b`, whose protected files equal r8 chain applied).
| File | integration head | authorized (r8-run-b) | Action |
|---|---|---|---|
| `.github/workflows/backend.yml` | `ef4a69b77392cbfa` | `b6bb2a7d89d38a29` | DIFFERS: replace by the authorized bytes (the r8 patch chain applied in order); revert on integration before any PR to main |
| `src/backend/Hasm.Infrastructure/CompanyDatabase/CompanyRuntimePrivileges.cs` | `54224ae5a0fd42cf` | `18af7d7473eec475` | DIFFERS: replace by the authorized bytes (the r8 patch chain applied in order); revert on integration before any PR to main |
| `src/backend/Hasm.Infrastructure/CompanyDatabase/CompanySchema.SupplierInvoiceClearing.cs` | `e640fd99d5b22250` | `e640fd99d5b22250` | identical to r8-run-b: keep |
| `src/backend/Hasm.Infrastructure/CompanyDatabase/CompanySchema.cs` | `3776c6c6964cd042` | `500895738b9a0808` | DIFFERS: replace by the authorized bytes (the r8 patch chain applied in order); revert on integration before any PR to main |
| `src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/0076_company_supplier_invoice_clearing_register.sql` | `bb43eaf38fade769` | `3e079defbcf2c634` | DIFFERS: replace by the authorized bytes (the r8 patch chain applied in order); revert on integration before any PR to main |
| `tools/schema/company-0076-supplier-invoice-clearing-register.cjs` | `5b3bc095dcd0629e` | `692909d24d2fa25a` | DIFFERS: replace by the authorized bytes (the r8 patch chain applied in order); revert on integration before any PR to main |
| `tests/integration/Hasm.Database.IntegrationTests/SupplierInvoiceClearingRegisterCasesTests.cs` | `93c9fc126a25ae9c` | `9204a2c6e2154db0` | DIFFERS: replace by the authorized bytes (the r8 patch chain applied in order); revert on integration before any PR to main |
| `tests/integration/Hasm.Database.IntegrationTests/SupplierInvoiceClearingRegisterTests.cs` | `9dc21b6b36e83d88` | `9dc21b6b36e83d88` | identical to r8-run-b: keep |
| `tests/integration/Hasm.Database.IntegrationTests/ReceiptValuationTests.cs` | `03107c78b1bc4a03` | `03107c78b1bc4a03` | identical to r8-run-b: keep |
| `tests/integration/Hasm.Database.IntegrationTests/CommercialAccountingTestTables.cs` | `d171f34e1a289175` | `b504b6864d51c2dd` | DIFFERS: replace by the authorized bytes (the r8 patch chain applied in order); revert on integration before any PR to main |
| `tests/unit/Hasm.Infrastructure.Tests/SupplierInvoiceClearingSchemaDerivationTests.cs` | `c9651252361c2c0b` | `c9651252361c2c0b` | identical to r8-run-b: keep |

The other test files changed by that commit (BranchTests, ChartTests, CompanyConfigurationTests, CompanyProvisioningTests, CompanyRuntimeIsolationTests, CompanyRuntimeTests, ExecutionIntegrityTests, FiscalTests, PurchaseFoundationTests, WarehouseTests, CompanyConfigurationUnitTests, CompanySchemaTests) are journal-count pins that the r8 pins patch and TAIL-1 pins patches supersede; they must also be brought to the authorized bytes (the final tested tree is `claude/mig-tail-work` below). Registry lines in `backend.yml` differ and are replaced by the DP-02 lines of sections 3 and 4.

## 3. Exact registry numbers (reconciled; sums computed from the files, not from the documents)
- Registry in `.github/workflows/backend.yml`: integration head 3772 (632 classes); `r8-run-a` 3773 (632); `r8-run-b` header 3864 = sum of the 649 per-class lines (no duplicates).
- Harness expected total for `r8-run-b`: **3922** = 3864 registered + **58** executed facts of `SafetyGateTests`, which every shard filter includes and the registry does not list. Shards 530 / 409 / 493 / 477 / 473 / 513 / 495 / 532 = 3922; classes 79+79+82+81+81+83+82+82 = 649. (The r7 shard-6 TRX of 513 was real; the earlier '532' for shard 6 was a transcription of shard 8.) The r8 document's `3864` is the registry header; `3922` is the harness number; both are right.
- TAIL-1 adds `MigrationStagePersistenceTests` 18 (17 + 1 role) and `MigrationEvidenceTests` 14 (12 + 2, incl. 2 PG facts for the retention reader `ReadEvidenceHoldCodeAsync`): registry header 3864 to **3896**, harness expected **3954** (3896 + 58). Counts are by source discovery of the final tree; verified by the PostgreSQL run only after it passes.

## 4. Tests executed on the final tested tree (`claude/mig-tail-work`, see section 5), no PostgreSQL
Unit project `Hasm.Infrastructure.Tests`: 6674 passed, 0 failed, 0 skipped (Release). Integration project: compiled, 0 errors, not executed. Every `tools/schema/company-00*.cjs --check` passes. Patch series applies cleanly in order to `ad1ea8f198dc00171863f346588b929d473dbb7a` (r8-run-b) and reproduces the tested tree except the registry lines.

## 5. Heads
Tested tree: branch `claude/mig-tail-work` head `f431ec3d43278b3f24f441b7a325e3e2c89d81e7` (base r8-run-b `ad1ea8f198dc00171863f346588b929d473dbb7a`; code identical to the patch series; its backend.yml carries the registry lines of section 3).

## 6. Owner decisions genuinely required (each with a recommended default)
1. Exact-hash authorization of r8 set + patch 0000 + 0083 + 0084 (recommended: yes after the Run A, TAIL-1 and delta review gates).
2. The guard allow-list line `0083-guard-advisory-lock` as its own line (recommended: accept; the independent security review of this exact diff is recorded).
3. Open fail-closed questions that do not change any SQL byte: Q-MIG-009 profile defaults, retention periods and legal-hold semantics (nothing purges), cheque identity.

NOT VERIFIED: r8 Run A and the TAIL-1 PostgreSQL run (pending), hosted CI on any head, delta review of the changed 0084 patches, ci-guard.

## 7. Machine-checked hashes (r8 valid set restated, plus TAIL-1; void set stays in the r8 document)
```hashes
985cde8c7af4a1442f4e1914446f89ef2393bcfc096034b53a9488fd509dd701  234504  docs/strategy/mig/final/s6/delta8-draft/owner-patch/s6-protected-changes.patch
3e079defbcf2c6344f88de514312792002384f2a354cf34b59080ac29c3ea9c6  34988  docs/strategy/mig/final/s6/delta8-draft/0076_company_supplier_invoice_clearing_register.sql.candidate
515a425a8c30af51bc689c2e1317b2606787db59726e16eff592f35d074864be  52471  docs/strategy/mig/final/s6/delta8-draft/company-0076-supplier-invoice-clearing-register.cjs.draft
e640fd99d5b2225073526075c086a4632deba83a6bb58cde28e2523ccd267713  7178  docs/strategy/mig/final/s6/delta8-draft/CompanySchema.SupplierInvoiceClearing.cs.candidate
2cefaa6aecb24905c5cdfa35befaf3b09e098cea7a902a492de1d9d89284a46f  7897  docs/strategy/mig/final/company/0077_company_report_designer.sql.candidate
a364971cbc5a2e3c22b8c6253b358e1de1191d33ebc2115f991d2c3b251289a0  9333  docs/strategy/mig/final/company/company-0077-report-designer.cjs.draft
4219afec0568e7f75ab9fb61a55886598a2013d58531a268db85388e51f2ef98  5555  docs/strategy/mig/final/company/CompanySchema.ReportDesigner.cs.candidate
f9787859619cda4315ecfd532cb388dfb6d79bfa4b9c26efb32df59f26fc26b5  38865  docs/strategy/mig/final/company/patches/0077-protected-change.patch
af45f5e17b5ec35a0a8fd6f855669aeb2a844e063eb3b7c71fb0eb72c2a36007  16961  docs/strategy/mig/final/company/0078_company_stock_reservations.sql.candidate
a68fe37174cb4594012b8086ac580353984836d3c3d39bc16ecf4d63d6f1b624  19780  docs/strategy/mig/final/company/company-0078-stock-reservations.cjs.draft
3a415c2843c9a2d7c67a5d300c585495ba1fd9c2361ad35e95a296bd573c4830  10292  docs/strategy/mig/final/company/CompanySchema.StockReservation.cs.candidate
3f50c123ded9d68e0d97459059f6478b42648cc41ef0956220d5f7512564d4b1  69847  docs/strategy/mig/final/company/patches/0078-protected-change.patch
9f07a9ceea91190c16b5f7a917f1176b00356709e5f0a96a6aef7f3baea37c62  8697  docs/strategy/mig/final/company/0079_company_recurring_template.sql.candidate
41a516eebf8d6d52dfc6c47ddb0152d42d0d83d3fa16c99eea7ee2590240440f  10739  docs/strategy/mig/final/company/company-0079-recurring-template.cjs.draft
8330a94b75c2a5a557aa7f597b16878d9eb7dfe1f3059b8a165d185794a35ded  6213  docs/strategy/mig/final/company/CompanySchema.RecurringTemplate.cs.candidate
820c29ce167a8e60cd8fb217529dc47e6070b57f050f798bd806d37b4491755a  41961  docs/strategy/mig/final/company/patches/0079-protected-change.patch
cca099fa81dfcdbd287b36999ef6d89668c41ab836914b80c993e927c1c7002f  3571  docs/strategy/mig/final/company/0080_company_reversal_dimension_guard.sql.candidate
25ef4ec1fdd826ac043ba9d4a845de6cc10df447d657063b44713d2898de1719  5413  docs/strategy/mig/final/company/company-0080-reversal-dimension-guard.cjs.draft
5f67dfba10ca3bc61313b55247e6299b1e20f9e91f2f2488438cfc68b8f6614f  900  docs/strategy/mig/final/company/CompanySchema.ReversalDimensionGuard.cs.candidate
547635d48e04f483fb0096a9eb3e1977803fbacccd683253727f8f9a96761372  18512  docs/strategy/mig/final/company/patches/0080-protected-change.patch
986b996db440232f1e762b4101d2e09b0819485d030ec4227817e37e469a9258  15006  docs/strategy/mig/final/company/0081_company_fx_rate_sources.sql.candidate
446585a467719b2e4d6dfd97c0bc7c3f92eb23d535be8b2f30bf90cdaf7d6228  18128  docs/strategy/mig/final/company/company-0081-fx-rate-sources.cjs.draft
9fdd68d14424d92b8ef039e1dbdb65d6d67f0f9d9ec4ab358b982d58769d20f0  10502  docs/strategy/mig/final/company/CompanySchema.FxRateSources.cs.candidate
6b2955ab31f3bb0996721b637b793f5dbe89ab09689ec9912a7fb0b76ff3ab07  61274  docs/strategy/mig/final/company/patches/0081-protected-change.patch
736b5420ad0b257daa2b8c40a65ec47ffbe70c9e5a9782ba68f49a21930c5d2f  1116  docs/strategy/mig/final/company/0082_company_audit_upload_evidence.sql.candidate
7b650ab7c74722fb4452f287708233fda1643c6b42677045cd8f49d59f3fce89  2117  docs/strategy/mig/final/company/company-0082-audit-upload-evidence.cjs.draft
ed8fc62effeb1a32ce1451e662c3a9e37c84012bd8ced8d5d4617991efd66df3  734  docs/strategy/mig/final/company/CompanySchema.AuditUploadEvidence.cs.candidate
e4b5d723260ffa958f57e58837d5e90c2a7d5f4b5a920c9c2e6301feb7e2010c  12640  docs/strategy/mig/final/company/patches/0082-protected-change.patch
70d59c6c000d18413861b8424301c14c309dbccb1a35b444d490a220ff0a3872  33807  docs/strategy/mig/final/company/patches/integration-pins-0077-0082.patch
a4c61b63dc6b91260d1ae46fa0ea7a10a416f9221c669200dc9f0c8fc579e8cc  80158  docs/strategy/mig/final/company/patches/pg-tests-0077-0082.patch
aaef09edb4bf7c3291f9c8e207fe837b9978bd145d889da0e0d14cbaea24d953  33788  docs/strategy/mig/final/company/patches/pg-tests-qr7-guard.patch
97e63319dd5f7ec1b0bbfea2cf70c1ba9384fbf9bb131b64c7b98a1a6a8d9411  17871  docs/strategy/mig/final/company/patches/pg-tests-resv-resolution-store.patch
882e8704a17a6a34332d06459e4feed21c55107bd8282f66cb477f7408ef8c90  19549  docs/strategy/mig/final/company/patches/pg-tests-n4-entity-lookup.patch
541c959414d244e85703cc0bf50136b749149d79d842f1579df4e65919a44f48  4506  docs/strategy/mig/final/company/CHAIN-ANCHOR-CHECK-2026-12-15.md
b9ad4e6d3780e87df4e8aa3c87ea81915789f791814ef527a68ec381924f84ed  2691  docs/strategy/mig/final/company-tail/0083-cheque-identity-key.DRAFT-NOT-READY.md
9777aa6a2e1e0db466271bbc87b8b401b994576c9fdc04d364fa7882e196576c  3026  docs/strategy/mig/final/company-tail/0084-cheque-represent-outgoing-states.DRAFT-NOT-READY.md
d2800f11df75956f28803da17ed0ee5fa3ff300fc0250e42a598718d1c8d8110  2599  docs/strategy/mig/final/company-tail/0085-stage-persistence-m4b.DRAFT-NOT-READY.md
da9d2bf43de698ee1cef5df0ffa9baa5f8120f1cfdb38af33ca5a1ad2274417e  2352  docs/strategy/mig/final/company-tail/0086-migration-evidence-retention-m8.DRAFT-NOT-READY.md
0ea1a3cb49f48374381915248157409113ba757cf3eee9957c8813377b6ab9b0  13914  docs/strategy/mig/final/company-tail/0087_company_trial_counter.sql.draft
0b288b1ebbe1ea33a98082f72be0e6d348c2231714c88c947cbb73a491316a43  2108  docs/strategy/mig/final/system/0049_migration_analyst_preset.sql.candidate
8ec77fc009ea5233bc883440a2abba8dd15e907e3905e0526e7832673993cfb3  5450  docs/strategy/mig/final/system/0049-protected-changes.patch.draft
f838a00d51d99c3b8a82db281ddb89423ab96e6e67bcb0a279098c4c21122659  6667  docs/strategy/mig/final/system/0052_dr_persistent_stores.sql.candidate
7d907d1b197749b347f6c3f538d597257fd1d0655bd06cab426dcc6d85290b77  958  docs/strategy/mig/final/system/0052-protected-changes.patch.draft
e9e289fdf34823eb3288eb2944da8a97500dd203ded496bd1317a6cd58e659ff  1322  docs/strategy/mig/final/system/0053_session_revoke_reason.sql.candidate
5975018019b3470bc9f5e64791848d3f34bc147cbf05d0cd87af72e8563ab166  8049  docs/strategy/mig/final/system/0055_licence_state.sql.draft
ff16c36b45382783f5a8e12571f02325f2def27f3e436d525ff72846161ff5eb  3167  docs/strategy/mig/final/system/0050-operational-presets.DRAFT-NOT-READY.md
2fcc1d9ab9157d1932190efde962390c4d4e809ff2e803926238d221f58b41e2  2442  docs/strategy/mig/final/system/0051-migration-permission-seed.DRAFT-NOT-READY.md
25a98f54837d6e3391cf8af611e0975cfc925218392c7a3e02d2d10c97b0cd51  3040  docs/strategy/mig/final/system/0054-backup-cutover-persistence.DRAFT-NOT-READY.md
8f181d68c5d61ddc78270b16f1e1199277ebb0ab0bed886f58f95d8129f10674  14200  docs/strategy/mig/RESERVATIONS-RESOLVE-CODE.patch.draft
d8128a58f2608a0ad00572b9fae8033afb2e6b00280b1f66aa2852482e94fb67  1422  docs/strategy/mig/final/company/r8-test-fixes/pg-tests-m2-compensation-footprint-compare.patch
1a916dbbacbb89f18ea0590b1a3df2e1778ac2b180de7cae6fd6365f9a8dbaeb  2601  docs/strategy/mig/final/company/r8-test-fixes/c34-gate-drill-placeholders.patch
cdaaa81552b6db9ded7ef3da5e40fb71d22471e0eeec10c25410c0677df6b6b0  6324  docs/strategy/mig/final/tail1/patches/0000-generator-exclusions-0076-0079.patch
f68914d9bb6686750fbcb1fb2e4bb247b98ae3aa1a3ef6325edde3fa3f62ad6c  11182  docs/strategy/mig/final/tail1/patches/0083-guard-advisory-lock.patch
2751d14b34b228d286e35781fe2d9464e34cb654004bef6a4d5e7e8a92bb2889  94595  docs/strategy/mig/final/tail1/patches/0083-pins-and-tests.patch
30e706ca53b75041fa20d4c843305c5643b3aeda8be163580f5fdaa536ab3c94  78784  docs/strategy/mig/final/tail1/patches/0083-protected-change.patch
2878abd0ecd66e97bf7fe102370350274d340bf42c4110b0a51b00518850b365  72430  docs/strategy/mig/final/tail1/patches/0084-pins-and-tests.patch
25bc5e1c4a3788b0670acef037b5cd6cf65da95ea2d142595b46987509c1e5f1  52155  docs/strategy/mig/final/tail1/patches/0084-protected-change.patch
6d4fd67f7d061e548fbc7b842b15c5d7b869a37d61caed470ee9a02ebec15f1b  24736  docs/strategy/mig/final/tail1/generated/0083_company_migration_stage.sql.candidate
359d27818c9f97025f054ba5a2b9107d5301ff07f7aca96902c355f2645b73db  11900  docs/strategy/mig/final/tail1/generated/0084_company_migration_evidence.sql.candidate
6c22881673149d1c5d33883746571978deb3e955a10e4909f05aedfb4a97152c  6092  docs/strategy/mig/final/tail1/generated/CompanySchema.MigrationEvidence.cs.candidate
6b9af895a99b5cd283c49b22418bf92d7ba9205933f2d0ae453daa7ed5de40a7  13634  docs/strategy/mig/final/tail1/generated/CompanySchema.MigrationStage.cs.candidate
8be926d8ffecc522cf3b427e69b72c768fed6425779599dbeb0a807a018248c0  28879  docs/strategy/mig/final/tail1/generated/company-0083-migration-stage.cjs.candidate
44d1aedfb622539737baadb73f98e9bf292dbd84dc021a7374970f4b5e2deb00  14406  docs/strategy/mig/final/tail1/generated/company-0084-migration-evidence.cjs.candidate
```
