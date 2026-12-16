# Owner authorization TAIL v2: company 0083, 0084, 0085 and system 0049 on the Local base 838cf953, final candidate with the hardened guard Option A (exact bytes at tree 88258d65), 2026-12-16

REQUEST ONLY, nothing applied, no authorization is granted by this document. It **SUPERSEDES** `docs/strategy/mig/final/OWNER-AUTHORIZATION-TAIL-0083-0085-0049-2026-12-16.md` (v1). **v1 must NOT be authorized: it is void.** The first revision of this v2 pinned `2e1233cef2da0b7d1ecff3f8f692cea363de95f0` (tree `7f98b140`, guard line with any arguments); this revision pins the FINAL CANDIDATE below, which adds the owner-preferred hardened guard Option A; the first-revision bytes of the changed files are listed as void in section 4.

## Why v1 is superseded (stated plainly)
v1 pinned tail head `2110aa829a1f0b7afdf7c2c054d57042b38b91f3` (tree `5bfbc62d34264033248737d448ee79a1ea268928`), whose `.github/workflows/backend.yml` DP-02 registry was built on base `ad1ea8f19` (header 3864 to 3920). The authorized Local base is `838cf9537bd7a09cd8658548c2929630f56791cd` (`launch/lb-master-01`, registry header 3880), whose registry already contains four classes that v1's `backend.yml` omits: `RecurringRunLedgerInvariantTests` 5, `ReservationResolutionInvariantTests` 5, `RecurringClaimRaceInvariantTests` 3, `StockLedgerReconcileInvariantTests` 3 (16 facts). Authorizing v1's `backend.yml` ("REPLACE") would have silently removed those four registry lines (found by ChatGPT inspection of the v1 request).

## Final candidate (what this request pins)
- Commit **`84a90b307e8dae14e0705e4bcdad5715d8aeb3f6`** on branch `validation/tail-on-lbase-a`, tree **`66df6548576044927378905b7ab348ea60768a84`**. It is `2e1233cef2da0b7d1ecff3f8f692cea363de95f0` (branch `validation/tail-on-lbase`: Local base `838cf953` + the full tail diff with the reconciled registry) plus ordinary commits (no merge commits) that apply the hardened MigrationGuard Option A and its review fixes (`bf08f848` first hardening, `8338e0b4` review fixes M-1, L-1, L-2, L-3, `84a90b30` documentation); they change 3 files: `MigrationGuard.cs`, `docs/MIGRATION-GUARD.md`, `MigrationGuardTests.cs`. The first hardening `bf08f848` (tree `88258d65`) was reviewed by an independent Opus reviewer (REQUEST CHANGES: M-1 Medium, L-1 to L-4); its guard bytes are VOID (section 4).
- Scope authorized (if the owner so decides): company 0083 (migration stage persistence), 0084 (migration evidence retention), 0085 (cheque forward fix B: re-presentation and outgoing Returned/Stopped, default OFF), system 0049 (Migration Analyst preset), with generators, schema dictionaries, runtime-privilege entries, `ApprovedFunctionReplacements` (0085), `ApprovedTriggerSwitches` (system 0049), `PermissionCatalog.cs`, `docs/api-reference/permissions.md`, `ChequeStateMachine.cs`, `RetentionService.cs`, the `backend.yml` DP-02 registry delta and the pinned tests.
- Differences from v1 in authorized bytes: (a) `.github/workflows/backend.yml` (v1 `ea24845ef191...`, 85530 bytes; now `555976e6e2c7...`, 85729 bytes): the four schema-check steps on the Local base, header `3936` (= 3880 + 18 + 14 + 24; v1 had 3920), the three new classes `MigrationStagePersistenceTests` 18, `MigrationEvidenceTests` 14, `ChequeRepresentOutgoingTests` 24 appended after the existing LB-NEXT line (the four Local classes stay), "NOT YET EXECUTED" removed from those comments; (b) `tests/unit/Hasm.Infrastructure.Tests/MigrationGuardTests.cs`, which now carries the hardened guard tests (the file is in the authorized list, but its guard part depends on Decision G, section 3b). The other 61 authorized files are byte-identical to v1 (git blob ids compared for all 63 paths before the guard commit). The v1 patch `0000-generator-exclusions-0076-0079` is no longer needed (the Local base already contains it). **Option A does not add a PostgreSQL class: the registry total stays 3936 and the harness total 3936 + 58 `SafetyGateTests` = 3994** (the guard tests are unit tests).

## 0. CURRENT AUTHORIZATION EVIDENCE for 0076-0082 (unchanged from v1)
- Companies 0076 to 0082 (and the registry bytes `838cf953`, `backend.yml` sha256 prefix `091b61c2`, header 3880) are covered by `docs/strategy/mig/final/OWNER-AUTHORIZATION-0076-0082-FINAL-2026-12-15.md` (branch `claude/mig-0076-0082-final`); per the lead's overnight directive the owner authorized that Decision 1 and the dev base for LB-MASTER-01 as final. The owner's own statement was NOT inspected by the author by command (NOT VERIFIED here); the lead holds the record. This request does not re-ask for 0076-0082 and does not change their bytes. The four Local invariant classes (+16) in `838cf953` are part of that authorized base and are preserved by v2.
- Numbering (D-671): 0083 stage persistence, 0084 evidence retention, 0085 cheque forward fix B.
- Files that both requests touch are authorized here as the FINAL bytes at the tree above; for the overlapping files this request REPLACES the bytes of the base `838cf953`.

## 1. Validation evidence (final candidate)
**PLACEHOLDER: the lead fills in the rows marked TO BE FILLED after running `scripts/test-pg/cloud-validate.sh --sha 84a90b307e8dae14e0705e4bcdad5715d8aeb3f6`.** The earlier queued run on `2e1233cef2da0b7d1ecff3f8f692cea363de95f0` was removed; the PostgreSQL run is on the FINAL candidate only.

