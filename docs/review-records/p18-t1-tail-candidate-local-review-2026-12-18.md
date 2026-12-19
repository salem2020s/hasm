# Independent review record: P18-T1 (TAIL / MigrationGuard merge candidate `local/preview18-candidate`)

* **Pull request:** none yet (local merge candidate `local/preview18-candidate`; first parent integration `feature/batch-1-2-cloud` @ 9dd981ce, second parent `claude/mig-guard-harden` @ dcc05fa2c162eb7b785e218fffa53219bdc0ce00; merge base 838cf953, 782 integration commits since)
* **Head SHA reviewed (full 40 characters):** cd7c48590a6da6521e44c0277cdec2db734df098
* **Reviewer context:** separate Local verification agent, Claude Opus 5.5 (model family Claude Opus), review branch `local/review-d-2026-12-17`, Agent 2 under D-679. The candidate was produced by the lead (Agent 1); I am not the author's context and wrote none of the code under review. Prompt summary (lead brief P18-T1): independent Opus review (security, accounting, migration safety) of the FULL diff `origin/feature/batch-1-2-cloud..cd7c4859` (64 files, +4570/-73): (1) the backend.yml registry conflict (705 classes / 4127 plus 18 + 14 + 24 = 708 / 4183, raise-only); (2) semantic conflicts in PermissionCatalog/PresetRoles, the CompanySchema map, CompanyRuntimePrivileges, ChequeStateMachine, RetentionService, the trigger-switch and function-replacement allow-lists and MigrationGuard, and migration numbering; (3) migration SQL safety (forward-only, minimal allow-list changes, nothing activates posting D-214 or licensing D-569, least-privilege runtime grants); (4) the lead's LOCAL EVIDENCE including one failed PostgreSQL fact, judged for flakiness; (5) whether the earlier "PG parse check NOT VERIFIED" is now covered; plus an exact sha256 list of the protected files at cd7c4859 for the owner authorization.
* **Scope read:**
  * The full name-status diff 9dd981ce..cd7c4859, and a per-file classification against the merge base 838cf953 and both parents.
  * The four new migrations in full: company `0083_company_migration_stage.sql`, `0084_company_migration_evidence.sql`, `0085_company_cheque_represent_outgoing_states.sql` and system `0049_migration_analyst_preset.sql`; and company `0071_company_cheque_register.sql` for the three replaced functions.
  * The source diffs of `PermissionCatalog.cs`, `RetentionService.cs`, `CompanyRuntimePrivileges.cs`, `CompanySchema.cs`, `ChequeStateMachine.cs`, `ApprovedFunctionReplacements.cs`, `ApprovedTriggerSwitches.cs` and `SystemDatabase/MigrationGuard.cs` (allow-list, advisory-lock rule, literal decoding in `MigrationSqlLexer`).
  * The `.github/workflows/backend.yml` diff, and the registry block recomputed from both trees.
  * The generator diffs `tools/schema/company-0024-attachments.cjs` and `company-0071-cheque-register.cjs`.
  * Every modified test hunk (unit and integration); the new `MigrationAnalystPresetTests`, and the attribute counts of the three new PostgreSQL classes.
  * `docs/evidence/migguard-harden/PG-PARSE-CHECK.md` and the before/after migration hash lists; D-659, D-660 and D-668 in `docs/DECISIONS.md`; the Q-C4 row of `docs/COORDINATION.md`; the Q-CASH status line in `docs/PHASE-3.19.md`.
