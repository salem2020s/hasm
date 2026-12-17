# Owner authorization 0076 to 0082 FINAL (company migrations only; independent of 0083/0084), 2026-12-15

REQUEST ONLY, nothing applied. Scope: S6 supplier clearing register 0076 and chain 0077 report designer, 0078 stock reservations, 0079 recurring template, 0080 reversal dimension guard, 0081 FX rate sources, 0082 indexed audit evidence, with their pins, PostgreSQL tests and registry lines. EXCLUDED: 0083/0084 and the `pg_advisory_xact_lock` guard line (separate package r9). Source of truth for the bytes: the r8 package `OWNER-AUTHORIZATION-CONSOLIDATED-2026-12-15-r8.md` (r7 bytes, three r8 test patches) plus patch 0000.

## 1. Validation evidence (real PostgreSQL via `scripts/test-pg/cloud-validate.sh`, `--trusted-ref`, LOCAL EVIDENCE label)
| Run | Head | Result |
|---|---|---|
| r8 Run B | `ad1ea8f198dc00171863f346588b929d473dbb7a` (tree `3469915556765320036fc23886c53863e8d6a60f`) | FULL SUITE PASS, 8 shards, 3922 executed, 0 failed (evidence `/root/hasm-cloud-validate/1797370192`) |
| r8 Run A | `44cc77a491ef5f19bec520d9c142f079429711b3` | **PENDING: running (shard 5 of 8 dispatched 2026-12-15 ~23:51Z). Same migration SQL bytes as Run B; does not change the authorized bytes.** |
| Dev base candidate | `claude/final-cand-lb-master-01` @ `693211b671c2725269973db0e71a75a67e2021c9` (= `claude/dev-base-lb-master-01` `1255ff80` + Batch 2 fixes `81217a87`; independent Batch 2 delta review APPROVED @ `0783d975`) | **PENDING: queued behind Run A (log `pg-cand.log`), starts automatically. The merged head's own unit run is also pending (7477 passed on the Batch 2 fixes head).** |
Local (no PostgreSQL), final tree of the dev base: see the hand-back. Registry numbers: integration registry header 3772 (632 classes); after this package 3864 (649 classes, = `r8-run-b` header, sum of per-class lines, no duplicates); harness expected total 3922 = 3864 + 58 facts of `SafetyGateTests` (included by every shard filter, not in the registry).