| Evidence | Result | Source |
|---|---|---|
| PostgreSQL full suite via `scripts/test-pg/cloud-validate.sh` on `84a90b307e8dae14e0705e4bcdad5715d8aeb3f6` (tree `66df6548576044927378905b7ab348ea60768a84`) | **FULL SUITE PASS (LOCAL EVIDENCE, `--trusted-ref validation/tail-on-lbase-a`; hosted CI is authoritative).** Run id 1797416248, evidence `/root/hasm-cloud-validate/1797416248` (Cloud VM, not committed). 8 shards, all executed = passed, 0 failed: 526, 415, 460, 502, 554, 503, 468, 566 = **3994 = 3936 + 58 `SafetyGateTests`**; registry check: every registered class executed exactly once with the registered count. Bound to this exact commit and tree only; it is not evidence for the pre-existing MigrationGuard High (separate hardening), for any later MigrationGuard hardening bytes, or for the Local base | lead |
| Hosted CI on the exact head | NOT RUN | none |

Evidence for the PREVIOUS tree only (NOT evidence for these bytes): PostgreSQL full suite on `2110aa829a1f0b7afdf7c2c054d57042b38b91f3` (tree `5bfbc62d`, base `ad1ea8f19`), run 1797400369, LOCAL EVIDENCE, 3978 of 3978 passed (reported by the lead; the author did not run it).

Evidence run by the author on the final candidate `84a90b307e8dae14e0705e4bcdad5715d8aeb3f6` (worktree of the candidate, builds under `/run/hasm-cloud-pg/heavy-build.lock`, `nice -n 19`; no PostgreSQL):
| Evidence | Result |
|---|---|
| Tree equality: Local base `838cf9537` + the 6 patch files of section 4 (5 authorized + the guard patch) applied with `git apply` from the committed files, in the order `0083-protected-change`, `0083-guard-advisory-lock-narrowed-bigint`, `0083-pins-and-tests`, `0084-protected-change`, `0084-pins-and-tests`, `0085-cheque-b-and-system-0049-combined` | `git write-tree` = `66df6548576044927378905b7ab348ea60768a84` = `git rev-parse 84a90b307e8dae14e0705e4bcdad5715d8aeb3f6^{tree}` (EQUAL) |
| Full unit project `tests/unit/Hasm.Infrastructure.Tests` at `8338e0b4` (code identical to the final candidate) (`dotnet build` 0 errors; `dotnet test --no-build`) | **7575 passed, 0 failed, 0 skipped** (7522 at `2e1233ce` + 53 new guard test cases) on the code commit `8338e0b4`; after that only `docs/MIGRATION-GUARD.md` changed (documentation commit `84a90b30`; the guard and doc-related filter, 636 tests, passed again on it) |
| Guard tests only (`FullyQualifiedName~MigrationGuard`) | 353 passed, 0 failed; includes `Every_embedded_migration_of_both_sets_is_still_accepted`: **0083 (both calls with `-9005555585014814909`) still passes the real-migrations scan** |
| Mutation evidence (guard tests; each mutation reverted afterwards) | Earlier hardening: range check removed 3 tests fail; sign handling dropped 16 fail. Review fixes: (a) ASCII whitespace class replaced by `\s` in BOTH the argument regex and the raw blanking regex: 6 tests fail (NBSP, U+3000, others); either alone survives because the two layers back each other up (equivalent mutants individually, stated honestly); (b) `OrdinalIgnoreCase` to `Ordinal` (L-1) together with the per-call leftover check disabled: 8 tests fail incl. `PG_ADVISORY_XACT_LOCK(abs(1))` (alone it survives for the same two-layer reason); (c) non-ASCII check of `pg_` names removed (L-2): 2 tests fail (Kelvin sign); (d) per-call leftover check disabled (L-3, comment compensation): 6 tests fail. |
| Generators `--check`, all `tools/schema/company-00*.cjs` and `system-*.cjs` (78 files) at `84a90b307e8dae14e0705e4bcdad5715d8aeb3f6` | all pass |
| Independent review of the tail bytes (Opus), record `docs/review-records/tail-0083-0085-0049-review-2026-12-16.md` (branch `feature/batch-1-2-cloud`) and delta record (`claude/tail-delta-review` @ `9d1d5fe4`) | reviewed `5c25d0bf` and delta `5c25d0bf..2110aa82`: APPROVED, no Critical/High/Medium. They do NOT cover the v2 `backend.yml` registry reconciliation nor the hardened guard Option A (guard code, doc, tests): an independent review of those two is recommended and NOT recorded by the author |