* **Checks run (commands and results):**
  * **Checkout.** A read-only detached worktree at cd7c4859; `git rev-parse HEAD` printed cd7c48590a6da6521e44c0277cdec2db734df098.
  * **Merge composition.**
    * Of the 64 files, 60 are untouched by integration since the base and identical to dcc05fa2 at cd7c4859.
    * 4 were changed on both sides. For three test files (`CompanyConfigurationUnitTests.cs`, `MigrationTriggerSwitchAllowlistTests.cs` and `TrackingLedgerSchemaDerivationTests.cs`), `git merge-file` merges cleanly, and the result is byte-identical to the candidate.
    * In `backend.yml` the only conflicts are the registry header total (resolved to 4183) and the adjacent registry additions (both sides kept).
    * Integration changed none of `PermissionCatalog.cs`, `CompanySchema.cs`, `CompanyRuntimePrivileges.cs`, `ChequeStateMachine.cs`, `RetentionService.cs`, the allow-lists or `MigrationGuard.cs` since the base. So the "later catalogue / cheque work" conflicts the brief anticipated do not exist textually in these files.
  * **(1) Registry.**
    * Parsing the registry block gives 705 classes / 4127 at 9dd981ce and 708 classes / 4183 at cd7c4859, with no duplicate class.
    * The only removed line in the backend.yml diff is the old header total. So the change is raise-only: three new classes plus 6 new `--check` generator steps (system 0049, company 0083-0085).
    * Source attribute counts: `MigrationStagePersistenceTests` 17 PostgresFact + 1 PostgresRoleFact = 18; `MigrationEvidenceTests` 12 + 2 = 14; `ChequeRepresentOutgoingTests` 23 + 1 = 24. None has a theory.
    * The 18 modified integration test files keep their test-attribute and InlineData counts unchanged; their edits are count pins.
  * **(2) Numbering.**
    * The base and integration end at company 0082 / system 0048; the candidate ends at company 0085 / system 0049.
    * Neither set has a gap or a duplicate prefix.
    * The before/after migration hash lists in the evidence folder are identical (134 files), so no existing migration byte changed.
  * **(2) Function replacements.**
    * No migration other than 0071 and 0085 mentions `f_de1c4b3e`, `f_35a92cd5`, `f_a2f1151a`, `t_8fa91771` or `t_97a73d15`, so 0085 reverts no later change.
    * Diffing the three 0085 bodies against 0071:
      * the row guard is word-for-word except the final licence check, which adds the "newest cycle row of this transaction" alternative;
      * the rule function adds exactly incoming 4 to 0 and outgoing 0 to 4;
      * the consistency function keeps the old first-cycle branch and adds the cycle-chain branch.
  * **(2) Checksums.** `sha256sum` of 0049 is 0b288b1e..., equal to the `ApprovedTriggerSwitches` entry 49. `sha256sum` of 0085 is 4b80af97..., equal to all three `ApprovedFunctionReplacements` entries. The full hashes are below.
  * **(2) Catalogue.**
    * `company.migration.analyze` was already a catalogue code at 9dd981ce (PermPrereqCodes, D-639).
    * 0049 inserts exactly one role (`migration-analyst`) and one role-permission row.
    * It grants the role to nobody and does not widen Company Administrator.
    * Two existing "no preset holds a prereq code" assertions (AccessModelTests, PrivilegedAccessTests) are narrowed to exclude only `MigrationAnalystId`. They are compensated by `MigrationAnalystPresetTests`, which pins exactly one code, the Single holder, privileged, not in Company Administrator, two INSERTs only and the allow-list binding.
  * **(3) SQL safety.**
    * All four migrations are forward-only and additive, apart from the three allow-listed replacements. They contain no DROP, no seed of any setting, and no GRANT; runtime grants live in `CompanyRuntimePrivileges`.
    * The grants are least-privilege:
      * SELECT/INSERT on the new tables;
      * SELECT only on the re-presentation setting;
      * column-limited UPDATE on the stage transition columns and the profile-request decision columns only;
      * no UPDATE, DELETE or TRUNCATE anywhere else.
    * 0083 refuses every transition into Applied/Accepted, and refuses profile origin 2.
    * 0085 is default-off, because the setting table starts empty.
    * Outside the schema dictionaries and the privilege list, nothing in `src/` writes the new tables or calls the 4-argument `CanTransition`, so everything is inert. Nothing posts (D-214), and nothing touches licensing (D-569).
  * **(3) Guard change.**
    * `pg_advisory_xact_lock` is allowed only as one plain ASCII bigint literal. The `_shared`, `try_` and session forms remain refused, because the full `pg_\w+` word must be in the set.
    * Every string literal is now decoded and re-lexed, which fails closed on unknown escapes, continuation and UESCAPE.
    * The unit suite validates every embedded migration under the new guard.
  * **Generators.** `node tools/schema/<g>.cjs --check` for system-0049, company-0083, 0084, 0085, 0024 and 0071 all report a match. The 0024 and 0071 edits only exclude the later migration's files from the name-collision scan.
  * **Offline restore and unit tests.** Ran under the heavy lock: `dotnet restore src/backend/Hasm.slnx --source <local package cache>` returned exit 0. Then `dotnet test tests/unit/Hasm.Infrastructure.Tests -c Release --no-restore -nodeReuse:false -p:UseSharedCompilation=false` reported Passed 8854, Failed 0, Skipped 9 (Windows-only), Total 8863. This equals the lead's figure.
  * **Local PostgreSQL (LOCAL EVIDENCE).**
    * Command: `scripts/test-pg/local-pg-test.sh --class` with the classes MigrationStagePersistenceTests, MigrationEvidenceTests, ChequeRepresentOutgoingTests, CompanyAdminToolRoleTests, ChequeRegisterTests, SystemDatabaseTests, CompanyMigrationTests, AccessMigrationTests, RoleTests and CompanyRuntimeGrantGuardTests.
    * Result: exit 0; "LOCAL PG GATE: PASS"; 107 passed, 0 failed, 0 skipped. Executed equals the registry count per class: 18, 14, 24, 4, 14, 10, 11, 4, 5 and 3.
    * So all four migrations apply on a real disposable PostgreSQL cluster, and the 56 new facts pass.
    * A first attempt was refused by the gate (exit 2), because I had named two classes by their file names; nothing was started.