## 2. Protected files to apply onto the integration line (exact authorized bytes = the file at `ad1ea8f1`; the hash block in section 4 pins each by `commit:path`)
Rule: before any PR to main, each file below is brought to the authorized bytes; the 0076 SQL `bb43eaf3` from the inherited commit bbe2d590a is REPLACED by `3e079def`, the 0076 generator `5b3bc095` by `692909d2`, the backend.yml registry lines (`ef4a69b7`) by the r8 registry (`b6bb2a7d`), and the pinned test files by the r8 pins. Hash columns are the first 12 hex characters of the sha256; the left column is the dev base's starting point (`origin/launch/lb-master-01`).
| File | launch base | authorized | Action |
|---|---|---|---|
| `.github/workflows/backend.yml` | `ef4a69b77392` | `b6bb2a7d89d3` | REPLACE inherited/older bytes |
| `src/backend/Hasm.Infrastructure/CompanyDatabase/CompanyRuntimePrivileges.cs` | `54224ae5a0fd` | `18af7d7473ee` | REPLACE inherited/older bytes |
| `src/backend/Hasm.Infrastructure/CompanyDatabase/CompanySchema.AuditUploadEvidence.cs` | `(absent)` | `ed8fc62effeb` | new file |
| `src/backend/Hasm.Infrastructure/CompanyDatabase/CompanySchema.FxRateSources.cs` | `(absent)` | `9fdd68d14424` | new file |
| `src/backend/Hasm.Infrastructure/CompanyDatabase/CompanySchema.RecurringTemplate.cs` | `(absent)` | `8330a94b75c2` | new file |
| `src/backend/Hasm.Infrastructure/CompanyDatabase/CompanySchema.ReportDesigner.cs` | `(absent)` | `4219afec0568` | new file |
| `src/backend/Hasm.Infrastructure/CompanyDatabase/CompanySchema.ReversalDimensionGuard.cs` | `(absent)` | `5f67dfba10ca` | new file |
| `src/backend/Hasm.Infrastructure/CompanyDatabase/CompanySchema.StockReservation.cs` | `(absent)` | `3a415c2843c9` | new file |
| `src/backend/Hasm.Infrastructure/CompanyDatabase/CompanySchema.cs` | `3776c6c6964c` | `500895738b9a` | REPLACE inherited/older bytes |
| `src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/0076_company_supplier_invoice_clearing_register.sql` | `bb43eaf38fad` | `3e079defbcf2` | REPLACE inherited/older bytes |
| `src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/0077_company_report_designer.sql` | `(absent)` | `2cefaa6aecb2` | new file |
| `src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/0078_company_stock_reservations.sql` | `(absent)` | `af45f5e17b5e` | new file |
| `src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/0079_company_recurring_template.sql` | `(absent)` | `9f07a9ceea91` | new file |
| `src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/0080_company_reversal_dimension_guard.sql` | `(absent)` | `cca099fa81df` | new file |
| `src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/0081_company_fx_rate_sources.sql` | `(absent)` | `986b996db440` | new file |
| `src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/0082_company_audit_upload_evidence.sql` | `(absent)` | `736b5420ad0b` | new file |
| `tests/integration/Hasm.Database.IntegrationTests/BranchTests.cs` | `5177f79039be` | `bc07aa07bea0` | REPLACE inherited/older bytes |
| `tests/integration/Hasm.Database.IntegrationTests/Chain0077ReportDesignerTests.cs` | `(absent)` | `7dad3b3bd81f` | new file |
| `tests/integration/Hasm.Database.IntegrationTests/Chain0078ReservationTests.cs` | `(absent)` | `7f571001ac39` | new file |
| `tests/integration/Hasm.Database.IntegrationTests/Chain0079RecurringTemplateTests.cs` | `(absent)` | `6dda28376d6a` | new file |
| `tests/integration/Hasm.Database.IntegrationTests/Chain0080ReversalDimensionGuardTests.cs` | `(absent)` | `cb20e6103b40` | new file |
| `tests/integration/Hasm.Database.IntegrationTests/Chain0081FxRateSourceTests.cs` | `(absent)` | `e5d812509fde` | new file |
| `tests/integration/Hasm.Database.IntegrationTests/Chain0082AuditEvidenceIndexTests.cs` | `(absent)` | `89f774b2d8c4` | new file |
| `tests/integration/Hasm.Database.IntegrationTests/ChainPgTestBase.cs` | `(absent)` | `4689d78eb0f1` | new file |
| `tests/integration/Hasm.Database.IntegrationTests/ChartTests.cs` | `8fd715926490` | `34a58dcfe939` | REPLACE inherited/older bytes |
| `tests/integration/Hasm.Database.IntegrationTests/CommercialAccountingTestTables.cs` | `d171f34e1a28` | `b504b6864d51` | REPLACE inherited/older bytes |
| `tests/integration/Hasm.Database.IntegrationTests/CompanyConfigurationTests.cs` | `0e365225f8a2` | `447ab157bc57` | REPLACE inherited/older bytes |
| `tests/integration/Hasm.Database.IntegrationTests/CompanyProvisioningTests.cs` | `d2d9e8f91adc` | `2d93330dabb0` | REPLACE inherited/older bytes |
| `tests/integration/Hasm.Database.IntegrationTests/CompanyRuntimeIsolationTests.cs` | `e533eb258d97` | `94a24d50119b` | REPLACE inherited/older bytes |
| `tests/integration/Hasm.Database.IntegrationTests/CompanyRuntimeTests.cs` | `bf4101e010bb` | `fb3a7e6efaa3` | REPLACE inherited/older bytes |
| `tests/integration/Hasm.Database.IntegrationTests/EntityLookupPostgresTests.cs` | `(absent)` | `c166e696ad41` | new file |
| `tests/integration/Hasm.Database.IntegrationTests/ExecutionIntegrityTests.cs` | `983ed8d3cacd` | `d3c471053073` | REPLACE inherited/older bytes |
| `tests/integration/Hasm.Database.IntegrationTests/FiscalTests.cs` | `0256b28e01ad` | `d72b0b16d60c` | REPLACE inherited/older bytes |
| `tests/integration/Hasm.Database.IntegrationTests/Lw21/AllocationOpenGateTests.cs` | `5f32e3c39878` | `9a37345e89c4` | REPLACE inherited/older bytes |
| `tests/integration/Hasm.Database.IntegrationTests/PurchaseFoundationTests.cs` | `1e9c56668490` | `b78133b650bb` | REPLACE inherited/older bytes |
| `tests/integration/Hasm.Database.IntegrationTests/ReservationPostingGuardFacts.cs` | `(absent)` | `0c4d2cbb4a05` | new file |
| `tests/integration/Hasm.Database.IntegrationTests/ReservationResolutionStoreFacts.cs` | `(absent)` | `f6a69369df43` | new file |
| `tests/integration/Hasm.Database.IntegrationTests/SupplierInvoiceClearingRegisterCasesTests.cs` | `93c9fc126a25` | `9204a2c6e215` | REPLACE inherited/older bytes |
| `tests/integration/Hasm.Database.IntegrationTests/TrackingGateTestSupport.cs` | `9761595e154d` | `48500c677e2c` | REPLACE inherited/older bytes |
| `tests/integration/Hasm.Database.IntegrationTests/WarehouseTests.cs` | `2b4317ae6a2d` | `8e5606065186` | REPLACE inherited/older bytes |
| `tests/unit/Hasm.Infrastructure.Tests/CompanyChain0077To0081ColumnUpdatePinTests.cs` | `(absent)` | `a8b7558024a0` | new file |
| `tests/unit/Hasm.Infrastructure.Tests/CompanyConfigurationUnitTests.cs` | `94ab62aadf1a` | `d9d0e770ad3d` | REPLACE inherited/older bytes |
| `tests/unit/Hasm.Infrastructure.Tests/CompanySchemaTests.cs` | `e212def34c9c` | `079e8dae1433` | REPLACE inherited/older bytes |
| `tests/unit/Hasm.Infrastructure.Tests/StockReservationRuntimePrivilegesTests.cs` | `(absent)` | `e3573a434b80` | new file |
| `tests/unit/Hasm.Infrastructure.Tests/TrackingLedgerSchemaDerivationTests.cs` | `5f56e0502517` | `22bf3ccf0d41` | REPLACE inherited/older bytes |
| `tools/schema/company-0076-supplier-invoice-clearing-register.cjs` | `5b3bc095dcd0` | `692909d24d2f` | REPLACE inherited/older bytes |
| `tools/schema/company-0077-report-designer.cjs` | `(absent)` | `a364971cbc5a` | new file |
| `tools/schema/company-0078-stock-reservations.cjs` | `(absent)` | `a68fe37174cb` | new file |
| `tools/schema/company-0079-recurring-template.cjs` | `(absent)` | `41a516eebf8d` | new file |
| `tools/schema/company-0080-reversal-dimension-guard.cjs` | `(absent)` | `25ef4ec1fdd8` | new file |
| `tools/schema/company-0081-fx-rate-sources.cjs` | `(absent)` | `446585a46771` | new file |
| `tools/schema/company-0082-audit-upload-evidence.cjs` | `(absent)` | `7b650ab7c747` | new file |