## 2. Protected files in this request (exact authorized bytes = the file at `84a90b307e8dae14e0705e4bcdad5715d8aeb3f6`; section 4 pins each by `commit:path`)
Protected (CLAUDE.md "Never self-merged" and migration/schema rules, D-254): `.github/workflows/backend.yml`; everything under `src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/` and `SystemDatabase/Migrations/`; `tools/schema/**`; `MigrationSafety/ApprovedFunctionReplacements.cs` and `ApprovedTriggerSwitches.cs`; `CompanyRuntimePrivileges.cs`; the generated `CompanySchema*.cs` dictionaries. Not protected but part of the validated set and authorized together: `PermissionCatalog.cs`, `docs/api-reference/permissions.md`, `ChequeStateMachine.cs`, `RetentionService.cs`, and the tests. `tools/verify/**`, `.github/required-checks.json`, CODEOWNERS and CLAUDE.md are NOT touched. The columns give the sha256 prefix of the file at the Local base `838cf953` and in the authorized tree.
| File | base `838cf953` | authorized `84a90b30` | Action |
|---|---|---|---|
| `.github/workflows/backend.yml` | `091b61c2086b` | `555976e6e2c7` | REPLACE base bytes |
| `docs/api-reference/permissions.md` | `e747d1b90ce8` | `814f0d3ea760` | REPLACE base bytes |
| `src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs` | `8bd557ba3df6` | `efd65dff09a6` | REPLACE base bytes |
| `src/backend/Hasm.Infrastructure/Backup/RetentionService.cs` | `004f1ec8badf` | `9dc24fa3d0de` | REPLACE base bytes |
| `src/backend/Hasm.Infrastructure/CompanyDatabase/CompanyRuntimePrivileges.cs` | `18af7d7473ee` | `ef59f5834155` | REPLACE base bytes |
| `src/backend/Hasm.Infrastructure/CompanyDatabase/CompanySchema.ChequeRepresentOutgoing.cs` | `(absent)` | `19bc95a2f8cd` | new file |
| `src/backend/Hasm.Infrastructure/CompanyDatabase/CompanySchema.MigrationEvidence.cs` | `(absent)` | `6c2288167314` | new file |
| `src/backend/Hasm.Infrastructure/CompanyDatabase/CompanySchema.MigrationStage.cs` | `(absent)` | `6b9af895a99b` | new file |
| `src/backend/Hasm.Infrastructure/CompanyDatabase/CompanySchema.cs` | `500895738b9a` | `562b89295ed5` | REPLACE base bytes |
| `src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/0083_company_migration_stage.sql` | `(absent)` | `6d4fd67f7d06` | new file |
| `src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/0084_company_migration_evidence.sql` | `(absent)` | `359d27818c9f` | new file |
| `src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/0085_company_cheque_represent_outgoing_states.sql` | `(absent)` | `4b80af97a8da` | new file |
| `src/backend/Hasm.Infrastructure/Ledger/ChequeStateMachine.cs` | `2599533a812a` | `d6c1c5eb4d9f` | REPLACE base bytes |
| `src/backend/Hasm.Infrastructure/MigrationSafety/ApprovedFunctionReplacements.cs` | `f6179d3f1d2e` | `d9bb05d520e2` | REPLACE base bytes |
| `src/backend/Hasm.Infrastructure/MigrationSafety/ApprovedTriggerSwitches.cs` | `61e9476ae677` | `bc5610e53e59` | REPLACE base bytes |
| `src/backend/Hasm.Infrastructure/SystemDatabase/Migrations/0049_migration_analyst_preset.sql` | `(absent)` | `0b288b1ebbe1` | new file |
| `tests/integration/Hasm.Database.IntegrationTests/AccessApiTests.cs` | `f4a4d4a504b5` | `2bc4c8f1b582` | REPLACE base bytes |
| `tests/integration/Hasm.Database.IntegrationTests/AccessDatabaseTests.cs` | `50e1ba8d9dd8` | `031c24672264` | REPLACE base bytes |
| `tests/integration/Hasm.Database.IntegrationTests/BranchTests.cs` | `bc07aa07bea0` | `44ff76261a1c` | REPLACE base bytes |
| `tests/integration/Hasm.Database.IntegrationTests/CashPresetRolesTests.cs` | `8a79b01999d7` | `13a869a8ab46` | REPLACE base bytes |
| `tests/integration/Hasm.Database.IntegrationTests/ChartTests.cs` | `34a58dcfe939` | `f323c8411b6b` | REPLACE base bytes |
| `tests/integration/Hasm.Database.IntegrationTests/ChequeRegisterTests.cs` | `173f5b15d44d` | `b2cbbe80e77e` | REPLACE base bytes |
| `tests/integration/Hasm.Database.IntegrationTests/ChequeRepresentOutgoingTests.cs` | `(absent)` | `bf7d59afbf05` | new file |
| `tests/integration/Hasm.Database.IntegrationTests/CommercialAccountingTestTables.cs` | `b504b6864d51` | `7ec0e8fb6b52` | REPLACE base bytes |
| `tests/integration/Hasm.Database.IntegrationTests/CommercialDocumentCloserPresetTests.cs` | `95199c628f86` | `5162afe7d887` | REPLACE base bytes |
| `tests/integration/Hasm.Database.IntegrationTests/CompanyConfigurationTests.cs` | `447ab157bc57` | `6be623879ed0` | REPLACE base bytes |
| `tests/integration/Hasm.Database.IntegrationTests/CompanyProvisioningTests.cs` | `2d93330dabb0` | `22980deb4ae8` | REPLACE base bytes |
| `tests/integration/Hasm.Database.IntegrationTests/CompanyRuntimeIsolationTests.cs` | `94a24d50119b` | `f588af813250` | REPLACE base bytes |
| `tests/integration/Hasm.Database.IntegrationTests/CompanyRuntimeTests.cs` | `fb3a7e6efaa3` | `1e7293380429` | REPLACE base bytes |
| `tests/integration/Hasm.Database.IntegrationTests/ExecutionIntegrityTests.cs` | `d3c471053073` | `cb86ef07c486` | REPLACE base bytes |
| `tests/integration/Hasm.Database.IntegrationTests/FiscalTests.cs` | `d72b0b16d60c` | `a3596ca29349` | REPLACE base bytes |
| `tests/integration/Hasm.Database.IntegrationTests/MigrationEvidenceTests.cs` | `(absent)` | `8b581b7d909d` | new file |
| `tests/integration/Hasm.Database.IntegrationTests/MigrationStagePersistenceTests.cs` | `(absent)` | `0a0c0f11465c` | new file |
| `tests/integration/Hasm.Database.IntegrationTests/PlanExecutionCatalogTests.cs` | `a95157132e14` | `2fdcb8ca903e` | REPLACE base bytes |
| `tests/integration/Hasm.Database.IntegrationTests/PurchaseFoundationTests.cs` | `b78133b650bb` | `729ddd570146` | REPLACE base bytes |
| `tests/integration/Hasm.Database.IntegrationTests/SystemDatabaseTests.cs` | `ae71d063d63a` | `d20af6d58fc9` | REPLACE base bytes |
| `tests/integration/Hasm.Database.IntegrationTests/WarehouseTests.cs` | `8e5606065186` | `4d0365f88225` | REPLACE base bytes |
| `tests/unit/Hasm.Infrastructure.Tests/AccessModelTests.cs` | `39cf1d9a9de8` | `990995aeaba8` | REPLACE base bytes |
| `tests/unit/Hasm.Infrastructure.Tests/CashPresetRoleTests.cs` | `19d6a7a3d2d6` | `0d7af2dfccb4` | REPLACE base bytes |
| `tests/unit/Hasm.Infrastructure.Tests/ChequeRepresentOutgoingSchemaTests.cs` | `(absent)` | `853ab6be369e` | new file |
| `tests/unit/Hasm.Infrastructure.Tests/CompanyConfigurationUnitTests.cs` | `d9d0e770ad3d` | `87a54024c1ae` | REPLACE base bytes |
| `tests/unit/Hasm.Infrastructure.Tests/CompanySchemaTests.cs` | `079e8dae1433` | `de9ecd0875b6` | REPLACE base bytes |
| `tests/unit/Hasm.Infrastructure.Tests/MigrationAnalystPresetTests.cs` | `(absent)` | `d7f1aa150032` | new file |
| `tests/unit/Hasm.Infrastructure.Tests/MigrationEvidenceSchemaTests.cs` | `(absent)` | `01b1411f6473` | new file |
| `tests/unit/Hasm.Infrastructure.Tests/MigrationGuardTests.cs` | `98950bf06f55` | `4de78c8b0d9b` | REPLACE base bytes |
| `tests/unit/Hasm.Infrastructure.Tests/MigrationStageColumnUpdatePinTests.cs` | `(absent)` | `e869b147ff0f` | new file |
| `tests/unit/Hasm.Infrastructure.Tests/MigrationStagePersistenceSchemaTests.cs` | `(absent)` | `a0908405a7a6` | new file |
| `tests/unit/Hasm.Infrastructure.Tests/MigrationTriggerSwitchAllowlistTests.cs` | `da14759400a6` | `57868e5a8ecc` | REPLACE base bytes |
| `tests/unit/Hasm.Infrastructure.Tests/PrivilegedAccessTests.cs` | `07facfc1888c` | `094045489963` | REPLACE base bytes |
| `tests/unit/Hasm.Infrastructure.Tests/RetentionExecutorTests.cs` | `a1c138b7329c` | `54e880bcc95e` | REPLACE base bytes |
| `tests/unit/Hasm.Infrastructure.Tests/TrackingLedgerSchemaDerivationTests.cs` | `22bf3ccf0d41` | `75236eac1eaa` | REPLACE base bytes |
| `tools/schema/company-0024-attachments.cjs` | `f67e62218424` | `ee3c1ed8d92a` | REPLACE base bytes |
| `tools/schema/company-0028-commercial.cjs` | `84ca6d84d6ce` | `84ca6d84d6ce` | unchanged, identical to base (listed only so that the pinned tree is complete) |
| `tools/schema/company-0030-document-links.cjs` | `cdfc3ffa508e` | `cdfc3ffa508e` | unchanged, identical to base (listed only so that the pinned tree is complete) |
| `tools/schema/company-0046-purchase-foundation.cjs` | `06725d614ff3` | `06725d614ff3` | unchanged, identical to base (listed only so that the pinned tree is complete) |
| `tools/schema/company-0067-receipt-valuation.cjs` | `f168782ffa15` | `f168782ffa15` | unchanged, identical to base (listed only so that the pinned tree is complete) |
| `tools/schema/company-0071-cheque-register.cjs` | `530fbba13c78` | `c76e8338d85a` | REPLACE base bytes |
| `tools/schema/company-0073-recurring-run-ledger.cjs` | `6fdbc2ec5f16` | `6fdbc2ec5f16` | unchanged, identical to base (listed only so that the pinned tree is complete) |
| `tools/schema/company-0083-migration-stage.cjs` | `(absent)` | `8be926d8ffec` | new file |
| `tools/schema/company-0084-migration-evidence.cjs` | `(absent)` | `44d1aedfb622` | new file |
| `tools/schema/company-0085-cheque-represent-outgoing-states.cjs` | `(absent)` | `bda730180740` | new file |
| `tools/schema/lib-b6-generator.cjs` | `c2d8b5d59a02` | `c2d8b5d59a02` | unchanged, identical to base (listed only so that the pinned tree is complete) |
| `tools/schema/system-0049-migration-analyst-preset.cjs` | `(absent)` | `eb3c92d01aea` | new file |

