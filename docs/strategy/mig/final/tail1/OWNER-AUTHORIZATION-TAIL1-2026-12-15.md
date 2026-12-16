# (SUPERSEDED BY r9 for hashes: see `../OWNER-AUTHORIZATION-CONSOLIDATED-2026-12-15-r9.md`) Owner authorization package TAIL-1: company 0083 (migration stage persistence) and 0084 (migration evidence retention), 2026-12-15

REQUEST ONLY. Nothing here is authorized, applied or merged; nothing under `Migrations/`, `tools/schema/**`, `.github/**`, `MigrationGuard.cs` or the registry is changed on any integration branch. Prepared by the database/migration workstream on `claude/mig-tail1` (tree: `claude/mig-tail-work` head `724c1a1c93e6a06ba451fef1baebbbb812498ad0`, built on `origin/validation/r8-run-b` `ad1ea8f198dc00171863f346588b929d473dbb7a`). NOT independently reviewed in this form; NOT run on PostgreSQL.

## 1. Numbering (engineering decision for the lead to ratify; D-668 gap rule)
Stage persistence (was 0085 provisional) becomes **0083** and evidence retention (was 0086) becomes **0084** because neither depends on the owner's cheque answers; the cheque items (re-presentation B, identity) then follow as 0085 and later, whatever the owner chooses (a released identity number no longer leaves a gap). Renumbering changed only the migration header number and file names; physical names derive from the slug seed (SQL byte diff against the reviewed candidates modulo the number: identical, checked for both).

## 2. Defects found by actually compiling and running the unit suite on the candidates (not found by the earlier static reviews)
1. **MigrationGuard refuses `pg_advisory_xact_lock`** (explicitly pinned as refused in `MigrationGuardTests`); the stage design (M-1, fixed lock key) uses it. 74 unit tests failed on loading the embedded company set. Candidate fix, PROTECTED and needing the owner: `patches/0083-guard-advisory-lock.patch` adds exactly the transaction-scoped `pg_advisory_xact_lock(...)` plain call to `AllowedSystemFunctions` (session-level `pg_advisory_lock`, `_shared`, `pg_try_*`, quoted and schema-qualified forms stay refused, tests added; `docs/MIGRATION-GUARD.md` updated). Alternative: redesign the serialization without an advisory lock (needs a new design review; no singleton row exists to lock). Recommendation: accept the one-function allow-list entry (transaction-scoped, changes no data or catalog, released at commit).
2. (RESOLVED in the respin after the Opus review M1: the logical name stays `MigrationEvidenceHold`, `KnownHoldTables` lists it and the retention reader returns `attachment_hold` for an active evidence hold; the text below describes the superseded rename.) **Retention tripwire**: `RetentionService.UnknownHoldTables` fails closed (`hold_check_failed` for EVERY company) if any logical table name contains "Hold". The evidence legal-hold table `MigrationEvidenceHold` tripped it. The logical entity was renamed `MigrationEvidenceRetain` (physical names regenerated; SQL otherwise unchanged). Semantics unchanged: this flag guards migration evidence and has no relation to backup-run retention; a reviewer should confirm that no backup-retention interaction is wanted.
3. **Older generators fail `--check` once later migrations exist** (collision with names the later migrations reference): `company-0028`, `0030`, `0046`, `0067` fail already on the integration head (because of the 0076 S6 SQL) and `0073` fails once 0079 exists. They are CI steps (backend.yml). This AFFECTS THE r8 PACKAGE ITSELF: `patches/0000-generator-exclusions-0076-0079.patch` (exclusion lines for the 0076 migration in four generators, `referencedBy` support in `lib-b6-generator.cjs` and the 0079 exclusion in the 0073 generator) must be authorized together with r8. After it, every `tools/schema/company-00*.cjs --check` passes on the full chain (verified on the patched tree).
4. Test-draft fixes (unit pins and a compile error in the evidence PostgreSQL draft); pins: journal count 84, extra scratch migration `0085_extra`, `ColumnUpdates` pin 13 to 15, approved-table list.

## 3. Patches (apply in this order to the r8 tree; `git apply --check` verified sequentially on a clean `ad1ea8f19` checkout, resulting tree byte-identical to the tested tree except `backend.yml` registry lines)
`0000-generator-exclusions-0076-0079` (protected: tools/schema); `0083-protected-change` (backend.yml `--check` step, SQL, dictionary, `CompanySchema.cs` map, runtime catalog entries SELECT+INSERT on four tables and column-limited UPDATE on stage and profile request, generator); `0083-guard-advisory-lock` (protected: guard); `0083-pins-and-tests` (11 pin files, 8 unit facts, 18 PostgreSQL facts); `0084-protected-change` (check step, SQL, dictionary, map, two SELECT+INSERT tables, generator, `referencedBy` in the 0083 generator, exclusion line in the 0024 generator); `0084-pins-and-tests` (pins to 84, 5 unit facts, 12 PostgreSQL facts).

