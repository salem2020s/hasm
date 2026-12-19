# Consolidated owner authorization package (2026-12-18)

Prepared by Claude Local (Agent 1) under the owner directive of 2026-12-18 ("Comprehensive Windows Preview, Integration Completion and Final Repository Consolidation", section 7). One package; nothing in it is in effect until the owner authorizes the exact item. Items already decided are not re-asked (D-677, D-678, D-679, Package 3b). D-214, D-569 and the protected-file rules stay in force.

## Summary of what the owner is asked to decide

| # | Item | Recommended decision | Blocks |
|---|---|---|---|
| A | TAIL-1 migrations (company 0083, 0084, 0085; system 0049) with the MigrationGuard hardening, at candidate `local/preview18-candidate` @ `cd7c48590a6da6521e44c0277cdec2db734df098`, exact hashes below | AUTHORIZE integration into `feature/batch-1-2-cloud` and inclusion in Windows Preview 18 | Migration-analysis screens, migration stage and evidence, cheque re-presentation (stays off by default) |
| B | The operational role matrix `docs/strategy/c0/OPERATIONAL-PRESET-MATRIX-2026-12-18.md` (32 presets, 74 of the 79 no-preset permissions; 5 stay in no preset until their independent approval or FX catalogue codes exist) as the BASIS for one preset migration | APPROVE the matrix; the preset migration, generator and grant path are then drafted by Cloud (CLAUDE.md: Local never authors migrations) and come back as exact hashes | Every module whose permissions no role holds today (sales, purchasing, cash documents, cheques, reconciliation, stock tracking, recurring, print, report designer, FX, data migration) |
| C | Draft-edit classifications that the matrix depends on (protected file `PrivilegedAccess.cs`) | Classify editing an UNAPPROVED DRAFT as ORDINARY, together, for `company.cashvouchers.update`, `company.cashtransfers.update`, `company.sales.update` and `company.purchasing.update` (all four are privileged today only because the draft edit is unclassified and D-096 fails closed; `PHASE-3.14.md` lists it as undecided, so this is not a re-ask). Safe: update acts on drafts only (no more power than the ordinary create and cancel), the approver can be neither creator, last editor nor submitter, and posting stays behind D-214. Alternative: keep all four privileged (cashier, sales and purchasing clerks then need MFA) | Clerk roles without MFA |
| D | D-214 activation gates (sales role-0 registration, purchase documents with effects, cash voucher/transfer posting, cheque writes) | NO DECISION REQUESTED: state information only; D-214 already governs, each gate opens only with its own independent accounting and security review record | Posting from commercial and cash documents |
| E | PG-PARSE-CHECK (review P18-T1 L2): the owner runs `docs/evidence/migguard-harden/PG-PARSE-CHECK.md` once on a disposable cluster on the owner machine | RUN it and record the result; not a blocker for A (the new migrations use no escaped literals) | Closing the last NOT VERIFIED item of the guard hardening |
| F | Q-C13 vite lockfile bump (GHSA-p4f5-76q4-ffq7; only `src/frontend/package-lock.json`, branch `claude/vite-lockfile-bump`) | AUTHORIZE the Cloud PR when its validation is recorded | Every PR to `main` (not Preview 18) |
| G | Main consolidation M1 (PR 827, `feature/batch-1-2-cloud` -> `main`) carries the two owner-approved startup patches to `CLAUDE.md` and `docs/SESSION-ROTATION.md` (register `OWNER-2026-12-15-STARTUP-PATCHES-APPLIED`; patch hashes `0583818345620e723e38e32e99c86be89503eb44aecadcf4881c93e057e39130` and `2270c325393402f1679134069102ddba0f18173cb147b97b6b545b04dfc80f15`). CLAUDE.md forbids self-merging a PR that changes these files without an explicit owner instruction | INSTRUCT: "merge PR 827 including the startup patches to CLAUDE.md and docs/SESSION-ROTATION.md" (after its independent full-diff review and green exact-head checks) | PR 827 |
| H | PR 827 `ci-guard`: the Windows installer tests (Q-L20/22/30) use `WindowsOnlyFactAttribute` (`tests/unit/Hasm.Infrastructure.Tests/Installer/Windows/FakeWinFs.cs`), which sets `Skip` on non-Windows hosts; 9 tests carry it. The guard refuses any newly added skip without the owner's `ci-change-approved` flag. Options: (1) RECOMMENDED: the owner applies the `ci-change-approved` label to PR 827 for exactly this conditional skip (the tests need real Windows handle, junction and service semantics and are run in the Windows target validation, `docs/PRE-MERGE-TARGET-VALIDATION.md`); (2) move the 9 tests to a Windows-only test project that Linux CI does not build (no skip marker, but also no Linux report that they exist) | DECIDE (1) or (2) | PR 827 |