Plus patch 0000 (protected `tools/schema`, Opus TAIL-1 review M2: narrow and correct; exclusion lines for the 0076 migration in the 0028/0030/0046/0067 generators, `referencedBy` in `lib-b6-generator.cjs`, the 0079 exclusion in the 0073 generator): `docs/strategy/mig/final/tail1/patches/0000-generator-exclusions-0076-0079.patch`. Without it `--check` of five older generators fails in hosted CI (confirmed on the integration head). `CompanySchemaTests` version list is [1..82] (in the r8 pins) and the 11 integration pin files carry the journal count 82.

## 3. Owner decisions required
Exact-hash authorization of this set (recommended yes once Run A and the dev base PostgreSQL run pass). Fail-closed open questions are unchanged and affect no SQL byte.

NOT VERIFIED: Run A; the dev-base PostgreSQL run; hosted CI; ci-guard.

## 3a. Two separate decisions (lead's request, owner directive 2026-12-15)
- **Decision 1 (this request): authorize the exact bytes in section 2 and the hash block in section 4** (migrations 0076..0082, generators, `CompanySchema*.cs`, `CompanyRuntimePrivileges.cs`, the `backend.yml` registry bytes, the pinned tests, patch 0000). Evidence for the bytes: r8 Run B FULL SUITE PASS (3922 executed, 3922 passed, 0 failed, 0 skipped). Run A is a second run on the same migration SQL bytes and is pending.
- **Decision 2 (NOT part of this request): launching Local.** Local is launched only by the owner through the runtime; the lead launches nothing. The final launch SHA is reported separately once every condition below holds.
- **No second approval for identical bytes.** After Decision 1 the lead applies exactly those bytes. Any byte that differs from the hash block is a new request. If Run A or the candidate run fails, the lead stops and reports; nothing is applied on a failed run.
- **Launch conditions (none waived):** candidate PostgreSQL run on the exact head FULL SUITE PASS; authorized protected bytes applied and hash-verified; `manifest_error` None for the admission; zero new-file collisions; the 16 `edit_existing` files exist; assignment sha256 matches; final launch commit pushed and verified with `git ls-remote`.
- **Prepared in parallel now:** the apply script and the launch-commit build, so only the final verification remains after the PostgreSQL run.

