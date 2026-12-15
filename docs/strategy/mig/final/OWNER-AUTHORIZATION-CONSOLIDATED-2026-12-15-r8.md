# Owner authorization package r8 (test-patch corrections only), 2026-12-15

Revision 8 prepared by Cloud on `claude/r8-package` (base `origin/feature/batch-1-2-cloud` `ae79abc1`). **r8 is a reconciliation record, not an authorization (NO authorization is granted).** It changes exactly three PostgreSQL TEST patches after r7 Run B exposed three test-patch defects. **No migration SQL byte, generator, dictionary or protected patch of r7 changes**: the migration hashes 0076 to 0082 below are restated from r7 and recomputed. r7 stays the package for every artifact not listed in section 1 (its `resv-resolution-store` line now names the old bytes by commit and carries a "superseded by r8" note). Decision: D-670.

## 1. What changed versus r7 (test patches only)
| Patch | Defect on r7 Run B (validation/r7-run-b `bbbd8be6`, tree `576a5635`) | old sha256 | new sha256 |
|---|---|---|---|
| `company/patches/pg-tests-resv-resolution-store.patch` | `ReservationResolutionStoreFacts` fixture did not create a real shortfall before the other-position refusal check | `aa4f3d985bfc82c7dd552feab6eb4de676834178be5ab1b8ce7e6d9c8f47800a` | `97e63319dd5f7ec1b0bbfea2cf70c1ba9384fbf9bb131b64c7b98a1a6a8d9411` |
| `company/r8-test-fixes/pg-tests-m2-compensation-footprint-compare.patch` (applies after `pg-tests-qr7-guard.patch`) | M2 compensation footprint comparison in `ReservationPostingGuardFacts` | new file (no old hash) | `d8128a58f2608a0ad00572b9fae8033afb2e6b00280b1f66aa2852482e94fb67` |
| `company/r8-test-fixes/c34-gate-drill-placeholders.patch` | C34 gate drill: runtime-access check needs every catalog table, only the 0076 register had a placeholder | new file (no old hash) | `1a916dbbacbb89f18ea0590b1a3df2e1778ac2b180de7cae6fd6365f9a8dbaeb` |

Unchanged and verified: `git diff origin/validation/r7-run-b origin/validation/r8-run-b -- '*.sql' src` is empty (no SQL, no production source). Migration hashes 0076 to 0082 (restated from r7; the section 4 block is machine-checked):
- `docs/strategy/mig/final/s6/delta8-draft/0076_company_supplier_invoice_clearing_register.sql.candidate`: `3e079defbcf2c6344f88de514312792002384f2a354cf34b59080ac29c3ea9c6`
- `docs/strategy/mig/final/company/0077_company_report_designer.sql.candidate`: `2cefaa6aecb24905c5cdfa35befaf3b09e098cea7a902a492de1d9d89284a46f`
- `docs/strategy/mig/final/company/0078_company_stock_reservations.sql.candidate`: `af45f5e17b5ec35a0a8fd6f855669aeb2a844e063eb3b7c71fb0eb72c2a36007`
- `docs/strategy/mig/final/company/0079_company_recurring_template.sql.candidate`: `9f07a9ceea91190c16b5f7a917f1176b00356709e5f0a96a6aef7f3baea37c62`
- `docs/strategy/mig/final/company/0080_company_reversal_dimension_guard.sql.candidate`: `cca099fa81dfcdbd287b36999ef6d89668c41ab836914b80c993e927c1c7002f`
- `docs/strategy/mig/final/company/0081_company_fx_rate_sources.sql.candidate`: `986b996db440232f1e762b4101d2e09b0819485d030ec4227817e37e469a9258`
- `docs/strategy/mig/final/company/0082_company_audit_upload_evidence.sql.candidate`: `736b5420ad0b257daa2b8c40a65ec47ffbe70c9e5a9782ba68f49a21930c5d2f`