## A. TAIL-1 (exact artifact authorization)

- Candidate: `local/preview18-candidate` @ `cd7c48590a6da6521e44c0277cdec2db734df098` = integration `9dd981ce` + `claude/mig-guard-harden` @ `dcc05fa2c162eb7b785e218fffa53219bdc0ce00` (the reviewed hardening head); earlier authorization request `docs/strategy/mig/final/tail1/OWNER-AUTHORIZATION-TAIL1-2026-12-15.md`.
- Only conflict: the PostgreSQL expected-count registry in `backend.yml`, resolved raise-only (705 classes / 4127 tests + 18 + 14 + 24 = 708 / 4183; DP-02 bookkeeping).
- Numbering: final numbers are company 0083 stage persistence, 0084 evidence retention, 0085 cheque forward fix B, system 0049 Migration Analyst. This SUPERSEDES the provisional numbers of D-668 (review L1; a DECISIONS entry records the supersession once the owner answers); the 0049 header text "NOT authorized" is part of the hashed bytes and stays (as with 0046).
- Safety (independent Opus review P18-T1, `docs/review-records/p18-t1-tail-candidate-local-review-2026-12-18.md`, approve, 0 Critical/High/Medium): additive only apart from three allow-listed function replacements; no DROP, GRANT or seed rows; least-privilege runtime grants; nothing posts (D-214) or touches licensing (D-569); Migration Analyst granted to nobody; Company Administrator not widened.
- Evidence on this exact head (LOCAL EVIDENCE): all `tools/schema/*.cjs --check` pass; Release build 0 errors; unit 8854 passed, 0 failed, 9 skipped; PostgreSQL (`scripts/test-pg/local-pg-test.sh`, isolated 5433) 60 affected classes 409/410 passed, the 1 failure (`CompanyAdminToolRoleTests`) passed on rerun on this head and on integration (flake, L3); the reviewer's own rerun 107/107 on 10 classes. NOT run: full 4183-test suite (runs on the final Preview 18 commit), hosted CI (deferred), PG-PARSE-CHECK (item E).

Exact files (sha256 at `cd7c4859`):