## 3. Owner decisions required
- **Decision T2 (this request):** exact-hash authorization of the section 4 bytes (recommended yes, after section 1 records `FULL SUITE PASS` with harness total 3994 on `84a90b307e8dae14e0705e4bcdad5715d8aeb3f6`). Apply nothing before that record exists; apply as one batch with the dev base. **Dependency: the T2 `hashes` block contains `tests/unit/Hasm.Infrastructure.Tests/MigrationGuardTests.cs`, whose guard tests (and company 0083 itself) need the guard item; the T2 bytes therefore cannot be applied, and 0083 cannot load, without Decision G. T2 and G must be decided together, or T2 without MigrationGuardTests.cs and without 0083 (not offered here).**
- **Decision G (separate, section 3b):** the MigrationGuard `pg_advisory_xact_lock` item; the owner's preferred direction is Option A (hardened below); this is NOT an exact-hash authorization.

## 3a. Separation and conditions (none waived)
- **NOT authorized by this request, SEPARATE items:** (1) the `pg_advisory_xact_lock` guard line: see section 3b (0083 cannot load without it; the candidate contains the hardened line); (2) the snapshot-persistence migration request (`claude/lbm-n2n3`); (3) the system renumbering proposal (0049 preset, then 0050 DR stores, 0051 session revoke reason) and system 0050 to 0055 generally; (4) the Trial counter candidate (provisional 0086, D-569 gated, never activated, not in this tree).
- **Conditions:** do not apply or merge anything if any validation above fails; any byte change needs a new request; no production activation (all new tables are INERT: nothing writes them in production, the re-presentation setting starts empty and means disabled, no runtime UPDATE/DELETE/TRUNCATE); no posting, journal entry, receivable, payable or bank effect; D-214 and D-569 unchanged; the licensing 0055 trust-on-first-use is not touched; system 0049 grants the preset to nobody.
- This request authorizes bytes only. Launching Local workers or the dev base is a separate decision of the owner through the runtime.