## 2. r8 run procedure (throwaway, never merged, `--trusted-ref` by the lead only, `scripts/test-pg/cloud-validate.sh`)
- `validation/r8-run-a` = `validation/r7-run-a` + the C34 patch only (applies cleanly; harmless on the delta-8 tree: the C34 loop uses `CommercialAccountingTestTables.Since0072`, which already lists the 0076 register, so the placeholder set is the same there). SHA `44cc77a491ef5f19bec520d9c142f079429711b3`, tree `62ec0562624254723b685fe69d280cee1480182d`.
- `validation/r8-run-b` = `validation/r7-run-b` + three ordered commits: (1) resv-resolution-store patch (r7 old patch reversed, new patch applied), (2) M2 footprint compare, (3) C34 placeholders. SHA `ad1ea8f198dc00171863f346588b929d473dbb7a`, tree `3469915556765320036fc23886c53863e8d6a60f`. The integration project builds (Release, 0 errors, 264 warnings, not PostgreSQL). Registry unchanged (no count changes).
- Run: eight-shard FULL run on Run B; Run A as class-level or full as the owner accepted for r6.

## 3. Expected counts and DP-02 item
- r7 Run B PostgreSQL executed per shard (TRX, SHA `bbbd8be6`, all passed in the shards found under `/root/hasm-cloud-validate`): shard 2 409, shard 4 477, shard 6 513, shard 7 495, shard 8 532. Lead-reported (Cloud): shard 1 530, 2 409, 3 493, 4 477, 5 473, 6 532. Shards 1, 3 and 5 were not found in that directory. DISCREPANCY to reconcile by the lead: shard 6 TRX 513 vs reported 532 (shard 8 TRX is 532); the r8 run should record the true per-shard counts.
- Unit (Local r7 Run B): 6652.
- Owner DP-02 item: the integration registry line for `EmergencyAccountDatabaseTests` says 12 but the source has 13 facts (registry mismatch; count correction is DP-02 bookkeeping and is not changed here).