| File | sha256 |
|---|---|
| `.github/workflows/backend.yml` | `e720da24bc29d5938419a69c85190873dd8effa3818d9e3ea8e85cfc68f57346` |
| `src/backend/Hasm.Infrastructure/SystemDatabase/Migrations/0049_migration_analyst_preset.sql` | `0b288b1ebbe1ea33a98082f72be0e6d348c2231714c88c947cbb73a491316a43` |
| `src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/0083_company_migration_stage.sql` | `6d4fd67f7d061e548fbc7b842b15c5d7b869a37d61caed470ee9a02ebec15f1b` |
| `src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/0084_company_migration_evidence.sql` | `359d27818c9f97025f054ba5a2b9107d5301ff07f7aca96902c355f2645b73db` |
| `src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/0085_company_cheque_represent_outgoing_states.sql` | `4b80af97a8daccc4c01fddcf29b389b68218db8fc3198a4640e68c946301f72a` |
| `src/backend/Hasm.Infrastructure/SystemDatabase/MigrationGuard.cs` | `d433751eef970ac8ba662a9ad4a61b9b7cb1125dd97e005b22541227e0be0c58` |
| `src/backend/Hasm.Infrastructure/MigrationSafety/ApprovedFunctionReplacements.cs` | `d9bb05d520e2f93798ef50b49ac509f5df4e59cbed06e60ddedfc0de59df1bba` |
| `src/backend/Hasm.Infrastructure/MigrationSafety/ApprovedTriggerSwitches.cs` | `bc5610e53e59ce19f79c473e6ac9944a078665fc5aaef50b1bf55b96be1a95ae` |
| `src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs` | `efd65dff09a6e8462fd651a75ff8a311d06779f3fa0ce60147da61afab2bcbc5` |
| `src/backend/Hasm.Infrastructure/CompanyDatabase/CompanyRuntimePrivileges.cs` | `ef59f5834155eece84870ba6faed577010e7786b0269fe281d1f04209ebb529e` |
| `src/backend/Hasm.Infrastructure/CompanyDatabase/CompanySchema.ChequeRepresentOutgoing.cs` | `19bc95a2f8cd52ee6e22fba65ee5453ea94b7ada8552d32ca30906db190eb25c` |
| `src/backend/Hasm.Infrastructure/CompanyDatabase/CompanySchema.MigrationEvidence.cs` | `6c22881673149d1c5d33883746571978deb3e955a10e4909f05aedfb4a97152c` |
| `src/backend/Hasm.Infrastructure/CompanyDatabase/CompanySchema.MigrationStage.cs` | `6b9af895a99b5cd283c49b22418bf92d7ba9205933f2d0ae453daa7ed5de40a7` |
| `src/backend/Hasm.Infrastructure/CompanyDatabase/CompanySchema.cs` | `562b89295ed5409ba2cb894d5a7c87f8e1e5bd81fd71fbd2476805be53619a53` |
| `src/backend/Hasm.Infrastructure/Backup/RetentionService.cs` | `9dc24fa3d0dec60cafdf1bbe3b849bff3d09516417e2e1d5bb41472f9205bd1e` |
| `src/backend/Hasm.Infrastructure/Ledger/ChequeStateMachine.cs` | `d6c1c5eb4d9f1d09a09ce10b303a749d08cf33eb664c91c96651a9a903ee2164` |
| `tools/schema/company-0024-attachments.cjs` | `ee3c1ed8d92a349decebfeda14ad0bc2c96efca7f45150e3e66f600ce27cc270` |
| `tools/schema/company-0071-cheque-register.cjs` | `c76e8338d85a0fde93b08c1b9b3717206d060c3e44218acd8d0f18d473f52567` |
| `tools/schema/company-0083-migration-stage.cjs` | `8be926d8ffecc522cf3b427e69b72c768fed6425779599dbeb0a807a018248c0` |
| `tools/schema/company-0084-migration-evidence.cjs` | `44d1aedfb622539737baadb73f98e9bf292dbd84dc021a7374970f4b5e2deb00` |
| `tools/schema/company-0085-cheque-represent-outgoing-states.cjs` | `bda73018074046761df25d969cae706e979eebf726fb577b6a7de439b82579ae` |
| `tools/schema/system-0049-migration-analyst-preset.cjs` | `eb3c92d01aea14aea05ad7abc8ecc7423779cca5368b4309698f6ffb539e1ba2` |

## B and C. Roles

The matrix keeps one scope kind per preset, separates every preparer from its approver (13 pairs), grants nothing, does not widen Company Administrator and activates nothing. Five codes stay in no preset (`backdatedposting.override`, `fxclassification.configure`, `cheques.transition`, `stockexpiry.correct`, `commercialaccounting.recreate`) until their independent approval or FX catalogue codes exist (matrix section "Codes kept in NO preset"). Open points are listed in the matrix file. After approval: Cloud drafts PresetRoles ids/definitions, one system migration (next number after 0049) with generator and MigrationGuard entry, the offline grant/revoke commands and their approval routing, tests and AR/EN labels; the exact hashes return to the owner as an addendum to this package with an independent Opus review.