* **Findings:** 3 Low (L1-L3). No Critical, High or Medium.
  * **L1 Low, the numbering records disagree with the candidate.**
    * The candidate has company 0083 stage persistence, 0084 evidence retention and 0085 cheque fix B.
    * D-668 (the latest numbering decision) lists provisional 0083 cheque identity, 0084 cheque B, 0085 stage persistence and 0086 evidence retention. The 0049 header still says "final number per D-659 ... NOT authorized, NOT applied", and the COORDINATION Q-C4 row still says "PG parse check NOT VERIFIED".
    * Under the CLAUDE.md integration rule, numbers follow merge order, so the candidate is not wrong. But the owner hash request should name these exact numbers with a reconciling DECISIONS entry, superseding D-668's provisional tail.
    * The "NOT authorized" header text is part of the hashed bytes and will stay in merged migrations; that is cosmetic.
    * Follow-up: the lead's docs PR.
  * **L2 Low, the PG parse check stays NOT VERIFIED.**
    * The migrations applying on real PostgreSQL does NOT cover it. None of the four new migrations uses E'', U&'', continuation or UESCAPE literals, so applying them never compares the guard's `DecodeLiteral` with PostgreSQL's reading of adversarial literals. That is what `PG-PARSE-CHECK.md` is for.
    * The guard is fail-closed (unknown escapes, NUL, surrogates and continuation are refused), and every migration is still reviewed by exact hash, so the residual risk is a stricter-than-needed or exotic-escape gap only.
    * Follow-up: run the script through a sanctioned disposable-cluster path (owner machine or a Cloud wrapper extension), and record the result in that file.
  * **L3 Low, an intermittent failure of `CompanyAdminToolRoleTests.Business_streams_are_verified_and_anchored_through_the_runtime_role_by_the_tool`.**
    * The lead reports 1 failure in a 60-class run. It passed in isolated reruns on the candidate and on integration, and it passed in my 10-class run (4/4).
    * The candidate changes that test file only in migration-count pins (82 to 85). Nothing in the diff touches the admin tool, the audit trail or the runtime grant path the fact exercises, so the failure is unlikely to be caused by the merge.
    * Probable cause is load or timing in the subprocess-based audit-verify/anchor under parallel load. The root cause is not established (I did not read the lead's failure log).
    * Follow-up: track it as a flake. The exact-head hosted PostgreSQL run must pass it.
  * **Observations (not findings).**
    * The outgoing Portfolio-to-Returned edge (Q-CASH-006, ACCEPTED-CONDITIONAL per PHASE-3.19) is allowed by the replaced SQL rule function without a setting, unlike re-presentation. It is inert: no writer exists, and the 3-argument C# machine keeps today's meaning.
    * No text in the diff tried to direct this review.
* **Blocker or High findings open:** none
* **NOT VERIFIED:** the items below.
  * The lead's full 60-class / 410-test PostgreSQL run; I reran 10 classes (107 tests).
  * The Release build of the whole solution: only the unit-test project build was run, in Release.
  * `PG-PARSE-CHECK.md` (L2).
  * The root cause of the L3 flake.
  * Hosted CI on this SHA: no PR exists yet.
  * Cloud `cloud-validate.sh` FULL SUITE on this SHA.
  * The owner's exact-hash authorization: none exists yet for these files; this record only lists the hashes.
* **Verdict:** approve

## Protected and authorization-relevant files at cd7c48590a6da6521e44c0277cdec2db734df098 (sha256 of the file content)

No file under `tools/verify/**`, `.github/workflows/verification.yml`, `.github/required-checks.json`, CODEOWNERS, `CLAUDE.md` or `docs/CLAUDE-OPERATIONS-REFERENCE.md` is changed.

* `e720da24bc29d5938419a69c85190873dd8effa3818d9e3ea8e85cfc68f57346  .github/workflows/backend.yml` (registry raise-only under DP-02, plus 6 new generator `--check` steps)
* `0b288b1ebbe1ea33a98082f72be0e6d348c2231714c88c947cbb73a491316a43  src/backend/Hasm.Infrastructure/SystemDatabase/Migrations/0049_migration_analyst_preset.sql`
* `6d4fd67f7d061e548fbc7b842b15c5d7b869a37d61caed470ee9a02ebec15f1b  src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/0083_company_migration_stage.sql`
* `359d27818c9f97025f054ba5a2b9107d5301ff07f7aca96902c355f2645b73db  src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/0084_company_migration_evidence.sql`
* `4b80af97a8daccc4c01fddcf29b389b68218db8fc3198a4640e68c946301f72a  src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/0085_company_cheque_represent_outgoing_states.sql`
* `d433751eef970ac8ba662a9ad4a61b9b7cb1125dd97e005b22541227e0be0c58  src/backend/Hasm.Infrastructure/SystemDatabase/MigrationGuard.cs`
* `bc5610e53e59ce19f79c473e6ac9944a078665fc5aaef50b1bf55b96be1a95ae  src/backend/Hasm.Infrastructure/MigrationSafety/ApprovedTriggerSwitches.cs`
* `d9bb05d520e2f93798ef50b49ac509f5df4e59cbed06e60ddedfc0de59df1bba  src/backend/Hasm.Infrastructure/MigrationSafety/ApprovedFunctionReplacements.cs`
* `efd65dff09a6e8462fd651a75ff8a311d06779f3fa0ce60147da61afab2bcbc5  src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs` (preset role, D-254)
* `ef59f5834155eece84870ba6faed577010e7786b0269fe281d1f04209ebb529e  src/backend/Hasm.Infrastructure/CompanyDatabase/CompanyRuntimePrivileges.cs` (runtime grants)
* Generators of the migrations:
  * `eb3c92d01aea14aea05ad7abc8ecc7423779cca5368b4309698f6ffb539e1ba2  tools/schema/system-0049-migration-analyst-preset.cjs`
  * `8be926d8ffecc522cf3b427e69b72c768fed6425779599dbeb0a807a018248c0  tools/schema/company-0083-migration-stage.cjs`
  * `44d1aedfb622539737baadb73f98e9bf292dbd84dc021a7374970f4b5e2deb00  tools/schema/company-0084-migration-evidence.cjs`
  * `bda73018074046761df25d969cae706e979eebf726fb577b6a7de439b82579ae  tools/schema/company-0085-cheque-represent-outgoing-states.cjs`
  * `ee3c1ed8d92a349decebfeda14ad0bc2c96efca7f45150e3e66f600ce27cc270  tools/schema/company-0024-attachments.cjs`
  * `c76e8338d85a0fde93b08c1b9b3717206d060c3e44218acd8d0f18d473f52567  tools/schema/company-0071-cheque-register.cjs`
* Schema dictionaries:
  * `562b89295ed5409ba2cb894d5a7c87f8e1e5bd81fd71fbd2476805be53619a53  src/backend/Hasm.Infrastructure/CompanyDatabase/CompanySchema.cs`
  * `6b9af895a99b5cd283c49b22418bf92d7ba9205933f2d0ae453daa7ed5de40a7  src/backend/Hasm.Infrastructure/CompanyDatabase/CompanySchema.MigrationStage.cs`
  * `6c22881673149d1c5d33883746571978deb3e955a10e4909f05aedfb4a97152c  src/backend/Hasm.Infrastructure/CompanyDatabase/CompanySchema.MigrationEvidence.cs`
  * `19bc95a2f8cd52ee6e22fba65ee5453ea94b7ada8552d32ca30906db190eb25c  src/backend/Hasm.Infrastructure/CompanyDatabase/CompanySchema.ChequeRepresentOutgoing.cs`

## Conditions before a merge to main
The owner's exact-hash authorization must cover the migrations, the allow-list and guard files, and the backend.yml generator steps listed above, at these exact bytes; any change voids it. The candidate must then pass exact-head hosted CI and the Cloud `cloud-validate.sh` full suite.

## Design fidelity
No UI effect: migrations, guard, backend schema dictionaries, workflow registry and tests only.