## 3b. SEPARATE, NOT authorized: the MigrationGuard `pg_advisory_xact_lock` item (Decision G), Option A hardened = selected direction
**What it is.** One entry in `MigrationGuard.AllowedSystemFunctions` (`MigrationGuard.cs`, set near line 96), the argument rule, a paragraph in `docs/MIGRATION-GUARD.md` and the pinned tests in `MigrationGuardTests.cs`. Company 0083 calls `PERFORM pg_advisory_xact_lock(-9005555585014814909);` twice (lines 138 and 271 of the 0083 SQL). **Company 0083 cannot load without the entry.** This item is a protected guard change and is NOT covered by Decision T2; the owner selected Option A as the preferred direction (permission to prepare and validate only); **it is NOT authorized until the owner gives an exact-hash authorization** for the guard files of section 4a. Independent finding L5 (Opus, `docs/review-records/tail-0083-0085-0049-review-2026-12-16.md`, Low): the entry allowed ANY argument list while the documentation said `(<bigint>)`.

**Option A as implemented in the candidate (hardened, after the independent review).** After the existing name check (allow-list, no quoting, no schema qualification, plain call) the guard applies, to EVERY call of `pg_advisory_xact_lock`: (1) the text after the name must be `[ \t\n\r\f\v]*([ \t\n\r\f\v]*(-?[0-9]+)[ \t\n\r\f\v]*)`: only the ASCII whitespace of the PostgreSQL scanner (NBSP, U+3000, U+2028, zero-width and full-width characters are identifier characters for PostgreSQL, so .NET `\s` is NOT used) and ASCII digits only; (2) the captured text parses with `long.TryParse` (`NumberStyles.AllowLeadingSign`, invariant culture), i.e. -9223372036854775808..9223372036854775807; (3) any `pg_` name containing a non-ASCII character is refused before the allow-list lookup (Kelvin sign case folding); (4) per call, not by counting: every plain call (name, ASCII whitespace, `(`, literal, `)`) is blanked from the raw text (line breaks kept) and the blanked text is lexed again; if any call of the function is still left (a comment or any unusual character inside the call) the migration is refused, so a valid call text inside a comment cannot compensate another call (review L-3 fixed). Refused, among others: `9223372036854775808`, `-9223372036854775809`, `99999999999999999999`, `1.0`, `1e3`, `0x10`, `1_000`, `+1`, `- 1`, `--1`, `(1)`, `1::bigint`, `CAST(1 AS bigint)`, two arguments, no argument, a nested call, an expression, a column, `$1`, a non-ASCII or full-width digit, NBSP/U+3000/U+2028/zero-width/BOM inside the call, an upper-case name with a non-literal argument, a comment inside the argument list, a plpgsql function that computes the key through an NBSP-named variable. A mention of the name in a comment stays allowed. Every other guard restriction is unchanged. Tests: 353 guard tests pass (the new theories cover the refused forms above and accepted forms 0, -1, 1, 9223372036854775807, -9223372036854775808, ASCII tab/newline/CR/FF/VT spacing, leading zeros, a comment that only mentions the name); the pin list and the real-migration mention test include 0083. Evidence in section 1. Review findings status: M-1, L-1, L-2, L-3 fixed in the candidate; L-4 fixed in this document (section 2 and section 3); the PostgreSQL scanner behaviour for NBSP is reasoned from the lexer rule, not executed (NOT VERIFIED, no PostgreSQL run by the author).

**Option B (documentation aligned to an any-arguments matcher): REJECTED by the owner's selection of Option A; its patch is removed** (void entry in section 4 keeps the bytes verifiable).

