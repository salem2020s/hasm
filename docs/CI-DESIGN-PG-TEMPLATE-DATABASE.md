# Design: template databases for the PostgreSQL integration suite (design only, NOT implemented)

Status: PROPOSAL for independent review. This document changes no test, no product code, no workflow, no registry and no expected count. It follows backlog D-4 and `docs/CI-PROFILE-PG-SUITE-2026-12-09.md` (PR 664, branch `feature/d4-pg-suite-profiling`; that file is not yet on `main`, so its figures are quoted here with that source). Line references are to `origin/main` at the time of writing.

Evidence labels: **MEASURED** (taken from the profile or read from code in this document), **NOT VERIFIED** (an estimate or a PostgreSQL behaviour that the plan in section 13 must demonstrate before it is relied on). Nothing was measured by this PR (no run on the isolated cluster was made; the profile's numbers are reused).

## 1. Goal and what must not change

Cut the fixed per-test cost (system database initialisation, company provisioning with 63 company migrations, then the per-class seed) by cloning a pre-built, blank, fully migrated database with `CREATE DATABASE ... TEMPLATE`, while the tests keep exercising what they exercise today: the product's own migration runner checks, identity binding, access restriction and mapping verification, and the safety chain (cluster identity gate, loopback, acknowledgement, prefix-only drops).

Non-goals: changing what any test asserts; removing or weakening any test, expected count, workflow job or gate; touching production code paths outside a small, internal, fail-closed seam (section 4).

## 2. What is shared and what is per test today (MEASURED, code)

| Step | Where | Per test? |
|---|---|---|
| Random system database name `hasm_test_<24 hex>` | `PostgresFactAttribute.cs:81` (`DatabaseName`), `NewTestDatabaseName` | per test instance (xunit creates one instance per test) |
| Options (loopback, ack, `AllowInsecureTransport`) | `PostgresTestBase.InitializeAsync` | per test, cheap |
| Cluster identity proof (read-only queries, cached by connection string) | `PostgresClusterIdentity.Verify` (cache `Cache`) | shared per process |
| Fresh `AuditKeys` (`InMemoryAuditKeyRing`, random 32-byte key) and `AuditCheckpoints` (in-memory) | `IdentityDatabaseTests.cs:33-34` and ctor | per test |
| System database create + all system migrations (44 scripts) | `IdentityTestBase.Start` (`IdentityDatabaseTests.cs:44`) -> `SystemDatabaseInitializer.InitializeAsync` (`SystemDatabaseInitializer.cs:30`, then `MigrationRunner.ApplyAsync`) | per test |
| Company registration (random physical name through `NewTestName`, `PostgresFactAttribute.cs:115`) | `StartCompanies` (`PostgresRoleSupport.cs:70`), `RegisterPendingAsync` | per test (and per extra company) |
| Company database create + 63 company migrations + identity bind + `REVOKE ... FROM PUBLIC` + mapping check + state Ready | `ReadyCompany` (`PostgresRoleSupport.cs:104`) -> `CompanyProvisioner.ProvisionAsync` (`CompanyProvisioner.cs:164` EnsureDatabase, `:99` BindIdentity, `:102` RestrictAccess) | per test (per company) |
| Per-class seed through the services, e.g. RBAC, warehouses, fiscal year, units, items | `ConfigurationTestBase.Prepare` (`CompanyConfigurationTests.cs:47`), `WarehouseAccessTestBase.PrepareWarehouses` (`WarehouseAccessTests.cs:20`), `StockTestBase.Prepare` (`StockDocumentTests.cs:32`), `CostingTestBase.PrepareCosting` | per test; every row is written through the services with the test's own audit keys, clock and checkpoint store |
| Drop of every generated database through `TestDatabaseDrop`/`DatabaseDrop` (autovacuum-safe), pool clear | `PostgresTestBase.DisposeAsync` (`:125`), `CompanyRuntimeTestBase.DisposeAsync` (`PostgresRoleSupport.cs:168`) | per test |
| Cluster, roles (`hasm_test_admin` CREATEDB NOSUPERUSER, `hasm_test_roleadmin` CREATEROLE), identity marker database | `scripts/test-pg/new-test-cluster.sh:72-73`, `backend.yml` role step (CI `postgres:16` service per shard, line 146) | per cluster / per shard |

Nothing is shared between tests except the cluster, the process-wide identity cache and the assembly environment defaults (`TestAssemblyDefaults.cs:13`: identity key ring directory, `AllowOverprivilegedSystemRuntime`).

## 3. Honest cost split and a correction of the profile's estimate

The profile reports (MEASURED, loaded 4-core machine, use ratios only): median test 5.05 s; a bare provisioning test (system DB + one company, no seed) 0.4 to 1.7 s; a `Prepare()`-only test 4.4 to 6.4 s; "fixed cost about 4 s of the 5 s median, roughly 80 percent". The profile's option 1 estimated "up to about 60 to 70 percent of suite time" for templating (NOT VERIFIED).

This design corrects that: the 4 s is **two** costs and a template only removes the first.

* **A. Provisioning (system init + company migrations + bind)**: 0.4 to 1.7 s per test on the profile's bare-provisioning measurement, i.e. at most about 10 to 35 percent of a 5 s test. This is what a blank-schema template removes (Tier 1, section 4).
* **B. Seed through the services (`Prepare`, roughly the remaining 2.5 to 4 s, derived by subtraction, NOT VERIFIED)**: about the larger part of the 4 s. It cannot be cloned safely as a blank template because the rows are audit-chained and signed with per-test in-memory keys whose checkpoints live outside the database (section 9). Removing B needs a Tier 2 design (seeded per-base-class templates plus snapshot of key ring and checkpoints) that changes test semantics; it is specified as an optional second phase, gated on Tier 1 results and on an owner decision.

Expected gain, stated honestly: Tier 1 alone, about 10 to 35 percent of per-test time on the loaded machine (NOT VERIFIED; the split of A across system init, company migrations and drop is not measured, section 13 measures it); Tier 2, potentially most of B, NOT VERIFIED and NOT recommended before Tier 1 is measured. The three single-test sweeps (~10 percent of the sum, serial tail) are unaffected by either tier.

## 4. Tier 1 design: blank migrated templates, cloned through the product path

### 4.1 Principle

Clone only the **migration output** (an empty, migrated schema), and run every other step of the product exactly as today. The product's `MigrationRunner.ApplyAsync` already re-validates a database: it takes the advisory lock, reads the journal, aborts when a stored checksum differs from the script's (`MigrationRunner.cs:63`) or when the database holds an unknown migration, applies only the missing scripts, and runs `EnsureNoSwitchedOffAsync` at the end. Running it on a clone therefore turns "the template is stale or wrong" into either a correct incremental migration or a loud failure, never a silent drift.

### 4.2 Two templates

1. **System template**: a database named `hasm_test_tpl_sys_<key12>` holding the output of `SystemDatabaseInitializer.InitializeAsync` for the embedded system scripts (44 today), no rows other than seeds written by migrations.
2. **Company template**: `hasm_test_tpl_co_<key12>` holding the output of `MigrationRunner.ApplyAsync(MigrationScript.LoadEmbeddedCompany())` (63 today) on an empty database, **before** `BindIdentityAsync`, so the identity table is empty (`CompanyProvisioner.cs:99` binds the company id; that stays per test).

`<key12>` is the first 12 hex characters of SHA-256 over the ordered list of `(version, name, Checksum)` of the script set plus a template-format version constant (`MigrationScript.Checksum`, `MigrationScript.cs:24`, is already a normalised SHA-256) plus the server major version. The names carry the disposable prefix `hasm_test_`, so the cluster identity gate (`PostgresClusterIdentity.cs:56`: every database is built-in or prefixed) and `TestDatabaseDrop` accept them.

### 4.3 Seam (smallest possible, internal, fail-closed)

Today the tests call the product classes directly. The seam replaces ONLY the "create database and apply scripts" step, and only for the two shared base paths:

* `SystemDatabaseInitializer` gets an `internal Func<string name, CancellationToken, Task<bool>>? CreateFromTemplate { get; init; }` used in place of the `CREATE DATABASE` in `EnsureDatabaseAsync` (`SystemDatabaseInitializer.cs:50`); the `REVOKE ALL ... FROM PUBLIC` (`:54`) and the whole `MigrationRunner.ApplyAsync` still run afterwards.
* `CompanyProvisioner` gets the same kind of hook replacing `EnsureDatabaseAsync` (`CompanyProvisioner.cs:164`). The existing "pre-existing database must be ours" check (`EnsureOwnedByCompanyAsync`, which refuses a database that has relations but no identity row, `:218`) is bypassed ONLY for a database the hook itself just created in this call; `BindIdentity`, `RestrictAccess`, `VerifyMapping` and `CompleteProvisioning` run unchanged.
* The hook is `null` by default in product code (no production behaviour change, no new public API; `InternalsVisibleTo` for the test assembly already exists, as the existing `AfterStep` seam shows, `CompanyProvisioner.cs:52`). Only `IdentityTestBase.Start` and `CompanyRuntimeTestBase.ReadyCompany` set it, and only when `scripts` is null and `CompanyScripts` is null (the default script set).

The product binaries (`Hasm.Admin`, API) never see the hook. A reviewer must confirm that by search (the only setter sites are the two test bases).

### 4.4 Template build (once per run, race-free)

* Process-wide `Lazy<Task>` (one build per test process) plus a cluster-wide `pg_advisory_lock` on a constant key taken on the maintenance database, so two test processes (a developer running two assemblies, or `dotnet test` with several hosts) cannot build the same template twice.
* Under the lock: if `hasm_test_tpl_*_<key12>` already exists AND carries the "ready" database comment (set last, see below), reuse it. Otherwise build under a temporary name `hasm_test_tplb_<random>`, run the real initialiser/migrator on it, assert the journal row count and the zero-switched-off-trigger check, set the comment `hasm-test-template/<kind>/<key12>/ready`, close and clear all pooled connections to it, then `ALTER DATABASE ... RENAME TO` the final name. Rename needs no other session and is atomic in the catalog: a half-built template never appears under the final name.
* A leftover `hasm_test_tplb_*` (killed run) or a template of an older key is dropped by the next build through `TestDatabaseDrop` (prefix-checked). On the disposable clusters (CI service, `run-isolated.sh`) the whole cluster is destroyed anyway; the standing 5433 cluster is cleaned by key.
* Build cost: one system init and one company provisioning per test process (CI: per shard, four times per run), about 1 to 2 s each (the profile's bare-provisioning figure), negligible against the saving.

### 4.5 Clone

`CREATE DATABASE "<name>" TEMPLATE "<tpl>"` (name quoted as the product does). On PostgreSQL 15+ add `STRATEGY = WAL_LOG` (no checkpoints; PostgreSQL 16 is the CI version, `backend.yml:146`; the default on 15+ is already WAL_LOG, the explicit clause only guards against a changed default and must fall back to the plain statement on `42601` for older servers). The older FILE_COPY strategy forces two checkpoints per clone, which would erase the gain (NOT VERIFIED, measured in section 13).

What a clone does NOT carry, and what the existing steps restore (PostgreSQL behaviour per the documentation, NOT VERIFIED until the canary of section 12 passes): the database ACL (`datacl`: a clone gets the default ACL, and `PUBLIC` receives CONNECT/TEMPORARY, which `REVOKE ALL ... FROM PUBLIC` removes: `SystemDatabaseInitializer.cs:54`, `CompanyProvisioner.cs:102`), the database comment, per-database `ALTER DATABASE ... SET` settings, and the owner (the cloning account). The company runtime role, its `GRANT CONNECT` and credentials are cluster objects created by the later product step in the role-requiring suites (section 6), unchanged.

## 5. Invalidation

* Key change = new template under a new name; the old one is dropped lazily. A migration added, edited or removed, a different script set, a template-format version bump or a different server major changes the key. No manual step.
* Stale-by-key is impossible; stale-by-content (a template whose content no longer matches the key) is detected by the product runner on every clone (journal checksum comparison, `MigrationRunner.cs:63`) and by the canary (section 12). A mismatch there is a failure of the template build, not a silent fallback.
* A test that passes its own script list (old schema, extra migration: `CompanyScripts`, `WithExtra`, `Extra("0064_extra.sql")` in `CompanyProvisioningTests.cs`) gets a different key, so it never sees the default template and keeps the full path (or its own cached template if ever wanted).

## 6. Cluster-level objects (databases do not carry them)

MEASURED by search: the company and system migrations contain no `CREATE ROLE` and no `CREATE EXTENSION` (grep over both `Migrations` directories returned nothing). `gen_random_uuid()` appears only as column `DEFAULT`s (27 occurrences), not in a seed `INSERT`; seed rows use constants. Therefore:

* Roles: `hasm_test_admin` (CREATEDB, owner of every clone) and `hasm_test_roleadmin` exist per cluster, created by `new-test-cluster.sh:72-73` and the `backend.yml` role step; the 32 suites with `RolesRequired => true` create `hasm_rt_<hash>` runtime roles through the product's grant step after provisioning (`CompanyRuntimeRole.NameFor` derives the role name from the database name, so clones get distinct roles). Nothing is cloned; nothing changes.
* The template must be owned by the account that clones (`CREATE DATABASE ... TEMPLATE` requires ownership of the source or superuser; the test clusters have no superuser by design). Template and clones share the account `hasm_test_admin`. In CI the service runs with `ci_bootstrap` superuser only for setup; the test account owns the databases it creates.
* Extensions: none are used; if one is ever added, extension objects live in the database and are cloned, but the extension package must exist in the cluster (it does, same cluster). Add to the key (server version is already in it).
* Cluster-wide settings (`max_connections` 200 locally, default 100 on the CI service) are unchanged.

## 7. Connection and lock constraints

* `CREATE DATABASE ... TEMPLATE` fails with 55006 ("source database is being accessed by other users") when any session is connected to the source. Rule: no test and no tool ever connects to a template. The builder closes and `ClearPool`s before the rename; the canary (section 12) compares a CLONE, never the template.
* An autovacuum worker may connect to a freshly built template and trigger a transient 55006 (the same class of problem that `DatabaseDrop` handles for DROP, `TestDatabaseDrop.cs` comment, PR 241). Mitigations: `ALTER DATABASE <tpl> WITH ALLOW_CONNECTIONS false` after the build (does not block cloning; clone retains the setting only as the template's own attribute: the cloning step must reset `ALLOW_CONNECTIONS true` on the clone, or the template attribute check in the canary will catch it; NOT VERIFIED whether the flag is inherited, hence a canary assertion on `datallowconn` of a clone), `VACUUM (ANALYZE)` is NOT run on the template, and a bounded retry (the product's `BoundedWait`, about 10 attempts, 300 ms) for 55006. When the retries are exhausted the clone step throws a distinct exception and the test base falls back to the full path (section 8).
* Concurrent clones of one template are allowed by PostgreSQL (every `CREATE DATABASE` from `template1` is such a clone); a clone takes a short lock on the source database object, not an exclusive one (NOT VERIFIED, covered by the stress test in section 12).
* `max_connections`: the clone itself uses one maintenance connection, as the existing `CREATE DATABASE` does; no extra steady-state connection is added. Pool usage is unchanged (`NpgsqlConnection.ClearAllPools` in `DisposeAsync`).
* The advisory locks used by tests that assert lock counts (`pg_locks` queries in `MigrationAdminRefusalTests.cs:34`, `NonSuperuserMigrationAccountTests.cs:191`, `CommercialDirectOutboundTests.cs:512,616`, `CommercialSeparateOutboundTests.cs:340`) are scoped to `current_database()`; the template build lock is taken on the maintenance database, so those counts are unaffected. Those classes stay on the full path anyway (section 8).

## 8. Tests that must keep full provisioning

The rule is structural: a class keeps the full product path automatically when it constructs the product classes itself, because the seam is set only by the two base classes. Source files that construct `CompanyProvisioner`, `SystemDatabaseInitializer`, `MigrationRunner` or `CompanyMigrator` themselves, or that belong to the backup/restore collection (50 files by search; some hold several classes and the split is per class during implementation, not per file):

* Provisioning and migration: `CompanyProvisioningTests`, `SystemDatabaseTests`, `MigrationAdminRefusalTests`, `MigrationGuardPostCheckTests`, `NonSuperuserMigrationAccountTests`, `PostgresPreflightProbeTests`, `OldSchemaRestoreDrillTests`, `PlanExecutionMigrationCompatibilityTests`, `PlanExecutionCatalogTests`, `ExpiryCorrectionDrillTests`, `TrackingLedgerRuntimeAndDrillTests`, `TrackingAcknowledgementTests`, `TrackingReassignmentTests`, `TrackingReconciliationTests`, `StocktakeTrackingCountTests`, `ReversalBeforeOriginalTests`, `RevenueRecognitionRecordTests`, `IssueLineRecordSchemaTests`, `PurchaseFoundationTests`, `CommercialIssueCounterTests`, `AccountingEventRecordLateLinkTests`, `ApprovalPolicyDuplicateTests`, `ExecutionIntegrityTests`, `WarehouseTests`, `FiscalTests`, `ChartTests`, `BranchTests`, `StockPeriodGuardTests`, and the migration tests inside `CompanyConfigurationTests.cs` (`A_company_provisioned_before_this_phase_upgrades_and_keeps_its_data` and `CompanyConfigurationMigrationTests`, which assert the journal count `63L` and the applied-version list).
* Backup, restore, replication, drop (all in `CompanyBackupSerialCollection`): `CompanyBackupServiceTests`, `BackupRunTests`, `BackupAcceptanceEvidenceTests`, `BackupReplicaCopyTests`, `BackupReplicaVerifyTests`, `BackupReplicationTests`, `BackupRetentionTests`, `ReplicaRetentionPlanTests`, `EncryptedBackupTests`, `CompanyRestoreIsolationTests`, `PhysicalNamingAcceptanceTests`, `DatabaseDropAutovacuumTests`.
* Runtime, role and system-runtime isolation: `CompanyRuntimeTests`, `CompanyRuntimeIsolationTests`, `CashPresetRolesTests`, `CommercialDocumentCloserPresetTests`, `AuditChainTests`, `AccessDatabaseTests`, `AuthApiTests`, `MfaApiTests`, `MfaStepUpApiTests`.

Everything else (the large service and API suites that only need "a ready company") uses the template path. In addition, a **full-path sentinel**: at least one test per default-script-set base (for example the unchanged `CompanyProvisioningTests` full run) exercises provisioning on the real path in the same run, so the real path is never untested.

Interaction with database-listing tests: `BackupAcceptanceEvidenceTests.cs:99`, `EncryptedBackupTests.cs:103` and `CompanyRestoreIsolationTests.cs:120` compare `pg_database` before and after a refused operation (`SetEquals`), and `CompanyRestoreIsolationTests` lists names with the prefix. A stable pair of templates is a constant in both snapshots and does not break set equality, but the templates must be built before the first such snapshot: build them eagerly in the assembly fixture (collection-independent, first use or `ModuleInitializer`-time guard), never lazily in the middle of such a test. The list-with-prefix assertion in `CompanyRestoreIsolationTests` must be reviewed line by line during implementation (a literal expected list would need to exclude `hasm_test_tpl_*`); this is an open implementation item, not a claim.

## 9. Per-test uniqueness, audit anchoring and the seed (why Tier 1 stops at the blank schema)

* **Company identity**: the identity row is written per test by `BindIdentityAsync` (`CompanyProvisioner.cs:99`) from the registry record (random GUID, random opaque physical name through `NewTestName`); the template has an empty identity table (asserted by the canary). Two clones of the same template therefore carry different identities exactly as two fresh databases do.
* **System registry**: the system template is built before any company is registered; the `companies` registry is empty in the template (asserted). Each test still gets its own system database name and its own registry rows.
* **Seed constants**: because seeds are constants, not random, two clones have identical seed rows. Cross-company isolation tests that hand a foreign company's id to this company (`WarehouseAccessTests` "scope_not_verifiable" with a foreign warehouse) use ids created by services after provisioning (random GUID defaults), not seed ids; the canary lists every seeded row and its key columns so a seed that ever becomes random-id-sensitive is visible. A **mutation proof** (section 12) also covers a cross-company leak.
* **Audit anchoring**: company audit rows are written by the services under per-test keys and an in-memory checkpoint store (`IdentityDatabaseTests.cs:33-34`). The blank template contains no audit rows beyond what migrations write (the canary asserts the audit table is empty and, if a genesis row ever exists, that its chain id is not copied across clones). This is why a **seeded** template (Tier 2) is a different problem: the rows would be signed by a key ring and anchored in a checkpoint store that exist only in the creating process's memory, and the identity re-tagging machinery (`RetagAllUsersAsync`, `IdentityDatabaseTests.cs`) shows how tied user rows are to the ring. Tier 2 must therefore (a) use one deterministic per-process key ring and clock for the seed, (b) snapshot and restore the checkpoint store with the clone, and (c) be limited to read-mostly bases. It is out of scope of the first implementation.

## 10. Parallelism

xunit 2.9.3 runs test classes (collections) in parallel by default; the profile measured about 3.6 effective workers on 4 cores; there is no assembly-level `DisableTestParallelization` (search found none), and the backup classes serialise only among themselves through `CompanyBackupSerialCollection`. With templates:

* Many clones from the same template run concurrently (section 7).
* The build runs once per process behind `Lazy<Task>` and the cross-process advisory lock; test classes that start first simply await it (one-time cost of about 1 to 2 s plus the build).
* CI has four shards with their own service containers (`backend.yml`, `pg-shard`): each shard builds its own two templates; a template is never shared across containers, so there is no cross-shard state.
* Disk: a company database after 63 migrations is small (size NOT VERIFIED, measured in section 13); WAL_LOG clones write about that much WAL each, which matters on CI where `fsync` is on (the local clusters set `fsync = off`, `new-test-cluster.sh:59`, so local measurements understate the CI cost; the plan must measure with CI-like settings).

## 11. Failure modes and fail-closed fallback

Principle: **a template problem never makes a test pass or fail for a reason other than the code under test; it makes the test use today's path, and the run says so.**

| Failure | Behaviour |
|---|---|
| Template build fails (migration error, switched-off trigger, journal count wrong) | The build throws; every test of that process falls back to the full path for this run and a single `warning`-level line goes to the test output; an env switch makes the build failure a hard failure instead (set in CI once the canary is proven, see section 14). A real migration bug still fails the full-path tests exactly as today. |
| 55006 on clone after bounded retries | That test falls back to the full path (a clone attempt that failed leaves no database: `DROP IF EXISTS` through `TestDatabaseDrop` first). |
| Clone succeeds but `MigrationRunner.ApplyAsync` reports a checksum mismatch or an unknown migration | Not a fallback: it is a template-stale failure and fails the test with the product's own message (stale content can only come from a bug in the key, and the canary also fails). |
| Kill switch `HASM_TEST_PG_TEMPLATES=0` | Full path everywhere (the exact behaviour of `main` today); used by developers and as the first step if a CI incident is suspected. Absent or any other value = templates on. |
| Template named like a leftover of an older build | Dropped by key logic through `TestDatabaseDrop` (prefix guard stays; it can never drop a database without the disposable prefix). |
| Cluster identity gate | Unchanged and evaluated before any template step; templates carry the prefix, so `PostgresClusterIdentity.Decide` still returns null, and a standing development cluster still fails the gate before anything is created. |

The product code is never weakened: the seam can only replace `CREATE DATABASE` by `CREATE DATABASE ... TEMPLATE`, and the product's checks that follow still run.

## 12. How correctness is proven

1. **Catalog-and-journal canary** (a new PostgreSQL test class, `TemplateCloneEquivalenceTests`): provision company A through the full product path and company B through the template path in the same test; compare (a) the migration journal rows (version, name, checksum; `applied_at` excluded), (b) a normalised catalog digest: tables, columns with types, defaults, nullability, constraints, indexes, sequences' definitions (not last values), functions (`pg_get_functiondef`), triggers with `tgenabled` and bound function, event triggers, views, policies, comments, and grants/ACL of every relation, (c) database-level facts: owner, encoding, collation, `datacl` (no PUBLIC entry), `datallowconn`, comment absent, (d) row digests of every seed table, (e) identity table: exactly one row, own company id, and the template itself has zero rows. The same for the system database (registry empty, journal equal, role/permission catalog seed equal). The digest helper can reuse the pattern of `Digest` in `BackupAcceptanceEvidenceTests.cs:110` (catalog-and-content digest).
2. **Mutation proof** (test-only, run by the implementer and recorded in the review record, not committed as a weakened test): (a) corrupt the template (add a column, disable a trigger, change one journal checksum) and show the canary fails and `MigrationRunner` refuses the clone; (b) drop a migration from the key input and show a different key is produced; (c) skip `REVOKE ... FROM PUBLIC` after cloning and show the existing `CompanyProvisioningTests` ACL assertion (`aclexplode ... grantee=0`, line 364) and the canary fail; (d) skip `BindIdentity` and show `VerifyMapping` fails; (e) clone one company and leak a second company's identity and show the existing company-isolation tests fail.
3. **Whole-suite equivalence run**: the same commit run with `HASM_TEST_PG_TEMPLATES=0` and with templates on gives the same per-class counts and pass/fail (the per-class registry check `pg-trx-check.js` / `pg-shard.js`, "found 2753; expected 2753", is the existing proof that no test was lost).
4. **Concurrency stress** (implementer evidence): 200 concurrent clones from one template with the 4-worker xunit settings, zero 55006 after retry, zero catalog differences.
5. Independent full-diff review by a separate agent; this is provisioning and migration safety, so the review is the complex-security-review class (Opus-class review is justified by the model policy in `CLAUDE.md`).

## 13. Expected gain and measurement plan (NOT VERIFIED until run)

Baseline to beat (profile, MEASURED but on a loaded 4-core machine, ratios only): 2809 tests, sum 19046 s, wall 5263 s; CI single-sample from `docs/CI-BASELINE.md` section 2: `postgres-integration` test step 25.3 min (now four shards).

Plan, all on the isolated cluster only (`scripts/test-pg/run-isolated.sh <worktree> --build`, never 5432, never the standing 5433 cluster, never committed code):

1. **Breakdown before any design is built** (answers the A/B split of section 3): in a throwaway prototype branch that is NOT pushed, add Stopwatch timers around `SystemDatabaseInitializer.InitializeAsync`, `ProvisionAsync`, the `Prepare()` remainder and `DisposeAsync` and run three filtered classes (`CostFlowSnapshotTests`, `AuthApiTests`, `CompanyProvisioningTests`) on a quiet machine with `HASM_ISO_WORKERS=1`; report the median per step.
2. **Clone cost**: time `CREATE DATABASE ... TEMPLATE` (default and `STRATEGY = WAL_LOG`, `FILE_COPY`) for the system and company template, with `fsync = on` and `off`, and the template sizes, to confirm clone time against the provisioning time it replaces. Expectation to test: clone well under 100 ms with WAL_LOG on a small database (NOT VERIFIED).
3. **Prototype run**: Tier 1 on the full suite, wall and sum of durations, compared with the baseline run on the same machine, same load, same commit (three runs each, median), and one CI-equivalent run with `fsync = on`.
4. Acceptance threshold for proceeding to implementation: per-test fixed cost reduced by at least the A share measured in step 1 minus clone cost, and the suite wall time reduced by at least 10 percent in the CI-like run. Below that, the complexity is not justified and the work stops with this document and the measurement recorded.

Nothing in this PR was measured; every figure labelled estimate above remains NOT VERIFIED.

## 14. Changes that touch protected files (owner instruction requested once)

Product and test code changes are not protected: the internal seam in `src/backend/Hasm.Infrastructure/...` and the test-base changes under `tests/integration/Hasm.Database.IntegrationTests`. The following ARE protected or registry-bound and need the recorded explicit owner instruction, requested once, consolidated:

1. `.github/workflows/backend.yml` (protected workflow): the per-class expected-count registry (currently "2753 tests") must gain the new canary class(es) (`TemplateCloneEquivalenceTests` and any template-lifecycle/stress class); raising expected counts and adding tests are normal changes under `CLAUDE.md`, but the file is in the owner-approval list for workflow changes. If the implementation sets `HASM_TEST_PG_TEMPLATES` or the hard-fail switch in the workflow, that is a second change in the same file.
2. `tools/verify/**` and `.github/required-checks.json`: expected to be UNCHANGED (the shard and registry tools read the registry from `backend.yml`; the required check names do not change). If the registry change in (1) needs a `pg-shard.js` change, that is `tools/verify/**` (protected) and is asked in the same instruction.
3. Nothing is removed, skipped or lowered; no test is moved out of the PostgreSQL job.

No change to `CLAUDE.md`, `docs/CLAUDE-OPERATIONS-REFERENCE.md`, CODEOWNERS, the secret-scan allow-list or the policy JSON is needed.

## 15. Implementation slices (after this design is reviewed and the section 13 threshold is met)

1. Measurement prototype (not merged) and decision record.
2. Template library and kill switch in the test assembly only (builder, key, clone, retry, fallback), with its unit tests (pure key computation, no database).
3. The two internal seams in product code plus tests proving the default (`null` hook) path is unchanged.
4. Wire `IdentityTestBase.Start` and `CompanyRuntimeTestBase.ReadyCompany` (default-script-set only); canary class and mutation-proof record; registry count change (needs the owner instruction of section 14).
5. Optional Tier 2 per read-mostly base class, only after an owner decision on per-process audit keys.

## 16. Open questions and NOT VERIFIED items

* The A/B split and every gain figure (sections 3 and 13).
* Whether `datallowconn`, `datacl` and database comments behave as stated for clones on PostgreSQL 16 (the canary decides).
* Concurrent clone behaviour and the autovacuum interaction under 3.6-way parallelism.
* `fsync = on` clone cost on the CI service.
* `CompanyRestoreIsolationTests` prefix-list assertion with persistent `hasm_test_tpl_*` databases (section 8).
* Owner questions: (1) one instruction covering the `backend.yml` registry additions of section 14; (2) only if Tier 2 is pursued, acceptance that seeded templates require one deterministic per-process audit key ring for the seed.
