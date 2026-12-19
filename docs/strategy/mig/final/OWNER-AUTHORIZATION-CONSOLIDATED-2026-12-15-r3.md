# Owner authorization package, consolidated, revision 3 (2026-12-15, r3)

Prepared by Cloud on `claude/owner-package-r3` (base `origin/feature/batch-1-2-cloud` `2224d4f0b`). Documentation only; no patch, migration, protected file, r2 or verifier is edited. **r3 corrects r2, it does not replace its item descriptions:** for every item not changed below, the text of `docs/strategy/mig/OWNER-AUTHORIZATION-CONSOLIDATED-2026-12-15-r2.md` (sections 1 to 8, numbering D-659/D-660) and `docs/strategy/OWNER-UNLOCK-REGISTER-2026-12-15.md` (items OA-01 to OA-25, gated phases G-01 to G-22) stay as written. **No approval is stated here that is not in the owner-decision register; resolved questions are not re-asked** (register section 7). Every hash below was recomputed with `sha256sum` on the committed bytes of this tree on 2026-12-15.

**NO blanket authorization and NO production activation is granted or implied.** Every authorization is individual and bound to an exact SHA-256 (D-254, D-619). D-214 posting gates stay CLOSED. The D-569 licensing blocker stays. System DR TOFU, custodians and key ceremony are not activated.

## 1. What the owner must do (ordered by leverage; top 5 of the register, section 6)

| # | Owner action | Artifact (path) and sha256 | Status today |
|---|---|---|---|
| 1 | Decide the FORM of the D-214 staged activation instruction (OA-20; option A recommended). A decision, no hash. | none (register OA-20, DP-11, Q-ACC-001) | DECISION, answerable now |
| 2 | Exact-hash replies for company 0078, 0079, 0080, 0081, 0082, 0086 and R-CAT-1 (seven replies, each its own hash plus its companion patch; chain assumptions of r2 section 2) | candidates and patches listed in r2 section 2 / register OA-01 to OA-07; R-CAT-1 `docs/strategy/mig/RESERVATIONS-RESOLVE-CODE.patch.draft` `8f181d68c5d61ddc78270b16f1e1199277ebb0ab0bed886f58f95d8129f10674` | AUTHORIZABLE NOW (per register; PostgreSQL facts of these items NOT EXECUTED; the six patches were not re-tested on top of the delta-7 S6 patch, NOT VERIFIED) |
| 3 | Exact-hash reply for company 0076 S6 (OA-08): **PENDING (owner instruction 2026-12-15: keep the S6 exact-hash authorization pending until the remaining validation issues L-1 to L-4 are resolved).** Patch `docs/strategy/mig/final/s6/owner-patch/s6-protected-changes.patch` `b2b1c7093135e6d2ee6ea8ad4cadd7132ef2c148186b2d773a1ac932c6629bfa`; SQL candidate `docs/strategy/mig/final/s6/0076_company_supplier_invoice_clearing_register.sql.candidate` `8effeff3a89ae2b51bcee10983f1d1aac4d856619d1becadbd84e96d521dd9aa` | see section 2 | **Validated (local evidence, FULL SUITE PASS, 3805 tests, 0 failed) and independently reviewed at the exact hash (Opus, 0 Critical/High/Medium; record `docs/review-records/mig-s6-delta7-exact-hash-review-2026-12-15.md`).** Four Lows to know: L-1 SQL line 4 still says "has not been executed" (inside the hashed bytes; fixing it changes the hash); L-2 stale "NOT RUN" text in STATUS.md and the backend.yml comment inside the patch; L-3 case R5_57 is not written (76 of the 77 cases named in the design approval ran); L-4 the run was on f2cffabff plus the patch, evidence carries to the newest base by analysis only. Authorization is NOT requested yet; it stays pending until the four Lows are resolved or explicitly accepted by the owner. Migrations 0077+ need 0076 first. Do not authorize `10b2896c...` (VOID) |
| 4 | One-line answers OA-21 (FXQ-6: two privileged codes, in no preset; recommended yes) and OA-22 (confirm P11 inter-branch mapping) | none | DECISION, answerable now |
| 5 | One consolidated protected-change request for the system chain (OA-09 system 0049, OA-10 0052, OA-11 0053, OA-12 PC-1 `DROP CONSTRAINT` path) | register OA-09 to OA-12; hashes in section 9 below | VALIDATION PENDING / DESIGN INCOMPLETE: ask later, after the PC-1 patch, PostgreSQL run and Opus confirmations |