## 4. Machine-checked hashes
Patches (docs branch `claude/mig-tail2`, directory `docs/strategy/mig/final/tail2/patches/`) then the final tree bytes per `commit:path` at `84a90b307e8dae14e0705e4bcdad5715d8aeb3f6`. Apply order on `838cf953`: 0083-protected-change, 0083-guard-advisory-lock-narrowed-bigint (SEPARATE guard item, section 4a), 0083-pins-and-tests, 0084-protected-change, 0084-pins-and-tests, 0085-cheque-b-and-system-0049-combined. The unchanged patches keep their bytes from the first revision of v2.
```hashes
c0c037bea65bc0922faf22080a48e88dc38c700c182815e787ca18c2d9978664  78784  docs/strategy/mig/final/tail2/patches/0083-protected-change.patch
2751d14b34b228d286e35781fe2d9464e34cb654004bef6a4d5e7e8a92bb2889  94595  docs/strategy/mig/final/tail2/patches/0083-pins-and-tests.patch
a87bdbc77739c8b48db8a1041d3f1760551edacb2a0e2c48962d8df320e45943  50855  docs/strategy/mig/final/tail2/patches/0084-protected-change.patch
2878abd0ecd66e97bf7fe102370350274d340bf42c4110b0a51b00518850b365  72430  docs/strategy/mig/final/tail2/patches/0084-pins-and-tests.patch
083db92fa59e83e702f0f5eefc27ebbe060a127c8413ccf25bf88f9ba42571d3  197672  docs/strategy/mig/final/tail2/patches/0085-cheque-b-and-system-0049-combined.patch
555976e6e2c78406d6be8761db7624cd3cfe9f3df8f01e69285c3c0b3b4f14db  85729  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:.github/workflows/backend.yml
814f0d3ea760fb120a977953bde3b77ba18507efdb0348d86cdae58140068fc4  33021  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:docs/api-reference/permissions.md
efd65dff09a6e8462fd651a75ff8a311d06779f3fa0ce60147da61afab2bcbc5  73166  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs
9dc24fa3d0dec60cafdf1bbe3b849bff3d09516417e2e1d5bb41472f9205bd1e  56961  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:src/backend/Hasm.Infrastructure/Backup/RetentionService.cs
ef59f5834155eece84870ba6faed577010e7786b0269fe281d1f04209ebb529e  55740  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:src/backend/Hasm.Infrastructure/CompanyDatabase/CompanyRuntimePrivileges.cs
19bc95a2f8cd52ee6e22fba65ee5453ea94b7ada8552d32ca30906db190eb25c  8373  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:src/backend/Hasm.Infrastructure/CompanyDatabase/CompanySchema.ChequeRepresentOutgoing.cs
6c22881673149d1c5d33883746571978deb3e955a10e4909f05aedfb4a97152c  6092  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:src/backend/Hasm.Infrastructure/CompanyDatabase/CompanySchema.MigrationEvidence.cs
6b9af895a99b5cd283c49b22418bf92d7ba9205933f2d0ae453daa7ed5de40a7  13634  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:src/backend/Hasm.Infrastructure/CompanyDatabase/CompanySchema.MigrationStage.cs
562b89295ed5409ba2cb894d5a7c87f8e1e5bd81fd71fbd2476805be53619a53  7443  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:src/backend/Hasm.Infrastructure/CompanyDatabase/CompanySchema.cs
6d4fd67f7d061e548fbc7b842b15c5d7b869a37d61caed470ee9a02ebec15f1b  24736  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/0083_company_migration_stage.sql
359d27818c9f97025f054ba5a2b9107d5301ff07f7aca96902c355f2645b73db  11900  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/0084_company_migration_evidence.sql
4b80af97a8daccc4c01fddcf29b389b68218db8fc3198a4640e68c946301f72a  19780  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/0085_company_cheque_represent_outgoing_states.sql
d6c1c5eb4d9f1d09a09ce10b303a749d08cf33eb664c91c96651a9a903ee2164  3471  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:src/backend/Hasm.Infrastructure/Ledger/ChequeStateMachine.cs
d9bb05d520e2f93798ef50b49ac509f5df4e59cbed06e60ddedfc0de59df1bba  5914  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:src/backend/Hasm.Infrastructure/MigrationSafety/ApprovedFunctionReplacements.cs
bc5610e53e59ce19f79c473e6ac9944a078665fc5aaef50b1bf55b96be1a95ae  9472  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:src/backend/Hasm.Infrastructure/MigrationSafety/ApprovedTriggerSwitches.cs
0b288b1ebbe1ea33a98082f72be0e6d348c2231714c88c947cbb73a491316a43  2108  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:src/backend/Hasm.Infrastructure/SystemDatabase/Migrations/0049_migration_analyst_preset.sql
2bc4c8f1b582d6e3acdeff6e37faaa980260eb6bc32fce0d583becd6d2969e17  44205  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:tests/integration/Hasm.Database.IntegrationTests/AccessApiTests.cs
031c246722647764ed17b2db91961067a0d69ae1d07d7fdfff4702ff51bd1b32  64258  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:tests/integration/Hasm.Database.IntegrationTests/AccessDatabaseTests.cs
44ff76261a1c13cb7cf4e56f59fbbb9570334939d278c74d48e6d89e79d75c04  40526  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:tests/integration/Hasm.Database.IntegrationTests/BranchTests.cs
13a869a8ab4612d2181ee1f1be2699792a2824e6b6dd471d356f8c2c1664dae9  29486  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:tests/integration/Hasm.Database.IntegrationTests/CashPresetRolesTests.cs
f323c8411b6bbeb11d91d9e87aeaa05577339346ecc1df82cd166d6f47d8bc7d  43229  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:tests/integration/Hasm.Database.IntegrationTests/ChartTests.cs
b2cbbe80e77eb99ed86f7a0e59e65c1b715dce3569c073cbbad651cd3e867801  29868  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:tests/integration/Hasm.Database.IntegrationTests/ChequeRegisterTests.cs
bf7d59afbf05c157d50d94cb7e0c9d7b2f8de4b36695ffd49beb68eeb37968ec  33953  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:tests/integration/Hasm.Database.IntegrationTests/ChequeRepresentOutgoingTests.cs
7ec0e8fb6b5298cbd877be257748159c6afd4dd08c4ae3c31e05bebdf3348c4b  8012  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:tests/integration/Hasm.Database.IntegrationTests/CommercialAccountingTestTables.cs
5162afe7d88780c92116eb81124c9c9d52cf7f54d035a06445b90097572a2a28  26019  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:tests/integration/Hasm.Database.IntegrationTests/CommercialDocumentCloserPresetTests.cs
6be623879ed081244388732426ab0cd51024239839e5600341542c03f19df3c0  41192  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:tests/integration/Hasm.Database.IntegrationTests/CompanyConfigurationTests.cs
22980deb4ae82795303a8dfd5defc9eb32f1774d8366153b90b68e5c08c9681d  19070  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:tests/integration/Hasm.Database.IntegrationTests/CompanyProvisioningTests.cs
f588af8132504511bada226afc0d475c6d18ea065ca375a606eed35e549196b7  48001  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:tests/integration/Hasm.Database.IntegrationTests/CompanyRuntimeIsolationTests.cs
1e729338042921b9ee49eae397c4c35eb8aaa5f744a5a543241a6053553624f2  27096  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:tests/integration/Hasm.Database.IntegrationTests/CompanyRuntimeTests.cs
cb86ef07c486fc8d3a1144489f8cfce7ad76dab70a376b6c80845d292da1ce3b  50667  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:tests/integration/Hasm.Database.IntegrationTests/ExecutionIntegrityTests.cs
a3596ca2934943a759203e6416c0771f5ef39433656755366c14218d27ed31ec  59357  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:tests/integration/Hasm.Database.IntegrationTests/FiscalTests.cs
8b581b7d909dc13437f84140cd67cf7679f95b3dd9f684acc0ad50b38c275457  24646  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:tests/integration/Hasm.Database.IntegrationTests/MigrationEvidenceTests.cs
0a0c0f11465c0dffccb847e78fdcd2720defb18089427d423a34778724923ce6  33024  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:tests/integration/Hasm.Database.IntegrationTests/MigrationStagePersistenceTests.cs
2fdcb8ca903efcd893b64e2793326bd7692b4cdad250a21d5f36b163c6fb05aa  20091  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:tests/integration/Hasm.Database.IntegrationTests/PlanExecutionCatalogTests.cs
729ddd5701465169b18527dd1c0a2f5fcf95ea0e53e22cdbb9c9795da936f98d  45285  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:tests/integration/Hasm.Database.IntegrationTests/PurchaseFoundationTests.cs
d20af6d58fc9d5a91c22ca7155c194941e14445dc91e2c9e2fc6e8494a90b88b  7078  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:tests/integration/Hasm.Database.IntegrationTests/SystemDatabaseTests.cs
4d0365f88225fe8999cfc790f349cf58cd2bfca5e067cc9b84f57fd8e7358640  21994  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:tests/integration/Hasm.Database.IntegrationTests/WarehouseTests.cs
990995aeaba8372afd191a72dcb51c5cd0ffa073553c6cf29be106a4ac80e914  22612  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:tests/unit/Hasm.Infrastructure.Tests/AccessModelTests.cs
0d7af2dfccb4d4d586a36d6ad01718e7e0eb27932caca2c1fd8fae60d886bf69  4959  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:tests/unit/Hasm.Infrastructure.Tests/CashPresetRoleTests.cs
853ab6be369e7d5e4a0779a08387668a8b0156928a9ef5a9536db27a9c69b185  20217  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:tests/unit/Hasm.Infrastructure.Tests/ChequeRepresentOutgoingSchemaTests.cs
87a54024c1aeb48e194e5699cb09026d66c10808864001301859d61c9a286018  39416  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:tests/unit/Hasm.Infrastructure.Tests/CompanyConfigurationUnitTests.cs
de9ecd0875b672e38e079e9b30f2583518dae10f8de60fb9c26f6307d78964da  2957  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:tests/unit/Hasm.Infrastructure.Tests/CompanySchemaTests.cs
d7f1aa1500320b995b615fd97c2c7f119c732bc4b26f6e98b2f0b42c299088a2  3037  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:tests/unit/Hasm.Infrastructure.Tests/MigrationAnalystPresetTests.cs
01b1411f64736779b09dc588794715ceb430143e55ae9f3b6fec68e50acfd43e  7788  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:tests/unit/Hasm.Infrastructure.Tests/MigrationEvidenceSchemaTests.cs
d945fac7eefafa06e0eb8486573d4994159dcef1c7e8e10724435e70cbbab026  61366  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:tests/unit/Hasm.Infrastructure.Tests/MigrationGuardTests.cs
e869b147ff0fcec55d70060b5708d27d5399857d8a6114861764182d2e3c5168  2346  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:tests/unit/Hasm.Infrastructure.Tests/MigrationStageColumnUpdatePinTests.cs
a0908405a7a62be11f50b074cbea3bfa6fe58cd31593f56b82bb7d5eef08ebce  21815  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:tests/unit/Hasm.Infrastructure.Tests/MigrationStagePersistenceSchemaTests.cs
57868e5a8eccec9eced89fa869ed239a82447439723ffe6be9046a31fcb1c41d  11007  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:tests/unit/Hasm.Infrastructure.Tests/MigrationTriggerSwitchAllowlistTests.cs
09404548996356563f9118ea2896e562c7831d639b969ceb04322e69b9409a74  17943  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:tests/unit/Hasm.Infrastructure.Tests/PrivilegedAccessTests.cs
54e880bcc95e252d3b8986aa8d130d1eebe97f5387501be7ab57fc697229192c  41171  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:tests/unit/Hasm.Infrastructure.Tests/RetentionExecutorTests.cs
75236eac1eaac6b9fd1023e2d66fb369bc76863b969b7eca206ebad6730c8f88  16419  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:tests/unit/Hasm.Infrastructure.Tests/TrackingLedgerSchemaDerivationTests.cs
ee3c1ed8d92a349decebfeda14ad0bc2c96efca7f45150e3e66f600ce27cc270  11329  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:tools/schema/company-0024-attachments.cjs
84ca6d84d6ce2b5ecaee30da025b8ef6badbf8a29d281df3f5600512336c582d  20418  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:tools/schema/company-0028-commercial.cjs
cdfc3ffa508ea9bf4cd36a1b99e265f7f221232b45231a0532f57598c217fa72  16212  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:tools/schema/company-0030-document-links.cjs
06725d614ff3b8f0a4a444d4b9e6f8920929fbaebaa75190cf95e186d462b330  21970  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:tools/schema/company-0046-purchase-foundation.cjs
f168782ffa1547f3e64ac2f835b69e63ce4b3d910d0e9b09da479772c2a78b2c  34952  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:tools/schema/company-0067-receipt-valuation.cjs
c76e8338d85a0fde93b08c1b9b3717206d060c3e44218acd8d0f18d473f52567  24845  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:tools/schema/company-0071-cheque-register.cjs
6fdbc2ec5f167077857025fcb0362794486d0fc135334ac5804504d4c0ea2266  6885  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:tools/schema/company-0073-recurring-run-ledger.cjs
8be926d8ffecc522cf3b427e69b72c768fed6425779599dbeb0a807a018248c0  28879  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:tools/schema/company-0083-migration-stage.cjs
44d1aedfb622539737baadb73f98e9bf292dbd84dc021a7374970f4b5e2deb00  14406  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:tools/schema/company-0084-migration-evidence.cjs
bda73018074046761df25d969cae706e979eebf726fb577b6a7de439b82579ae  22977  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:tools/schema/company-0085-cheque-represent-outgoing-states.cjs
c2d8b5d59a0214c096a29d128baf4531e708be71b51a60059117a0f710e98ee8  5953  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:tools/schema/lib-b6-generator.cjs
eb3c92d01aea14aea05ad7abc8ecc7423779cca5368b4309698f6ffb539e1ba2  5441  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:tools/schema/system-0049-migration-analyst-preset.cjs
```