## 4. Machine-checked hashes
Patch-level (r8 package, restated without the 0083+ stubs) then 0000, then final tree bytes per `commit:path`.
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
d8128a58f2608a0ad00572b9fae8033afb2e6b00280b1f66aa2852482e94fb67  1422  docs/strategy/mig/final/company/r8-test-fixes/pg-tests-m2-compensation-footprint-compare.patch
1a916dbbacbb89f18ea0590b1a3df2e1778ac2b180de7cae6fd6365f9a8dbaeb  2601  docs/strategy/mig/final/company/r8-test-fixes/c34-gate-drill-placeholders.patch
cdaaa81552b6db9ded7ef3da5e40fb71d22471e0eeec10c25410c0677df6b6b0  6324  docs/strategy/mig/final/tail1/patches/0000-generator-exclusions-0076-0079.patch
b6bb2a7d89d38a290831ae26410e84a9ad00b426b78660f5083db0c3dfeed1f6  84003  ad1ea8f198dc00171863f346588b929d473dbb7a:.github/workflows/backend.yml
18af7d7473eec4754317c65a3e12d44d28c892ec65cdb30c427f63ed96da15dc  52290  ad1ea8f198dc00171863f346588b929d473dbb7a:src/backend/Hasm.Infrastructure/CompanyDatabase/CompanyRuntimePrivileges.cs
ed8fc62effeb1a32ce1451e662c3a9e37c84012bd8ced8d5d4617991efd66df3  734  ad1ea8f198dc00171863f346588b929d473dbb7a:src/backend/Hasm.Infrastructure/CompanyDatabase/CompanySchema.AuditUploadEvidence.cs
9fdd68d14424d92b8ef039e1dbdb65d6d67f0f9d9ec4ab358b982d58769d20f0  10502  ad1ea8f198dc00171863f346588b929d473dbb7a:src/backend/Hasm.Infrastructure/CompanyDatabase/CompanySchema.FxRateSources.cs
8330a94b75c2a5a557aa7f597b16878d9eb7dfe1f3059b8a165d185794a35ded  6213  ad1ea8f198dc00171863f346588b929d473dbb7a:src/backend/Hasm.Infrastructure/CompanyDatabase/CompanySchema.RecurringTemplate.cs
4219afec0568e7f75ab9fb61a55886598a2013d58531a268db85388e51f2ef98  5555  ad1ea8f198dc00171863f346588b929d473dbb7a:src/backend/Hasm.Infrastructure/CompanyDatabase/CompanySchema.ReportDesigner.cs
5f67dfba10ca3bc61313b55247e6299b1e20f9e91f2f2488438cfc68b8f6614f  900  ad1ea8f198dc00171863f346588b929d473dbb7a:src/backend/Hasm.Infrastructure/CompanyDatabase/CompanySchema.ReversalDimensionGuard.cs
3a415c2843c9a2d7c67a5d300c585495ba1fd9c2361ad35e95a296bd573c4830  10292  ad1ea8f198dc00171863f346588b929d473dbb7a:src/backend/Hasm.Infrastructure/CompanyDatabase/CompanySchema.StockReservation.cs
500895738b9a0808a2348658bb20712b6197ee46b6743c0f56bff00bd0406676  7353  ad1ea8f198dc00171863f346588b929d473dbb7a:src/backend/Hasm.Infrastructure/CompanyDatabase/CompanySchema.cs
3e079defbcf2c6344f88de514312792002384f2a354cf34b59080ac29c3ea9c6  34988  ad1ea8f198dc00171863f346588b929d473dbb7a:src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/0076_company_supplier_invoice_clearing_register.sql
2cefaa6aecb24905c5cdfa35befaf3b09e098cea7a902a492de1d9d89284a46f  7897  ad1ea8f198dc00171863f346588b929d473dbb7a:src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/0077_company_report_designer.sql
af45f5e17b5ec35a0a8fd6f855669aeb2a844e063eb3b7c71fb0eb72c2a36007  16961  ad1ea8f198dc00171863f346588b929d473dbb7a:src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/0078_company_stock_reservations.sql
9f07a9ceea91190c16b5f7a917f1176b00356709e5f0a96a6aef7f3baea37c62  8697  ad1ea8f198dc00171863f346588b929d473dbb7a:src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/0079_company_recurring_template.sql
cca099fa81dfcdbd287b36999ef6d89668c41ab836914b80c993e927c1c7002f  3571  ad1ea8f198dc00171863f346588b929d473dbb7a:src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/0080_company_reversal_dimension_guard.sql
986b996db440232f1e762b4101d2e09b0819485d030ec4227817e37e469a9258  15006  ad1ea8f198dc00171863f346588b929d473dbb7a:src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/0081_company_fx_rate_sources.sql
736b5420ad0b257daa2b8c40a65ec47ffbe70c9e5a9782ba68f49a21930c5d2f  1116  ad1ea8f198dc00171863f346588b929d473dbb7a:src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/0082_company_audit_upload_evidence.sql
bc07aa07bea09564956218e1fbafaa231a54d8e3e1999626f76cceb4e90be38c  40502  ad1ea8f198dc00171863f346588b929d473dbb7a:tests/integration/Hasm.Database.IntegrationTests/BranchTests.cs
7dad3b3bd81f005dae45147556f4d4bf8d59041c713bf841383c397d9371e35f  8109  ad1ea8f198dc00171863f346588b929d473dbb7a:tests/integration/Hasm.Database.IntegrationTests/Chain0077ReportDesignerTests.cs
7f571001ac398fba6ab0c3bd12e06fa728741c928e38b24aa72eef2e880a6b8c  21477  ad1ea8f198dc00171863f346588b929d473dbb7a:tests/integration/Hasm.Database.IntegrationTests/Chain0078ReservationTests.cs
6dda28376d6a3dd3f8353777e2cf2fff6671e548c34ab6f270b51119196bd9c3  9222  ad1ea8f198dc00171863f346588b929d473dbb7a:tests/integration/Hasm.Database.IntegrationTests/Chain0079RecurringTemplateTests.cs
cb20e6103b407e88c8927f52e0422d65556a15666e19c9583d5f6d102d6d825d  11296  ad1ea8f198dc00171863f346588b929d473dbb7a:tests/integration/Hasm.Database.IntegrationTests/Chain0080ReversalDimensionGuardTests.cs
e5d812509fdeffd326d58cea9f01596792f7825baf6b1e892787e58ed879630c  19294  ad1ea8f198dc00171863f346588b929d473dbb7a:tests/integration/Hasm.Database.IntegrationTests/Chain0081FxRateSourceTests.cs
89f774b2d8c4cfa6c373f95babad53ac8382ef765fb262e4d1084f18f01a89c7  2105  ad1ea8f198dc00171863f346588b929d473dbb7a:tests/integration/Hasm.Database.IntegrationTests/Chain0082AuditEvidenceIndexTests.cs
4689d78eb0f17dc33e62af5dbe73bacba519191db5cc03fda829b909140e4b77  5214  ad1ea8f198dc00171863f346588b929d473dbb7a:tests/integration/Hasm.Database.IntegrationTests/ChainPgTestBase.cs
34a58dcfe939b6625bae5d6573fd0b7ca6ee02dcd934b907093a1111bd3568c3  43217  ad1ea8f198dc00171863f346588b929d473dbb7a:tests/integration/Hasm.Database.IntegrationTests/ChartTests.cs
b504b6864d51c2dd99f3f65c96d555feed34ee904aa301bb1ead220853d49780  7070  ad1ea8f198dc00171863f346588b929d473dbb7a:tests/integration/Hasm.Database.IntegrationTests/CommercialAccountingTestTables.cs
447ab157bc57289828b18df824429c946b20e186550ed49ac3a28797656e77dd  41180  ad1ea8f198dc00171863f346588b929d473dbb7a:tests/integration/Hasm.Database.IntegrationTests/CompanyConfigurationTests.cs
2d93330dabb050dd835d8f1c4101ea18a478871eda2e9dfa13b3e4a721078faf  19058  ad1ea8f198dc00171863f346588b929d473dbb7a:tests/integration/Hasm.Database.IntegrationTests/CompanyProvisioningTests.cs
94a24d50119b0662b50f9be49e3cd737a87ffd36dc187d39a392705fe28d9e62  47983  ad1ea8f198dc00171863f346588b929d473dbb7a:tests/integration/Hasm.Database.IntegrationTests/CompanyRuntimeIsolationTests.cs
fb3a7e6efaa3ebe9559892144eb5cdff3d5efb55dc2b16c5ace0c1915b74f977  27084  ad1ea8f198dc00171863f346588b929d473dbb7a:tests/integration/Hasm.Database.IntegrationTests/CompanyRuntimeTests.cs
c166e696ad416345ffd8347362dbbecafce55f2e744c538cf0e4bd9c879570c4  18972  ad1ea8f198dc00171863f346588b929d473dbb7a:tests/integration/Hasm.Database.IntegrationTests/EntityLookupPostgresTests.cs
d3c471053073189d29aa245aaa6e710a99c599a9482543241bb2f90ee8dfad27  50637  ad1ea8f198dc00171863f346588b929d473dbb7a:tests/integration/Hasm.Database.IntegrationTests/ExecutionIntegrityTests.cs
d72b0b16d60c59212f4c4e2fb96a30c3e9d62877ff9a3cef375d530c0789dfdd  59345  ad1ea8f198dc00171863f346588b929d473dbb7a:tests/integration/Hasm.Database.IntegrationTests/FiscalTests.cs
9a37345e89c4e54fd62129cd0bc29ea381f337071369b86f4930c284a85d772a  9369  ad1ea8f198dc00171863f346588b929d473dbb7a:tests/integration/Hasm.Database.IntegrationTests/Lw21/AllocationOpenGateTests.cs
b78133b650bbfd24506c1a22af80f52ff4ace7129890930c5b9a6784c6e30468  45255  ad1ea8f198dc00171863f346588b929d473dbb7a:tests/integration/Hasm.Database.IntegrationTests/PurchaseFoundationTests.cs
0c4d2cbb4a05e758351e4d7a17f5805de62f84cc4b4d2d3e8dc8e0d53e0d7815  33092  ad1ea8f198dc00171863f346588b929d473dbb7a:tests/integration/Hasm.Database.IntegrationTests/ReservationPostingGuardFacts.cs
f6a69369df438927e8475658f1a1a82b25137f43f6bd00b25e3c6f86587071b1  17278  ad1ea8f198dc00171863f346588b929d473dbb7a:tests/integration/Hasm.Database.IntegrationTests/ReservationResolutionStoreFacts.cs
9204a2c6e2154db07aa11bd8dc20a578be5f62429cfa4b6ba41ebcb890dfb7c9  67618  ad1ea8f198dc00171863f346588b929d473dbb7a:tests/integration/Hasm.Database.IntegrationTests/SupplierInvoiceClearingRegisterCasesTests.cs
48500c677e2ce747d1fd11369d25df245c6e388d29de8ac0f550546a44ceb328  6534  ad1ea8f198dc00171863f346588b929d473dbb7a:tests/integration/Hasm.Database.IntegrationTests/TrackingGateTestSupport.cs
8e560606518613cf032720753fe4d529045fca9818e29a6bf7f10e2b86ca3eb3  21982  ad1ea8f198dc00171863f346588b929d473dbb7a:tests/integration/Hasm.Database.IntegrationTests/WarehouseTests.cs
a8b7558024a07035ac24a72389b14805155cd8b2fe1b41c690edaeb9ca237c26  3932  ad1ea8f198dc00171863f346588b929d473dbb7a:tests/unit/Hasm.Infrastructure.Tests/CompanyChain0077To0081ColumnUpdatePinTests.cs
d9d0e770ad3d66b4b1e86453c016438583f79eb19e028965fb7561a78001f14e  38525  ad1ea8f198dc00171863f346588b929d473dbb7a:tests/unit/Hasm.Infrastructure.Tests/CompanyConfigurationUnitTests.cs
079e8dae14334179a2245b35ff0539d8f30af94939d96a3cb03957e1c456ad42  2941  ad1ea8f198dc00171863f346588b929d473dbb7a:tests/unit/Hasm.Infrastructure.Tests/CompanySchemaTests.cs
e3573a434b80b9aaa4a7433ec857f03228e1eac161d40f2b2073737e69c368e0  2630  ad1ea8f198dc00171863f346588b929d473dbb7a:tests/unit/Hasm.Infrastructure.Tests/StockReservationRuntimePrivilegesTests.cs
22bf3ccf0d4159db03dca1e919083bda29ece69ca79665c0900d5ee2e5c152c2  16344  ad1ea8f198dc00171863f346588b929d473dbb7a:tests/unit/Hasm.Infrastructure.Tests/TrackingLedgerSchemaDerivationTests.cs
692909d24d2fa25a1da8fadddc7ec2f45aa4d9587256adb7e8b2769c143e5d63  51992  ad1ea8f198dc00171863f346588b929d473dbb7a:tools/schema/company-0076-supplier-invoice-clearing-register.cjs
a364971cbc5a2e3c22b8c6253b358e1de1191d33ebc2115f991d2c3b251289a0  9333  ad1ea8f198dc00171863f346588b929d473dbb7a:tools/schema/company-0077-report-designer.cjs
a68fe37174cb4594012b8086ac580353984836d3c3d39bc16ecf4d63d6f1b624  19780  ad1ea8f198dc00171863f346588b929d473dbb7a:tools/schema/company-0078-stock-reservations.cjs
41a516eebf8d6d52dfc6c47ddb0152d42d0d83d3fa16c99eea7ee2590240440f  10739  ad1ea8f198dc00171863f346588b929d473dbb7a:tools/schema/company-0079-recurring-template.cjs
25ef4ec1fdd826ac043ba9d4a845de6cc10df447d657063b44713d2898de1719  5413  ad1ea8f198dc00171863f346588b929d473dbb7a:tools/schema/company-0080-reversal-dimension-guard.cjs
446585a467719b2e4d6dfd97c0bc7c3f92eb23d535be8b2f30bf90cdaf7d6228  18128  ad1ea8f198dc00171863f346588b929d473dbb7a:tools/schema/company-0081-fx-rate-sources.cjs
7b650ab7c74722fb4452f287708233fda1643c6b42677045cd8f49d59f3fce89  2117  ad1ea8f198dc00171863f346588b929d473dbb7a:tools/schema/company-0082-audit-upload-evidence.cjs
```