## 4. Tests executed (local, no PostgreSQL)
- Unit project `Hasm.Infrastructure.Tests` on the final tree: **6674 passed (respin; 6671 before the review fixes), 0 failed, 0 skipped** (Release; includes the 8 stage and 5 evidence schema facts, the pinned guard facts and every derivation pin).
- Integration project `Hasm.Database.IntegrationTests` compiled: 0 errors (not executed).
- All `tools/schema/company-00*.cjs --check`: pass.
- NOT RUN: any PostgreSQL fact (stage 17 PostgresFact + 1 PostgresRoleFact; evidence 10 + 2), the hosted CI, `ci-guard`, independent review of the combined package. The lead runs them via `scripts/test-pg/cloud-validate.sh` against `claude/mig-tail-work` `724c1a1c9` (its `backend.yml` carries the registry lines below; header total 3864 to 3894).

## 5. Registry request (DP-02, raise-only, NOT applied)
Add after the last chain line of the registry: `"MigrationStagePersistenceTests": 18, "MigrationEvidenceTests": 12`; header total +32 (base 3864 gives 3896; recompute from the actual base). Counts are source discovery; the lead corrects a line if execution differs.

## 6. Decisions genuinely needed from the owner (each with a recommended default)
1. Guard allow-list entry for the transaction-scoped advisory lock (section 2.1): recommended YES.
2. Authorize patches 0000 (needed for the r8 package too), 0083, 0084 by exact hash after PostgreSQL validation and independent review.
3. Unchanged open questions, all fail-closed and independent of the SQL: Q-MIG-009 profile defaults, retention periods and legal-hold semantics (nothing purges), per `../company-tail/OWNER-REQUEST-CHEQUE-AND-RETENTION-DECISIONS-2026-12-15.md`. Apply and accept stay refused by the database (D-214).

## 7. Machine-checked hashes
```hashes
cdaaa81552b6db9ded7ef3da5e40fb71d22471e0eeec10c25410c0677df6b6b0  6324  docs/strategy/mig/final/tail1/patches/0000-generator-exclusions-0076-0079.patch
f68914d9bb6686750fbcb1fb2e4bb247b98ae3aa1a3ef6325edde3fa3f62ad6c  11182  docs/strategy/mig/final/tail1/patches/0083-guard-advisory-lock.patch
0e3c3305b098e78e011d225b91733e8e95352f57dd17b3447f7365fcccbac13e  92840  docs/strategy/mig/final/tail1/patches/0083-pins-and-tests.patch
30e706ca53b75041fa20d4c843305c5643b3aeda8be163580f5fdaa536ab3c94  78784  docs/strategy/mig/final/tail1/patches/0083-protected-change.patch
eb08d0f72abe29ceee15788bee93db14f07cd33d6acee987ab5ca9cc18d259c1  69187  docs/strategy/mig/final/tail1/patches/0084-pins-and-tests.patch
b3b139893a3d29e6ac3299b495c2366e4334e52d5e8caeed46803790c3def007  51553  docs/strategy/mig/final/tail1/patches/0084-protected-change.patch
6d4fd67f7d061e548fbc7b842b15c5d7b869a37d61caed470ee9a02ebec15f1b  24736  docs/strategy/mig/final/tail1/generated/0083_company_migration_stage.sql.candidate
b78052fcc18c321aad55a5224a0db3d397b599337cac2f661f56efa2436c7ede  11599  docs/strategy/mig/final/tail1/generated/0084_company_migration_evidence.sql.candidate
6c22881673149d1c5d33883746571978deb3e955a10e4909f05aedfb4a97152c  6092  docs/strategy/mig/final/tail1/generated/CompanySchema.MigrationEvidence.cs.candidate
6b9af895a99b5cd283c49b22418bf92d7ba9205933f2d0ae453daa7ed5de40a7  13634  docs/strategy/mig/final/tail1/generated/CompanySchema.MigrationStage.cs.candidate
8be926d8ffecc522cf3b427e69b72c768fed6425779599dbeb0a807a018248c0  28879  docs/strategy/mig/final/tail1/generated/company-0083-migration-stage.cjs.candidate
bc52d7b1c18040a160e881799d47a2e09bd85edf7f99bb9fdc30991976bb64fb  14105  docs/strategy/mig/final/tail1/generated/company-0084-migration-evidence.cjs.candidate
```