Superseded bytes (VOID: v1 and the first revision of this v2; verifiable so nobody authorizes them by mistake):
```void-hashes
ea24845ef191045eee32c8082e125405eb982449b9ae61f2fabf6b1d25d5455d  85530  2110aa829a1f0b7afdf7c2c054d57042b38b91f3:.github/workflows/backend.yml
cdaaa81552b6db9ded7ef3da5e40fb71d22471e0eeec10c25410c0677df6b6b0  6324  923cfbb52f1c5dea5726152d4844df347e8b77f7:docs/strategy/mig/final/tail1/patches/0000-generator-exclusions-0076-0079.patch
30e706ca53b75041fa20d4c843305c5643b3aeda8be163580f5fdaa536ab3c94  78784  923cfbb52f1c5dea5726152d4844df347e8b77f7:docs/strategy/mig/final/tail1/patches/0083-protected-change.patch
25bc5e1c4a3788b0670acef037b5cd6cf65da95ea2d142595b46987509c1e5f1  52155  923cfbb52f1c5dea5726152d4844df347e8b77f7:docs/strategy/mig/final/tail1/patches/0084-protected-change.patch
2cab5850cb904b4a07dc9c3da35d50dbb266b309d906098395c5312518b36851  197814  923cfbb52f1c5dea5726152d4844df347e8b77f7:docs/strategy/mig/final/tail1/patches/0085-cheque-b-and-system-0049-combined.patch
f68914d9bb6686750fbcb1fb2e4bb247b98ae3aa1a3ef6325edde3fa3f62ad6c  11182  562107f22809c6f522bb908a056cc80acfa9ca82:docs/strategy/mig/final/tail2/patches/0083-guard-advisory-lock.patch
923eab4c4f44de9d2f457ef5e8c6268ded4656a42abf605921f2833e8a1b856a  6946  562107f22809c6f522bb908a056cc80acfa9ca82:docs/strategy/mig/final/tail2/patches/guard-option-A-narrow-single-bigint.patch
3ea82dadf5f71f2ac2116abf9e692a9dcb57347ed336cf7629e36ff6a2d6c74e  2723  562107f22809c6f522bb908a056cc80acfa9ca82:docs/strategy/mig/final/tail2/patches/guard-option-B-docs-aligned.patch
8d27005b3f39c417be6a63830c91ad7d26344079b7a17ebbb76a381484a4b8cc  56120  2e1233cef2da0b7d1ecff3f8f692cea363de95f0:tests/unit/Hasm.Infrastructure.Tests/MigrationGuardTests.cs
1e251766377672859fc8e6c542a59eccd4e0f99e78f17d6b496f7978bfddd292  35804  2e1233cef2da0b7d1ecff3f8f692cea363de95f0:docs/MIGRATION-GUARD.md
06227655bf7ec57daa97e34b9be29984e95551f6a33f3d035c4e58f46fb643ec  33707  2e1233cef2da0b7d1ecff3f8f692cea363de95f0:src/backend/Hasm.Infrastructure/SystemDatabase/MigrationGuard.cs
4de78c8b0d9b18882eb44e470886a80dc5e9f074945edac38ef1bbc46eb67d00  58545  bf08f848ec643e1aa440646e498b259f13399192:tests/unit/Hasm.Infrastructure.Tests/MigrationGuardTests.cs
25ade224668990d89c5b782a576fd46503b0645587c110be5aa30fd4b08cd9d4  17940  5805c362dcc366024775c2647df1ada2277cf6e8:docs/strategy/mig/final/tail2/patches/0083-guard-advisory-lock-narrowed-bigint.patch
901160399fe1204848a1d596cb007fa0d1a39dea9daf6dcaad4b939772d1f0d1  35782  bf08f848ec643e1aa440646e498b259f13399192:src/backend/Hasm.Infrastructure/SystemDatabase/MigrationGuard.cs
588e3488af7196dd103bfb5d0f0148194c59fdafa238a3088879e0bb3df87d69  36389  bf08f848ec643e1aa440646e498b259f13399192:docs/MIGRATION-GUARD.md
```