## D. Activation gates (state today, unchanged by this package)

| Gate | State | What opens it |
|---|---|---|
| Sales document types (quotation, sales order) | not registered in production (`SalesProductionGateTests`) | Q-S11 registration PR with its own review (D-214 when any effect is added) |
| Purchase documents | only `purchase_order` registered, no physical or accounting effect (D-287, D-274(7)) | effect registration with D-214 review |
| Cash vouchers and transfers posting | `CashPostingGate` closed until both reviews are recorded in the database | D-214 accounting and security review records |
| Cheque writes | `ClosedChequeWriteGate` always closed | Q-CASH-006/007 decisions and D-214 |
| Allocation WRITES, report designer store, aggregation export | answer 501 (allocation reads are live) | implementation slices, not owner decisions |
| Recurring scheduler | configuration switch `Recurring:Scheduler:Enabled` OFF | administrator configuration after review |
| Reconciliation reopen | `ReconciliationReopenWorkflow` not wired into the API (its flag is a constructor default of false) | an implementation and wiring slice with review |

## B (update 2026-12-19). Final system 0050 artifacts (Cloud handover `claude/preview18-operational-presets` @ `12d2ce2feb09b59f6a817cbf5237065f33013623`, merged into `local/preview18-candidate`, verified at `28a6ff307be33e08e675a59fa834d0f455f6ef3a`)

| sha256 | file |
|---|---|
| `4628eaa84ad0528aa021ff2c5bd14e837376afc5a9025d0b8fc6098cd74b154d` | `src/backend/Hasm.Infrastructure/SystemDatabase/Migrations/0050_operational_presets.sql` |
| `499dcca28c0d2ae6d430b175dddab50bbc1726e261c38d79e7e9b2a213de3bb2` | `tools/schema/system-0050-operational-presets.cjs` (`--check` matches) |
| `669c449f5c6622a3d00557b084c9dbd7349af5d81c76821d61b74104beae22cb` | `src/backend/Hasm.Infrastructure/MigrationSafety/ApprovedTriggerSwitches.cs` (0050 entry: same SQL hash, the two triggers of 0046/0049) |
| `eb8c0a8f36980924f678d8ed341e4feea7e97c4a2ce3a220e630556c4abf96fe` | `src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs` (review P18-T4 L1: a comment still says "31 ... 0f..2d"; accepted as Low, corrected only together with the next authorized change to this file) |
| `76b057314a6c9fd6700371e86054379786312684d817c351d6f2e18fefbb9a5f` | `.github/workflows/backend.yml` (adds only the 0050 generator check step plus raise-only DP-02 registry lines) |

Reviews: P18-T2 (matrix, delta approve `0ce91771`), P18-T3 (0050 package: request changes, all test-side, fixed), P18-T4 (scoped grant path and fixes: one open Medium, the PG facts for the REAL two-administrator approval path, assigned and in progress). The scoped grant path (`AccessService`, `OfflinePresetGrants`, `ApprovalRouting`, `UpdateOpenMarkerGuard`, `Hasm.Admin`) is not protected and needs no authorization. Preview 18 is NOT built (owner 2026-12-19, D-682); this authorization, when given, applies the artifacts in the consolidation path only, and activates nothing (D-214, D-569 unchanged).

## F (update 2026-12-19)

The vite 8.3.6 -> 8.3.8 lockfile bump (`claude/vite-lockfile-bump` @ `e29242ca`, `package-lock.json` only) is merged into PR 827 to clear the `dependency-scan` blocker, per the owner's 2026-12-18 instruction to prioritize it; `npm ci`, `npm audit --audit-level=high` (0 vulnerabilities), typecheck and the production build pass; it is covered by the PR 827 independent review. No further owner action is needed unless the owner disagrees.

## Not part of this package

Branch retirement (Package 3b is authorized and continues as quiet periods expire; seven rows are retained because open register items still name them), Preview 18 (not built, D-682), and routine wiring decisions (D-048).