## 4. Machine-checked hash block
Format as r7. Valid = the r7 set with the resv-resolution-store line replaced and the two r8 patches added. Void = r7 void set plus the old resv-resolution-store bytes (commit `70bbc13a`).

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
1b297524e1d9c5a1be9b9c12e8adb00ad2f9ba79de676a2fcdfd0b07e077ebb6  2263  docs/strategy/mig/final/company-tail/0085-stage-persistence-m4b.DRAFT-NOT-READY.md
128b1bfbc2c6efc885e35d59cb94285080e25f4770319ab6756c01d520a10923  2016  docs/strategy/mig/final/company-tail/0086-migration-evidence-retention-m8.DRAFT-NOT-READY.md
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
```

```void-hashes
13e8f2bad50009cd211e182b3292773144c73c8bc49cc7f601f488292d9ebb08  16956  e8857fc19651f41b77d708f4c59c94ea71499818:docs/strategy/mig/final/company/0078_company_stock_reservations.sql.candidate
6aa030f6c2f531c2e1e5808058084f1cb7b3f15c0f651bae21b07d739d753394  19775  e8857fc19651f41b77d708f4c59c94ea71499818:docs/strategy/mig/final/company/company-0078-stock-reservations.cjs.draft
c95ad70a3583c78424fb11e684531478c5801dd09f6c83211f1ff9af043e3e6d  69837  e8857fc19651f41b77d708f4c59c94ea71499818:docs/strategy/mig/final/company/patches/0078-protected-change.patch
13702109ccc2bec63ac48214922cb500f72d3f4a592ae2c66d45cd57e7ae5910  234900  70d0b3fc98ec2a7827289588e0e4da7087d1b221:docs/strategy/mig/final/s6/delta8-draft/owner-patch/s6-protected-changes.patch
bb43eaf38fade7693d3c10bf56650dcc98285158491aadf22c6bf0e6c85daaa5  35178  70d0b3fc98ec2a7827289588e0e4da7087d1b221:docs/strategy/mig/final/s6/delta8-draft/0076_company_supplier_invoice_clearing_register.sql.candidate
a6f164636e3213cf5623d3d135765fc7688379324549606bf697c3c0555fe34b  52785  70d0b3fc98ec2a7827289588e0e4da7087d1b221:docs/strategy/mig/final/s6/delta8-draft/company-0076-supplier-invoice-clearing-register.cjs.draft
360950f4fb4cb5a78673f38913a0a750342abb2589af057745f1800032718475  8030  70d0b3fc98ec2a7827289588e0e4da7087d1b221:docs/strategy/mig/final/company/0078_company_report_designer.sql.candidate
5bf18fdc60780c9e22d12bf6c82e824efce54b914de99e9899779114acb71757  9555  70d0b3fc98ec2a7827289588e0e4da7087d1b221:docs/strategy/mig/final/company/company-0078-report-designer.cjs.draft
707b34c94579f4f16d62ff99bbe03e9b92e1ed4d150e3e48df581f8b57ca66aa  5555  70d0b3fc98ec2a7827289588e0e4da7087d1b221:docs/strategy/mig/final/company/CompanySchema.ReportDesigner.cs.candidate
6da9ddd1eac1458ab1c613ecba442ef388fd7118db702c8637e0b29bcd971c97  39224  70d0b3fc98ec2a7827289588e0e4da7087d1b221:docs/strategy/mig/final/company/patches/0078-protected-change.patch
310f76f57592f568061b0b43d1f77954b4030b4018bf26d45c788ecfd46b4d08  17235  70d0b3fc98ec2a7827289588e0e4da7087d1b221:docs/strategy/mig/final/company/0079_company_stock_reservations.sql.candidate
f4d1f9a6187471f6edc61b5e437474743f11b954aca8cc17bfdcb0fa01ccac66  20143  70d0b3fc98ec2a7827289588e0e4da7087d1b221:docs/strategy/mig/final/company/company-0079-stock-reservations.cjs.draft
21651b8f4d5776e9c89f3afc4f7dc7007bd5724bb669a727a6c2820b67e554b0  10292  70d0b3fc98ec2a7827289588e0e4da7087d1b221:docs/strategy/mig/final/company/CompanySchema.StockReservation.cs.candidate
82a6130000860147bbe04e9a4934489b8f8b26aba1f299fa02b958e2db4d03e6  70492  70d0b3fc98ec2a7827289588e0e4da7087d1b221:docs/strategy/mig/final/company/patches/0079-protected-change.patch
1538d7a3368ffeb1efedb97d47ad947eb4074494544c7517c2518d710dabd282  8827  70d0b3fc98ec2a7827289588e0e4da7087d1b221:docs/strategy/mig/final/company/0080_company_recurring_template.sql.candidate
7a5012fa209234f1a23c59794c600e52cac6ffa5df0bd8b6d47a9177d214fb4e  10958  70d0b3fc98ec2a7827289588e0e4da7087d1b221:docs/strategy/mig/final/company/company-0080-recurring-template.cjs.draft
4afa644b2a728d756456bdba9bbf5dec112e884999a464953e5b363c94224e5e  6213  70d0b3fc98ec2a7827289588e0e4da7087d1b221:docs/strategy/mig/final/company/CompanySchema.RecurringTemplate.cs.candidate
c7e6417c58b1481c05f81837358617e83021a4d124f8893102d6ab32b6107b75  42318  70d0b3fc98ec2a7827289588e0e4da7087d1b221:docs/strategy/mig/final/company/patches/0080-protected-change.patch
1841fa1a68f2db55b2bae1b2f49981dd7b13174379db561eacf59b392d67ffc7  3661  70d0b3fc98ec2a7827289588e0e4da7087d1b221:docs/strategy/mig/final/company/0081_company_reversal_dimension_guard.sql.candidate
bcace89e7da8923d03a88e48cb0760c075168e1b18436cd76779335142639431  5638  70d0b3fc98ec2a7827289588e0e4da7087d1b221:docs/strategy/mig/final/company/company-0081-reversal-dimension-guard.cjs.draft
b9fdf3f8e1fa89e1ef3e95dfdcdbec1a90bbac2dced479131348522aa15bcff5  900  70d0b3fc98ec2a7827289588e0e4da7087d1b221:docs/strategy/mig/final/company/CompanySchema.ReversalDimensionGuard.cs.candidate
2d22d09169c2a5f616fe343b2cb93d674e9c66f911e0ce2992a52cffe402061a  18835  70d0b3fc98ec2a7827289588e0e4da7087d1b221:docs/strategy/mig/final/company/patches/0081-protected-change.patch
088b633b87b2b000ee34e7b86030ef6ba7936404461dd435e674a3640a8c52ad  15086  70d0b3fc98ec2a7827289588e0e4da7087d1b221:docs/strategy/mig/final/company/0082_company_fx_rate_sources.sql.candidate
77985f6f1eb3307a727b0e50a09add4dd03715d4abbb15c6fbdffac34aa44bd3  18297  70d0b3fc98ec2a7827289588e0e4da7087d1b221:docs/strategy/mig/final/company/company-0082-fx-rate-sources.cjs.draft
afe5b8b443efcc41a535a9af0e0f1ab21266a120c5b2443dacd466064b747e06  10502  70d0b3fc98ec2a7827289588e0e4da7087d1b221:docs/strategy/mig/final/company/CompanySchema.FxRateSources.cs.candidate
47c483ac04aeb5acc4a9e007bb5c82d301c515f798b6cd9667d6b5e08a89fd08  61531  70d0b3fc98ec2a7827289588e0e4da7087d1b221:docs/strategy/mig/final/company/patches/0082-protected-change.patch
40951257a9ef56e4fda3ac5f48550558310eaa5532d889adfbc03722542bc4a6  1270  70d0b3fc98ec2a7827289588e0e4da7087d1b221:docs/strategy/mig/final/company/0086_company_audit_upload_evidence.sql.candidate
b369fa837095519859e98c72bcc3316b63887afd44390b5c4d6aa4b6fca21700  2406  70d0b3fc98ec2a7827289588e0e4da7087d1b221:docs/strategy/mig/final/company/company-0086-audit-upload-evidence.cjs.draft
e08d21f087fe04126927924a09e7504446c6d44ad582ea1fe2467f04fc0f55e2  734  70d0b3fc98ec2a7827289588e0e4da7087d1b221:docs/strategy/mig/final/company/CompanySchema.AuditUploadEvidence.cs.candidate
dfed72ec4028389683e651d43407d7aefbeb0a39ab2254bbd508b3962e5fef55  13103  70d0b3fc98ec2a7827289588e0e4da7087d1b221:docs/strategy/mig/final/company/patches/0086-protected-change.patch
f6b089430235b1535b767b2da2aa4ba906080b462a90eae6541d91bb7b0567b6  33015  70d0b3fc98ec2a7827289588e0e4da7087d1b221:docs/strategy/mig/final/company/patches/integration-pins-0077-0086.patch
4b9f1d99cc9b4a3bff5d209e1375014cddde2336e53f0d85966aea87d2ba9b68  80158  70d0b3fc98ec2a7827289588e0e4da7087d1b221:docs/strategy/mig/final/company/patches/pg-tests-0078-0086.patch
e2a9204a523fa77ba57734179ac16c2ee46f7907e2ec45d1dc816a9120490b2f  33788  70d0b3fc98ec2a7827289588e0e4da7087d1b221:docs/strategy/mig/final/company/patches/pg-tests-qr7-guard.patch
d16e1857e5cf5c53fb4d236ed8548f63704f39963acf0e56246e0ac7855980c1  17836  70d0b3fc98ec2a7827289588e0e4da7087d1b221:docs/strategy/mig/final/company/patches/pg-tests-resv-resolution-store.patch
9143f4f3d6daf0aa6b27b342b7e12da3c9209f64a19e57a5ac6ddf2c2de61d57  2494  70d0b3fc98ec2a7827289588e0e4da7087d1b221:docs/strategy/mig/final/company-tail/0077-cheque-identity-key.DRAFT-NOT-READY.md
bc007b9c8e862b680729dbb441024626d829078cb0f325ca066930c84a8caf6f  3002  70d0b3fc98ec2a7827289588e0e4da7087d1b221:docs/strategy/mig/final/company-tail/0083-cheque-represent-outgoing-states.DRAFT-NOT-READY.md
f8109cd0e15f5a1f0e7d14b9d6b142b23029ed9548eff191d0a79ef463214e82  2239  70d0b3fc98ec2a7827289588e0e4da7087d1b221:docs/strategy/mig/final/company-tail/0084-stage-persistence-m4b.DRAFT-NOT-READY.md
401d8bb557a0975c2b4f43d6ba08044a54399f62a02e2b4b5b61f636f12ea714  2022  70d0b3fc98ec2a7827289588e0e4da7087d1b221:docs/strategy/mig/final/company-tail/0085-migration-evidence-retention-m8.DRAFT-NOT-READY.md
eed5babf396e4f461540bf3ab35cd8b419efc09010ba314fcff315f01192041d  13837  70d0b3fc98ec2a7827289588e0e4da7087d1b221:docs/strategy/mig/final/company-tail/0087_company_trial_counter.sql.draft
45f03d241687932a9d47e822011add1778fb1abedad23bd9970bcbe7c075c501  18838  9089dcd493195db57c2a4c53954c3daf5b240026:docs/strategy/mig/final/company/patches/pg-tests-n4-entity-lookup.patch
b2b1c7093135e6d2ee6ea8ad4cadd7132ef2c148186b2d773a1ac932c6629bfa  234747  docs/strategy/mig/final/s6/owner-patch/s6-protected-changes.patch
8effeff3a89ae2b51bcee10983f1d1aac4d856619d1becadbd84e96d521dd9aa  35146  docs/strategy/mig/final/s6/0076_company_supplier_invoice_clearing_register.sql.candidate
10b2896cd5c603a48d059e79b5e13ab05189b5b69567c246669a248bdc4e0d8d  232710  f129dbac22423866f55cbc5209c49be35acbc384:docs/strategy/mig/final/s6/owner-patch/s6-protected-changes.patch
f5f872c331b394930b0e5f30bf39561514439ea8b5d4b6cb02d41a8d48df2a08  7895  728c342eaee0a1a8a486d7eeb250c2d215a509b2:docs/strategy/mig/final/company/0077_company_report_designer.sql.candidate
fd43e13cc20b7ce57ebcf0e27f3e2097e805c1a5f256024d55d07757cc09abf2  9325  728c342eaee0a1a8a486d7eeb250c2d215a509b2:docs/strategy/mig/final/company/company-0077-report-designer.cjs.draft
a90dcf8ec8d9f24fd8de7753701008e0677cf86f9eee32c1e1db39f097e86670  38855  728c342eaee0a1a8a486d7eeb250c2d215a509b2:docs/strategy/mig/final/company/patches/0077-protected-change.patch
ed759b0bb6652ba21577b32e22ff8ef8b8c2c473dafd9acdf8d8df53b03148db  16936  728c342eaee0a1a8a486d7eeb250c2d215a509b2:docs/strategy/mig/final/company/0078_company_stock_reservations.sql.candidate
a79d0f5e3d5d3eaf486d0c50f6310d0d36d468d09b01d75c639a0f5c51ab4555  19749  728c342eaee0a1a8a486d7eeb250c2d215a509b2:docs/strategy/mig/final/company/company-0078-stock-reservations.cjs.draft
cbea6896afd41fe2ed499f184ecbb896293f2f5ddc9a04d585ba0cbda20fad2c  69791  728c342eaee0a1a8a486d7eeb250c2d215a509b2:docs/strategy/mig/final/company/patches/0078-protected-change.patch
663a60aa551cb5a832380795f13b76bb00abbf39588f15948a17383724ef7b29  8695  728c342eaee0a1a8a486d7eeb250c2d215a509b2:docs/strategy/mig/final/company/0079_company_recurring_template.sql.candidate
ad829ec09c939e4f08a2fb8974608a6007a5cc91659d83c5c9a67f3f2a0ae366  10731  728c342eaee0a1a8a486d7eeb250c2d215a509b2:docs/strategy/mig/final/company/company-0079-recurring-template.cjs.draft
ffa7b538d5f861da072ffaf4137a63f43214da52eab84e0b5578c87554a077d5  41951  728c342eaee0a1a8a486d7eeb250c2d215a509b2:docs/strategy/mig/final/company/patches/0079-protected-change.patch
c32d9477ec577d12ce88d3973734d3b04ee1376d9f6c800554939d78e6a2b052  3570  728c342eaee0a1a8a486d7eeb250c2d215a509b2:docs/strategy/mig/final/company/0080_company_reversal_dimension_guard.sql.candidate
1ce4aab79868afd8f3fd8c41efca26c010dd659d5d314699045318012470c5b7  5429  728c342eaee0a1a8a486d7eeb250c2d215a509b2:docs/strategy/mig/final/company/company-0080-reversal-dimension-guard.cjs.draft
ceb923ca730b2d01d6f646577a46796e9a139c65192092a4fe8ab7309cb4132a  18527  728c342eaee0a1a8a486d7eeb250c2d215a509b2:docs/strategy/mig/final/company/patches/0080-protected-change.patch
0433b77bee924e85edabbeaf6b7d8ca1029786261919f2df77df0ec09ac707a8  15004  728c342eaee0a1a8a486d7eeb250c2d215a509b2:docs/strategy/mig/final/company/0081_company_fx_rate_sources.sql.candidate
25b6b6fbfaedd1aa5426d25c4419f022708e00004362e739fbfd5707579472e0  18120  728c342eaee0a1a8a486d7eeb250c2d215a509b2:docs/strategy/mig/final/company/company-0081-fx-rate-sources.cjs.draft
61d93970c0400980734c1082c4da466d81266fa9a26fcfb3d79ba3f9209aa186  61264  728c342eaee0a1a8a486d7eeb250c2d215a509b2:docs/strategy/mig/final/company/patches/0081-protected-change.patch
cbd23d499a6614d5f85c11b90ee6856151d8a948f1aa722ac2f4e5419c26e7bb  1114  728c342eaee0a1a8a486d7eeb250c2d215a509b2:docs/strategy/mig/final/company/0082_company_audit_upload_evidence.sql.candidate
3684ec64fd53f663aaae19441ad0e78206bdd48564b9fd08770b0a0d6ebeee82  2132  728c342eaee0a1a8a486d7eeb250c2d215a509b2:docs/strategy/mig/final/company/company-0082-audit-upload-evidence.cjs.draft
3d9c614ba7c4fce1355035ad296e764f075f6ba402adfeab08416216c854ab5c  12653  728c342eaee0a1a8a486d7eeb250c2d215a509b2:docs/strategy/mig/final/company/patches/0082-protected-change.patch
681e06754ee17c64ae62621a1bc7b5aebbfdddd4d82c37fde3ffdd2004e40f85  32799  728c342eaee0a1a8a486d7eeb250c2d215a509b2:docs/strategy/mig/final/company/patches/integration-pins-0077-0082.patch
aa4f3d985bfc82c7dd552feab6eb4de676834178be5ab1b8ce7e6d9c8f47800a  17836  70bbc13afb6eb09fa704df72d1c4fc4a5affdd85:docs/strategy/mig/final/company/patches/pg-tests-resv-resolution-store.patch
```

NOT VERIFIED: PostgreSQL execution of the r8 branches (pending, lead runs it); hosted CI; independent review of the three test patches.