## 2. S6 (company 0076): corrected status
- **r2 listed the VOID patch.** `10b2896cd5c603a48d059e79b5e13ab05189b5b69567c246669a248bdc4e0d8d` (blob at `f129dbac2`) is superseded by delta-7 and is now in the `void-hashes` block below. The current patch is the file in this tree, `docs/strategy/mig/final/s6/owner-patch/s6-protected-changes.patch`, sha256 **`b2b1c7093135e6d2ee6ea8ad4cadd7132ef2c148186b2d773a1ac932c6629bfa`**. The SQL candidate sha256 is unchanged: **`8effeff3a89ae2b51bcee10983f1d1aac4d856619d1becadbd84e96d521dd9aa`**.
- **Status (updated after the Opus exact-hash review, 2026-12-15): FULL SUITE PASS (local evidence) AND independent review of the exact hash APPROVED (0 Critical/High/Medium; 4 Lows listed in the front table). Authorization is held PENDING by owner instruction until L-1 to L-4 are resolved.** Superseded earlier text follows: Evidence: the log of the clean full eight-shard run (`/tmp/claude-0/s/831320790235/scratchpad/pg-s6val5.log`, run dir `/root/hasm-cloud-validate/1797339806`, tested commit `b0764d2e4e4d03182f1397c2d98b81e109c81a70`, tree `e3534b32708be0343ab4c09b9675d71fed2c2bcc`, passed with the lead's `--trusted-ref`) prints `FULL SUITE PASS (LOCAL EVIDENCE: harness, TRX and registry produced by the tested commit; hosted CI is authoritative)`; I read that line in the log myself and did not re-run the suite or inspect the TRX. It is LOCAL EVIDENCE, not hosted CI; earlier runs (shards 1 to 5 passed, 6 to 8 subset) are superseded by it. Review state read from `docs/review-records/mig-s6-final-0076-review.md`: Opus delta-4 approved the OLD patch only; delta-6 (static, Sonnet, PostgreSQL not run) approves the byte identity of `b2b1c709` and the one-hunk test change, Critical/High/Medium 0, Low 1. No review record binds `b2b1c709` after execution and no mutant check is recorded; both are pending. When both exist (and hosted CI is green) the owner is asked for ONE exact-hash reply on this patch and candidate.
- Why it matters: 0076 is the first number of the company chain; no company migration merges before it (gap rule, register finding 6).

## 3. PostgreSQL test patches: NOT EXECUTED (not owner items)
These add PostgreSQL facts only; they change no schema and the register lists no owner action for them. None has been executed on PostgreSQL (Cloud policy: only through `cloud-validate.sh`; their classes are merge gates on the exact head, with registry lines proposed in `docs/strategy/mig/final/company/PG-REGISTRY-REQUEST-*.md`).

| Patch (path under `docs/strategy/mig/final/company/patches/`) | sha256 (recomputed) | Facts (recomputed by counting `[PostgresFact]` lines / test methods in the patch) | Status |
|---|---|---|---|
| `pg-tests-n4-entity-lookup.patch` | `45f03d241687932a9d47e822011add1778fb1abedad23bd9970bcbe7c075c501` | 11 | NOT EXECUTED |
| `pg-tests-resv-resolution-store.patch` | `d16e1857e5cf5c53fb4d236ed8548f63704f39963acf0e56246e0ac7855980c1` | 11 (the review record `resv-resolution-sqlstore-review-2026-12-15.md` also lists exactly 11 by test discovery, none executed) | NOT EXECUTED |
| `pg-tests-0078-0086.patch` | `4b9f1d99cc9b4a3bff5d209e1375014cddde2336e53f0d85966aea87d2ba9b68` | 34 in 11 classes (per `company/INDEX.md`, not recounted) | NOT EXECUTED |

## 4. integration-pins-0077-0086.patch: status from the tree
`docs/strategy/mig/final/company/patches/integration-pins-0077-0086.patch`, sha256 `f6b089430235b1535b767b2da2aa4ba906080b462a90eae6541d91bb7b0567b6`. It edits ten integration test files (pins for the new migration numbers; `company/INDEX.md` line 99; `git apply --check` verified there on a clean tree). r2 said "NOT yet prepared": that is outdated. **Review: no dedicated independent review record exists.** It was only applied as a prerequisite in the throwaway trees of the pg-tests reviews (`resv-resolution-sqlstore-review-2026-12-15.md`: applied, integration project build 0 errors) and the review records of the pg-tests patches; those record builds and test discovery, not a review of its content, and nothing was executed. Not an owner item.

## 5. Hash count reconciliation
`docs/INTEGRATION-STATUS.md` still says "60 valid + 22 void" for r2. The r2 verifier output is **65 valid and 60 void (125 entries)**: the old figure was never updated after r2 gained entries. For r3 the verifier (it accepts a path argument; the verifier is protected and was not edited) is run as `node scripts/ops/verify-owner-auth-hashes.js docs/strategy/mig/final/OWNER-AUTHORIZATION-CONSOLIDATED-2026-12-15-r3.md`; its result is stated in section 10. The default run (no argument) still covers r2 only.

## 6. Unchanged from r2 / register (pointers, not restated)
Company 0078 to 0082, 0086 and R-CAT-1 hashes, system 0049/0052/0053 and PC-1, stubs, protected CI patches PC-5 to PC-9 and AA-1 (already authorized): see r2 section 2, 3, 5, 6 and register section 2; their hashes are repeated in the machine-checkable block below. Already resolved, do NOT re-ask: register section 7. Chain patch re-basing on the delta-7 anchor: NOT VERIFIED.

## 9. Machine-checkable hash blocks (r2 blocks with the S6 patch replaced by the delta-7 file and the four test and pin patches added)

Format per line: `sha256  bytes  location`.

```hashes
360950f4fb4cb5a78673f38913a0a750342abb2589af057745f1800032718475  8030  docs/strategy/mig/final/company/0078_company_report_designer.sql.candidate
707b34c94579f4f16d62ff99bbe03e9b92e1ed4d150e3e48df581f8b57ca66aa  5555  docs/strategy/mig/final/company/CompanySchema.ReportDesigner.cs.candidate
5bf18fdc60780c9e22d12bf6c82e824efce54b914de99e9899779114acb71757  9555  docs/strategy/mig/final/company/company-0078-report-designer.cjs.draft
af5a15cf906d5be153ab82157ea87b3a95e605becc5774110e949e843c4e496d  6158  docs/strategy/mig/DEFAULTS-RECONCILIATION-2026-12-15.md
6da9ddd1eac1458ab1c613ecba442ef388fd7118db702c8637e0b29bcd971c97  39224  docs/strategy/mig/final/company/patches/0078-protected-change.patch
1538d7a3368ffeb1efedb97d47ad947eb4074494544c7517c2518d710dabd282  8827  docs/strategy/mig/final/company/0080_company_recurring_template.sql.candidate
4afa644b2a728d756456bdba9bbf5dec112e884999a464953e5b363c94224e5e  6213  docs/strategy/mig/final/company/CompanySchema.RecurringTemplate.cs.candidate
7a5012fa209234f1a23c59794c600e52cac6ffa5df0bd8b6d47a9177d214fb4e  10958  docs/strategy/mig/final/company/company-0080-recurring-template.cjs.draft
c7e6417c58b1481c05f81837358617e83021a4d124f8893102d6ab32b6107b75  42318  docs/strategy/mig/final/company/patches/0080-protected-change.patch
1841fa1a68f2db55b2bae1b2f49981dd7b13174379db561eacf59b392d67ffc7  3661  docs/strategy/mig/final/company/0081_company_reversal_dimension_guard.sql.candidate
b9fdf3f8e1fa89e1ef3e95dfdcdbec1a90bbac2dced479131348522aa15bcff5  900  docs/strategy/mig/final/company/CompanySchema.ReversalDimensionGuard.cs.candidate
bcace89e7da8923d03a88e48cb0760c075168e1b18436cd76779335142639431  5638  docs/strategy/mig/final/company/company-0081-reversal-dimension-guard.cjs.draft
2d22d09169c2a5f616fe343b2cb93d674e9c66f911e0ce2992a52cffe402061a  18835  docs/strategy/mig/final/company/patches/0081-protected-change.patch
088b633b87b2b000ee34e7b86030ef6ba7936404461dd435e674a3640a8c52ad  15086  docs/strategy/mig/final/company/0082_company_fx_rate_sources.sql.candidate
afe5b8b443efcc41a535a9af0e0f1ab21266a120c5b2443dacd466064b747e06  10502  docs/strategy/mig/final/company/CompanySchema.FxRateSources.cs.candidate
77985f6f1eb3307a727b0e50a09add4dd03715d4abbb15c6fbdffac34aa44bd3  18297  docs/strategy/mig/final/company/company-0082-fx-rate-sources.cjs.draft
0903f46e43dfeb5806eb740a30ae2c008ad05bb147d96e9aaae511e21c2c65a8  2540  docs/strategy/mig/FXQ-6-RESOLUTION-2026-12-15.md
47c483ac04aeb5acc4a9e007bb5c82d301c515f798b6cd9667d6b5e08a89fd08  61531  docs/strategy/mig/final/company/patches/0082-protected-change.patch
310f76f57592f568061b0b43d1f77954b4030b4018bf26d45c788ecfd46b4d08  17235  docs/strategy/mig/final/company/0079_company_stock_reservations.sql.candidate
21651b8f4d5776e9c89f3afc4f7dc7007bd5724bb669a727a6c2820b67e554b0  10292  docs/strategy/mig/final/company/CompanySchema.StockReservation.cs.candidate
f4d1f9a6187471f6edc61b5e437474743f11b954aca8cc17bfdcb0fa01ccac66  20143  docs/strategy/mig/final/company/company-0079-stock-reservations.cjs.draft
82a6130000860147bbe04e9a4934489b8f8b26aba1f299fa02b958e2db4d03e6  70492  docs/strategy/mig/final/company/patches/0079-protected-change.patch
40951257a9ef56e4fda3ac5f48550558310eaa5532d889adfbc03722542bc4a6  1270  docs/strategy/mig/final/company/0086_company_audit_upload_evidence.sql.candidate
e08d21f087fe04126927924a09e7504446c6d44ad582ea1fe2467f04fc0f55e2  734  docs/strategy/mig/final/company/CompanySchema.AuditUploadEvidence.cs.candidate
b369fa837095519859e98c72bcc3316b63887afd44390b5c4d6aa4b6fca21700  2406  docs/strategy/mig/final/company/company-0086-audit-upload-evidence.cjs.draft
dfed72ec4028389683e651d43407d7aefbeb0a39ab2254bbd508b3962e5fef55  13103  docs/strategy/mig/final/company/patches/0086-protected-change.patch
8f181d68c5d61ddc78270b16f1e1199277ebb0ab0bed886f58f95d8129f10674  14200  docs/strategy/mig/RESERVATIONS-RESOLVE-CODE.patch.draft
8effeff3a89ae2b51bcee10983f1d1aac4d856619d1becadbd84e96d521dd9aa  35146  docs/strategy/mig/final/s6/0076_company_supplier_invoice_clearing_register.sql.candidate
e640fd99d5b2225073526075c086a4632deba83a6bb58cde28e2523ccd267713  7178  docs/strategy/mig/final/s6/CompanySchema.SupplierInvoiceClearing.cs.candidate
9bd15127e7003c1b81f4d5c834d0b561bf72e95dc86b850578f8737370822612  52753  docs/strategy/mig/final/s6/company-0076-supplier-invoice-clearing-register.cjs.draft
1f98f2cd27eac0067335f4de08830452d52a333b0f985a5665922c4fccd08be3  6878  docs/strategy/mig/final/s6/verify-candidate-equivalence.cjs
d9fe5a736cb211ee9beb8e4bb21b9309d44c310aef02a70167f9885d1e5b1811  15273  docs/strategy/mig/final/s6/SupplierInvoiceClearingRegisterTests.cs.draft
605d22cb501d95e6c6b6a5b4f7bde6b8e33e437813d02a63d8d60406509de87f  68186  f129dbac22423866f55cbc5209c49be35acbc384:docs/strategy/mig/final/s6/SupplierInvoiceClearingRegisterCasesTests.cs.draft
e40a7ccb72f12572e35c46ad0c0d077dfb68ccb1dd753b8d4dc985d953688c0a  11470  docs/strategy/mig/final/s6/SupplierInvoiceClearingSchemaDerivationTests.cs.draft
eed5babf396e4f461540bf3ab35cd8b419efc09010ba314fcff315f01192041d  13837  docs/strategy/mig/final/company-tail/0087_company_trial_counter.sql.draft
0b288b1ebbe1ea33a98082f72be0e6d348c2231714c88c947cbb73a491316a43  2108  docs/strategy/mig/final/system/0049_migration_analyst_preset.sql.candidate
eb3c92d01aea14aea05ad7abc8ecc7423779cca5368b4309698f6ffb539e1ba2  5441  docs/strategy/mig/final/system/system-0049-migration-analyst-preset.cjs.draft
8ec77fc009ea5233bc883440a2abba8dd15e907e3905e0526e7832673993cfb3  5450  docs/strategy/mig/final/system/0049-protected-changes.patch.draft
f838a00d51d99c3b8a82db281ddb89423ab96e6e67bcb0a279098c4c21122659  6667  docs/strategy/mig/final/system/0052_dr_persistent_stores.sql.candidate
1d6d1209657a288cd5eb5782a9154d6d2145100f24c1e806b57099bbe9d5017e  9645  docs/strategy/mig/final/system/system-0052-dr-persistent-stores.cjs.draft
7d907d1b197749b347f6c3f538d597257fd1d0655bd06cab426dcc6d85290b77  958  docs/strategy/mig/final/system/0052-protected-changes.patch.draft
e9e289fdf34823eb3288eb2944da8a97500dd203ded496bd1317a6cd58e659ff  1322  docs/strategy/mig/final/system/0053_session_revoke_reason.sql.candidate
8309b6e142ecdb0ab7ca6b63eaea21217df80deb4fd8fbd99acf4fe8416b8dc4  4333  docs/strategy/mig/final/system/system-0053-session-revoke-reason.cjs.draft
b1bda7d47806400251d0a172d1e65dc38518d5bd7309912e13042fb6094b28c2  3675  docs/strategy/mig/final/system/0053-protected-changes.md
ab1486fb37dc76e2e8a4d883bc1dc2d6641ce724475536d5b15d14394dc8d80a  3981  docs/strategy/mig/final/system/PROTECTED-CHANGE-REQUEST-DROP-CONSTRAINT.md
5975018019b3470bc9f5e64791848d3f34bc147cbf05d0cd87af72e8563ab166  8049  docs/strategy/mig/final/system/0055_licence_state.sql.draft
8cd27d596ed97c7a788c614f4352ea337640896624a7904c6d5477be9eba254b  3157  ce74179d321003393cf61600748274a7e288a4cf:docs/review-records/local-v2-pg-registry-request.md
9143f4f3d6daf0aa6b27b342b7e12da3c9209f64a19e57a5ac6ddf2c2de61d57  2494  docs/strategy/mig/final/company-tail/0077-cheque-identity-key.DRAFT-NOT-READY.md
bc007b9c8e862b680729dbb441024626d829078cb0f325ca066930c84a8caf6f  3002  docs/strategy/mig/final/company-tail/0083-cheque-represent-outgoing-states.DRAFT-NOT-READY.md
f8109cd0e15f5a1f0e7d14b9d6b142b23029ed9548eff191d0a79ef463214e82  2239  docs/strategy/mig/final/company-tail/0084-stage-persistence-m4b.DRAFT-NOT-READY.md
401d8bb557a0975c2b4f43d6ba08044a54399f62a02e2b4b5b61f636f12ea714  2022  docs/strategy/mig/final/company-tail/0085-migration-evidence-retention-m8.DRAFT-NOT-READY.md
e8989576f699a2dc169a37edd806a0fae57fe38b78ad90acb486adb9d3ed2b66  876  docs/strategy/mig/final/company-tail/runtime-insert-grant.CATALOG-CHANGE-NOT-A-MIGRATION.md
ff16c36b45382783f5a8e12571f02325f2def27f3e436d525ff72846161ff5eb  3167  docs/strategy/mig/final/system/0050-operational-presets.DRAFT-NOT-READY.md
2fcc1d9ab9157d1932190efde962390c4d4e809ff2e803926238d221f58b41e2  2442  docs/strategy/mig/final/system/0051-migration-permission-seed.DRAFT-NOT-READY.md
25a98f54837d6e3391cf8af611e0975cfc925218392c7a3e02d2d10c97b0cd51  3040  docs/strategy/mig/final/system/0054-backup-cutover-persistence.DRAFT-NOT-READY.md
0f559479ea254b238779d104332c9d4a0cf9a5cec73a45e08583d3d732747380  1573  docs/strategy/mig/design-inputs/INDEX.md
cc76eec65bd9d5d41ba3dd1dcc00fdeefa4ef3d6ba2a95cd1b30847c3d2b9c50  54598  b177437b1749198652443d936b96619a2923cee8:docs/protected-diffs/sa04-pin-actions-to-sha.patch
14d3370c2ead011f6d763d4bf751719df01e7da8d9cf2765c9b64ac35623fff7  1860  b177437b1749198652443d936b96619a2923cee8:docs/protected-diffs/sa05-rust-audit-and-dependabot.patch
a90544f034dd9c137a3b01f5944944774d990962f91d6af48a7f9221667bb49e  6853  b177437b1749198652443d936b96619a2923cee8:docs/protected-diffs/c4-licensing-workflow.patch
ca60a437c62784283322a52f8d969fab4b127906a332869a66a52fefe3a10e12  2461  docs/protected-diffs/licensing-tests-ci-step2-required-check.patch
32769cc06d6fc6931c90f337ab55aa404c7e30692cdef7d9cc75368d4ddbffd9  11891  b177437b1749198652443d936b96619a2923cee8:docs/protected-diffs/c5-v14-migration-guard.patch
447fdcb728fc81476d6ec76b8280618eff85fc58c93fc55a8cf2bcdd80700694  3240  docs/owner-requests/PRE-ASSIGNMENT-AUDIT-PROTECTED-CHANGES.patch
861463f4953688e5358b5e5db265bd9f2cee72627ddfeeaaab88780e58472abf  45598  docs/drafts/company-supplier-invoice-clearing-register-rev6.sql.draft
fb900110a3b8d13368cc4007a365467e92c0a0e636bbb50bdaee88d50d1ee86e  18775  2521a5fe993d312582eb799fc2437beb24e0773a:docs/owner-requests/PLAN-EXECUTION-INSTALLER-EXEMPTION-PROTECTED-CHANGES.patch
b2b1c7093135e6d2ee6ea8ad4cadd7132ef2c148186b2d773a1ac932c6629bfa  234747  docs/strategy/mig/final/s6/owner-patch/s6-protected-changes.patch
882e8704a17a6a34332d06459e4feed21c55107bd8282f66cb477f7408ef8c90  19549  docs/strategy/mig/final/company/patches/pg-tests-n4-entity-lookup.patch
d16e1857e5cf5c53fb4d236ed8548f63704f39963acf0e56246e0ac7855980c1  17836  docs/strategy/mig/final/company/patches/pg-tests-resv-resolution-store.patch
4b9f1d99cc9b4a3bff5d209e1375014cddde2336e53f0d85966aea87d2ba9b68  80158  docs/strategy/mig/final/company/patches/pg-tests-0078-0086.patch
f6b089430235b1535b767b2da2aa4ba906080b462a90eae6541d91bb7b0567b6  33015  docs/strategy/mig/final/company/patches/integration-pins-0077-0086.patch
```

VOID entries (same format; the first line is the S6 patch of r2, superseded by delta-7):

```void-hashes
45f03d241687932a9d47e822011add1778fb1abedad23bd9970bcbe7c075c501  18838  9089dcd493195db57c2a4c53954c3daf5b240026:docs/strategy/mig/final/company/patches/pg-tests-n4-entity-lookup.patch
1fe63fb446e650dd5be3250e316add2ea365b27b29033a0eba087b1d9d95fec4  13781  230acf527864fb792ab9c2bea0cd642f27b9bc0f:docs/strategy/mig/final/company-tail/0088_company_trial_counter.sql.draft
ab3a80d248a865e47a962dc274bc284f93d70edbee80e530654073ec64ad0b4e  1256  17f7a1a614353ee1bd5f1d89ef987114ea2a738a:docs/strategy/mig/final/company/0087_company_audit_upload_evidence.sql.candidate
6d13377a0a674f4ecab4666ab3fc91050309920ac12452c97a527f96bff4318f  6317  17f7a1a614353ee1bd5f1d89ef987114ea2a738a:docs/strategy/mig/final/company/patches/0087-protected-change.patch
bd013e2a77d3b04be38bedea516942ccfcd61496e2ce1c68518c569d8aa58e83  1111  docs/strategy/mig/drafts/0089_company_audit_upload_evidence.sql.draft
0417e8097bcea25524f9735de5aa3cdb4d6cd4adeaba65e575b6ae8da218cb5b  13603  docs/drafts/0076_company_trial_counter.sql.draft
4f6aa31c549947d09041a06d661bc25b062302341665ff3a054c8324d874f221  7858  docs/drafts/0049_system_licence_state.sql.draft
e8705d29a6fab6e5fe1c4274b011ecc13f38e80ec2b952dfb5dd403f82756f04  4586  docs/strategy/mig/drafts/0055_system_dr_stores.sql.draft
f837e481902522934c743e4cd7058ddd50cf8093298b9a27ed7a98d9c826802d  5358  docs/strategy/mig/drafts/0055_system_dr_stores.REVISED-PROPOSAL.md
d438ba0097d7d694d546c46530e5334844ac9274f903ed8474c4f0b9e5400b4a  2098  docs/strategy/mig/drafts/0049_system_migration_analysis_access.sql.draft
f959e3762db9f5c014c8c4163a514677181a8ad21316e010a55ed06ddeb801c7  5380  docs/strategy/mig/drafts/system-0049-migration-analysis-access.cjs.draft
cae71c5ad7e73c52156c604d375c83382af1fd61646d566391c025627389756e  3583  docs/strategy/mig/drafts/0081_company_reversal_dimension_guard.sql.draft
9c74669f360f771e2f29626d1cd2d8edf0540f7203370b8a3912cf118b4077e3  9310  docs/strategy/mig/drafts/company-0078-report-designer.cjs.draft
4a72a822af3b036d80c61dce72d2a36b7093036bfec1a2d14dc854b75e058216  10002  docs/strategy/mig/drafts/0078_company_report_designer.LOGICAL-TEMPLATE.sql.draft
ef9936b46d77449291f8d7019fc504a9cdd8d3ee91fc7bcd26eb2a0249a3257a  9429  docs/strategy/mig/drafts/company-0079-stock-reservations.cjs.draft
18ced651beb26b917b9df99ae0c45cc7aafbdf9d752a5428c78dac753b5ce994  10172  docs/strategy/mig/drafts/0079_company_stock_reservations.LOGICAL-TEMPLATE.sql.draft
bd03e6f9cc41a61289344b883a78b4a76bcd5644269e4c52831a6dd83ec1ed8e  10782  docs/strategy/mig/drafts/company-0080-recurring-template.cjs.draft
f4e214205f9c01ca87fa24de535732ca58090424882742f4ee0e2aaf7f3d1ae8  11155  docs/strategy/mig/drafts/0080_company_recurring_template.LOGICAL-TEMPLATE.sql.draft
25eb104575bff2ede754b2cff4dee9c35189c08b7df6374d8b135f713f487b89  14666  docs/strategy/mig/drafts/company-0082-fx-rate-sources.cjs.draft
3f3f306cde5b4c84deca54df5ad64e40c1df979abbf401e359a17af20b0b765c  16142  docs/strategy/mig/drafts/0082_company_fx_rate_sources.LOGICAL-TEMPLATE.sql.draft
b0d3e4756a226a0459c8c705d0dd3970eb650ed609735558c2cda6303d2dcf3a  155038  689e6f79d72d47fe7b08c1b56618904738ecbbe3:docs/strategy/mig/final/s6/owner-patch/s6-protected-changes.patch
b724acdc14673324d1337103ab49bc8406a1566922ed2f1d0b1f0a4311a2fdbc  2373  ce1803bc0e33382f2b3bdc5ce1b024e01462b1bd:docs/strategy/mig/final/system/0049-protected-changes.patch.draft
7930ec6b4ea8fae39608b622b83439ec0c2d52c81ec9cfd0b43759807db995e1  9635  ce1803bc0e33382f2b3bdc5ce1b024e01462b1bd:docs/strategy/mig/final/system/system-0052-dr-persistent-stores.cjs.draft
af711ca99a4804f5ecd64a28b41e7bed46a207358dff0252ddae648937a126aa  230183  7bdd4f57cce4c484402b0f2e1c9fc0efb6711697:docs/strategy/mig/final/s6/owner-patch/s6-protected-changes.patch
973601ea41ae2363d243b38ebe440e9f81bcb08a8a6743c9c84a8379f047f30c  230271  13c09cf62fe64e19e8d73f76c50e65532f74a586:docs/strategy/mig/final/s6/owner-patch/s6-protected-changes.patch
dd8193e32d5f63bfef2507b7550e3f5633d94484b9d2f7f8348e8dd744f740f8  232330  6cb83ea6858576bdbe1e86d2b11ee9c380341884:docs/strategy/mig/final/s6/owner-patch/s6-protected-changes.patch
882fd9e93936d4006e8d3e86b390438e9b93c78ade9852240f9da5770dd1c8e6  13148  60eed098e64eb76527a28d6e7797261efef4a140:docs/strategy/mig/RESERVATIONS-RESOLVE-CODE.patch.draft
fd0d5a369d2d23ea43b9924018e440c5e7e546a60723ee2fdb5b826507364588  7691  74923174ab38252905b752b362ed325c00e03168:docs/strategy/mig/final/company/0078_company_report_designer.sql.candidate
9a161429210f0c0cfecfab1dccb6abb707ff5663704a3bbb775e8b35893678d4  9216  74923174ab38252905b752b362ed325c00e03168:docs/strategy/mig/final/company/company-0078-report-designer.cjs.draft
0ffe56b631737cd44e3206674d4f6f2c4437861b490dba5e12fd30bdfd46b124  24641  74923174ab38252905b752b362ed325c00e03168:docs/strategy/mig/final/company/patches/0078-protected-change.patch
e0f687397a8ff2eec58890e57098003631be67d31a9993ea96b053f734a227d5  7700  74923174ab38252905b752b362ed325c00e03168:docs/strategy/mig/final/company/0079_company_stock_reservations.sql.candidate
31bf323f4ba7474960ebd4b60326c1243220168c7b7834ea246fc8817802939a  9499  74923174ab38252905b752b362ed325c00e03168:docs/strategy/mig/final/company/company-0079-stock-reservations.cjs.draft
b42e4c718c0fb2d91f3a58cde5ab477e780377f05721bedc8b2fee3e3f2a4d14  23572  74923174ab38252905b752b362ed325c00e03168:docs/strategy/mig/final/company/patches/0079-protected-change.patch
3abab5b8fd2b53cce7533bbdbdd6c8d1765f4baea8968ba801b9a03d094815d6  17124  8c8c4a0e147ecc36b27a3a9cfab1d6b202f79f78:docs/strategy/mig/final/company/0079_company_stock_reservations.sql.candidate
4db90ee9435c4f2d849ba298b513a39c6fee3d85a6e69c2533b5c69faf4e8494  49865  8c8c4a0e147ecc36b27a3a9cfab1d6b202f79f78:docs/strategy/mig/final/company/patches/0079-protected-change.patch
7e10e3c3f368602ab73211d064a272b5a1d6b69bd45c0ce18cce75a4217ebc90  8557  74923174ab38252905b752b362ed325c00e03168:docs/strategy/mig/final/company/0080_company_recurring_template.sql.candidate
67ceb507cb7b79569f74a0f196ece59f72aff2a85bac46427f931abe0782421d  10688  74923174ab38252905b752b362ed325c00e03168:docs/strategy/mig/final/company/company-0080-recurring-template.cjs.draft
ff1e0e8083560361571c98d8b5a078476202458e3fc3f4702cc580b23d743a0e  27683  74923174ab38252905b752b362ed325c00e03168:docs/strategy/mig/final/company/patches/0080-protected-change.patch
15ec3faf409bf0140b11b608e3789aa697528fd29fdb7d098fd8da91b528eebf  230183  c42185c2398f2e877edd2ce485c56c84c569de4e:docs/strategy/mig/final/s6/owner-patch/s6-protected-changes.patch
d9b892471a86598ba045f562cfecfc932e0149bbcc12c942e8de15d54c4481e4  5407  7833d1b8e338d3946fe8779684fe3d1f99d78250:docs/strategy/mig/final/system/0049-protected-changes.patch.draft
9ecdd6b874ca47f144ac79fbc35098fbc83910b097c577984fd3ecfcf847f82f  5448  7833d1b8e338d3946fe8779684fe3d1f99d78250:docs/strategy/mig/final/system/system-0049-migration-analyst-preset.cjs.draft
49e2f403038a8fc7afb46fa163c44b4bbb24a5ffb79f3c0d3181a0dfea91ef42  9652  7833d1b8e338d3946fe8779684fe3d1f99d78250:docs/strategy/mig/final/system/system-0052-dr-persistent-stores.cjs.draft
ba641e9dae9f0c5491c77c66421a0df7159c4ea248e5666c171caea8c536f31e  4340  7833d1b8e338d3946fe8779684fe3d1f99d78250:docs/strategy/mig/final/system/system-0053-session-revoke-reason.cjs.draft
7e20d31390f0b8235664251c89f453d453903a004ab4f1972a091883dde1f56f  3689  7833d1b8e338d3946fe8779684fe3d1f99d78250:docs/strategy/mig/final/system/0053-protected-changes.md
822f38d6ca41292029aa9e8f175630a05867eb523f5a4259b1f67875568c98c9  39369  2c958a5e117cffe65021690f665728166dbabee0:docs/strategy/mig/final/company/patches/0078-protected-change.patch
bc04128a4209aa9dbc62de25fb87d9ab413ff7f8c3187b06fac8867a9a4b8248  25319  e11a1cc98ac41145f34e9f275ccd4ec5a1009e79:docs/strategy/mig/final/company/patches/0078-protected-change.patch
43d52ebc83141a9a25cec83d5c301363755b47b47228be8dea0146948978bd4e  71527  2c958a5e117cffe65021690f665728166dbabee0:docs/strategy/mig/final/company/patches/0079-protected-change.patch
2bcc7762021777147219ec1041b833dd3c98272f1a63a9937e9d4d8a537df31c  55834  a360517d6c3841a0607d168bb5ef05308a5a57ab:docs/strategy/mig/final/company/patches/0079-protected-change.patch
fa5aa29724eb62814895e8b1b5540dc510fc597c15362eb172db466f08de4092  47832  1d560a29f4660a3b36fe87a82fa7db4ee757d33a:docs/strategy/mig/final/company/patches/0079-protected-change.patch
18ec416378cb8a3b37e38a901b3209ee63178c9b479ce6f7d74d42e49c042521  39942  6e0c915aba5c61f1c27fdb0387a30d05689a7925:docs/strategy/mig/final/company/patches/0079-protected-change.patch
cd5bf4749d894948f691c120a7608833e63a09b87cfcd048dada6709036c4362  23252  cee2b7f2d8afb911eafd18f2f37716dbda2a170c:docs/strategy/mig/final/company/patches/0079-protected-change.patch
9e85cf5a8ae8a30f33a3d840746670aac1887f52da97c444c6c4b509946c5afd  28223  2c958a5e117cffe65021690f665728166dbabee0:docs/strategy/mig/final/company/patches/0080-protected-change.patch
ec1ec2e77e9d1dbe45e865cd880fbee25c8d21a3934da31ad3808f2e897f6215  28223  e11a1cc98ac41145f34e9f275ccd4ec5a1009e79:docs/strategy/mig/final/company/patches/0080-protected-change.patch
98c2b04c3829a13e53bae6d2e90f36231684df3d2f7d6300e28857db63927607  12253  2c958a5e117cffe65021690f665728166dbabee0:docs/strategy/mig/final/company/patches/0081-protected-change.patch
a3db92d4f2895cc87e786caf6306445780f896001d3ad2c755d903f203274e89  12253  cee2b7f2d8afb911eafd18f2f37716dbda2a170c:docs/strategy/mig/final/company/patches/0081-protected-change.patch
a55d5f8b4bef8388751d3232feafd4c9b83aa9fabb0f6ae0740d309bdeecbb62  46344  2c958a5e117cffe65021690f665728166dbabee0:docs/strategy/mig/final/company/patches/0082-protected-change.patch
f765fb8e11126ee7b14ca362f1787280302fc77f131fb55bc76343319f902d9d  46344  74923174ab38252905b752b362ed325c00e03168:docs/strategy/mig/final/company/patches/0082-protected-change.patch
2a64149462a478bcf77e9b884b9894436570696048a3ba912eac5858b959bf7e  45648  eee51c35f468f47574aafda313bbefe3bcb7112b:docs/strategy/mig/final/company/patches/0082-protected-change.patch
c3e8f26ca6f800becdf16976e38ab7a9e0d6827e659b2910a2737e4f5e0d33f9  37899  cee2b7f2d8afb911eafd18f2f37716dbda2a170c:docs/strategy/mig/final/company/patches/0082-protected-change.patch
3380338083719db04112cefabf62ee0e2b71a7852e54ceb3ae6ad4ad14b1acb9  6378  2c958a5e117cffe65021690f665728166dbabee0:docs/strategy/mig/final/company/patches/0086-protected-change.patch
c047601e9e5733c6f50a8e10aee8ce70795bf1c4c2948753435334053a94519c  6378  6d11c8f9ca33232282678dff77b2ef104d8a2ede:docs/strategy/mig/final/company/patches/0086-protected-change.patch
10b2896cd5c603a48d059e79b5e13ab05189b5b69567c246669a248bdc4e0d8d  232710  f129dbac22423866f55cbc5209c49be35acbc384:docs/strategy/mig/final/s6/owner-patch/s6-protected-changes.patch
```

## 10. Verification and limits
- `node scripts/ops/verify-owner-auth-hashes.js docs/strategy/mig/final/OWNER-AUTHORIZATION-CONSOLIDATED-2026-12-15-r3.md` printed `OK: 69 valid entries and 61 void entries match (130 total)` (r2: 65 and 60; r3 adds the delta-7 patch and four test/pin patches, and moves the r2 S6 patch to void). The verifier's default target is r2 only; r3 is covered only when passed as the path argument. The verifier was not edited (`tools/verify/**` is protected).
- NOT VERIFIED: independent review and mutant check bound to S6 `b2b1c709` after execution; hosted CI for it; re-basing of the six company patches on the delta-7 anchor; execution of any of the four patches of sections 3 and 4; the TRX content of the S6 local run (only the final log line was read). Whether PC-9 was authorized and the S3e zero-amount status are not determinable from the repository (register section 8).