## 4a. Reference only, NOT authorized here (separate guard item, Decision G; the patch below is the hardened Option A)
`dd4cc24a98a522c9cbb4eb080a4f37e87412b48b3589a1b6aac6a83f033c9794  36790  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:src/backend/Hasm.Infrastructure/SystemDatabase/MigrationGuard.cs`
`11e8ba40206caa2b50438804c380aa166157122cc48db54b40c93d5bcc1d11bf  36862  84a90b307e8dae14e0705e4bcdad5715d8aeb3f6:docs/MIGRATION-GUARD.md`
`5a94eb1550c04e94a10c3867fbfb44fe7c871cbbe41e0f7027b00527e3ba2926  22188  docs/strategy/mig/final/tail2/patches/0083-guard-advisory-lock-narrowed-bigint.patch` (the guard patch; these guard files plus `MigrationGuardTests.cs` of the `hashes` block carry the same bytes; `MigrationGuardTests.cs` cannot be applied without Decision G)

## 5. Findings carried (listed, NOT fixed here: they are text inside hashed bytes; fixing them is a byte change and needs a new request)
- **L5** (guard allows any arguments): see section 3b (addressed by the hardened Option A, not authorized).
- **L6** (inert follow-up): after a re-presentation `ChequeReadService.cs:108` lists only the 0071 log and `ChequeRegisterService.cs:138` writes the 0071 log, which 0085 then refuses; the footprint fact counts rows only. Inert today (setting SELECT-only, empty means disabled); track in the wiring slice.
- **D1** (delta review, Low, comment text): the 0085 header and DESIGN.md do not yet record that a later cheque-identity migration must rebuild register guard `f_35a92cd5` on the 0085 body.
- **D2** (delta review, Low, comment text): `ApprovedFunctionReplacements.cs:37` says `f_1f597df0` checks setting, cap and reason; the reason is enforced by CHECK `k_085240f3`.
- NOT VERIFIED by the author: the Windows-side PostgreSQL run (the Cloud run above passed), hosted CI, `ci-guard`, Windows or native behaviour (none involved), the owner's statement behind section 0, the Opus reviewers' own command runs.
