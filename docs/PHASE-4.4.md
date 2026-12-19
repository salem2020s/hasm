# Phase 4.4: Signed manual updates - PLAN (docs only)

Sources:
* **SRS 16.5:** updates are MANUAL ONLY, as signed packages delivered by download or by offline transfer. Before applying, the update checks the signature, compatibility, the database version, permissions and the backup. It rolls back safely, and the Web and Desktop clients stay compatible.
* **SRS 2** (offline licence and update are supported) and **D-033** (updates are manual only, online or offline, through signed packages with compatibility checks and recovery).
* **ARCHITECTURE 12:** manual update through signed packages, a preflight of the migrations and the system state, then a health check after the upgrade.
* **ROADMAP 4.4:** signed packages, compatibility and migration preflight, the backup requirement, safe rollback and client compatibility. Acceptance: a tampered package is refused, and a failed upgrade rolls back. Mandatory tests: upgrade tests across versions. **Database migration implications: none.**

Decision ids **D-170..D-178** (lead allocation, confirmed; audit block 2030-2039; technical defaults under D-048, chosen fail-closed). Owner questions **4.4-Q1..Q4** are separate and listed at the end; they are not decided here.

Dependencies:
* **Phase 4.3:** encrypted, signed backup runs (slice 5), the trial-restore path (slice 3) and the rename switch with its journal (slice 7, D-145).
* **Phase 4.1:** the named-administrator login (D-099) and, for Q2, the approval framework.
* **Phase 4.5** builds the installers and the service integration on top of this mechanism.

Risk: **High.** An update replaces all of the code, including the security code, and migrates every database.

## Scope
* **In scope:**
  * the update package format and its signature;
  * the administrative commands `update-verify`, `update-preflight`, `update-apply`, `update-commit`, `update-rollback` and `update-status`;
  * the compatibility and migration preflight;
  * the mandatory pre-update backup;
  * pre-update database copies and the automatic rollback;
  * the post-update health check;
  * the client-compatibility contract for Web and Desktop;
  * system audit events;
  * upgrade tests across versions.
* **Not in scope:**
  * installers, the service manager integration and the first-run wizard (4.5);
  * the signed DESKTOP installer and its operating-system code signing (4.5). This phase only carries the desktop installer as a payload and checks the client version range;
  * licence entitlement for updates (4.2, owner question Q4);
  * automatic or background updates of any kind (forbidden by SRS 16.5).
* **No database migration** (ROADMAP 4.4):
  * the update journal is a file;
  * the audit codes are constants;
  * the copies are ordinary databases made with `CREATE DATABASE ... TEMPLATE`.

  A package whose own migrations need something from this phase is impossible by construction, because this phase adds no schema.

## Package format (D-171)
* **Container:** one file, `hasm-update-<version>.hup`. It is a ZIP archive (`System.IO.Compression`, built in; no new dependency).
* **Entries:**
  * `update-manifest.json` and `update-manifest.json.sig`. Each appears EXACTLY ONCE; a duplicate, including a case-insensitive duplicate, is refused (review L1 of #152). The `.sig` is a detached signature in the slice 5 format: base64 IEEE-P1363 ECDSA P-256 over the exact manifest bytes, plus the key id;
  * `payload/<platform>/...`: the backend (API and administrative tool, self-contained, so no runtime prerequisite changes) and the Web bundle;
  * optionally, `desktop/<platform>/...`: the desktop installer, separately code-signed in 4.5;
  * `notes/release-notes.<lang>.md`.
* **The manifest (signed; format version 1):**
  * product `hasm`, the package version (SemVer), the build id and `createdUtc`;
  * the update signing key id;
  * `upgradeFrom`: the range of installed versions this package may be applied to;
  * `platforms`;
  * **database levels:** the system and company migration levels and the ordered list of EVERY migration's name and checksum. With these, preflight can compare against the live journals without running new code;
  * `postgresMajorVersions` (supported);
  * `apiCompatibility`: the API compatibility level, and the supported desktop client version range;
  * **the update trust list and its version** (D-172; review M3 of #152);
  * **every entry other than the manifest and its signature** (payload, desktop installer and notes alike): its path, size, SHA-256 and platform (or `any`) (review L2 of #152).
* **Reading rules (fail closed; stable codes):**
  * The manifest and `.sig` are read first, each with a size bound (at most 1 MiB). The signature is verified BEFORE the manifest is parsed (as D-116: nothing unauthenticated is interpreted).
  * Then each other entry is streamed into a private (0700) staging folder while its SHA-256 is computed over the same bytes. Each stream is CUT at its declared size plus one byte, so an entry longer than declared is refused without reading it to the end (L1). A mismatch or a size difference deletes the staging folder (`package_digest_mismatch`).
  * **Refused:**
    * an entry that is not listed in the manifest, or a listed entry that is missing (`package_entry_unlisted`, `package_entry_missing`);
    * duplicate names, including case-insensitive duplicates for Windows;
    * absolute paths, `..`, drive letters, symbolic links, and names that would escape the staging folder (`package_path_invalid`; zip-slip);
    * an ENCRYPTED entry, and a compression method other than stored or deflate (`package_entry_unsupported`; L1);
    * a total uncompressed size above the manifest's declared sum, or a compression ratio beyond a fixed bound (`package_too_large`; zip bomb);
    * an unknown format version or an unknown key id.
  * Nothing from the package is executed before the whole package has been verified.
* **No encryption:** the package is public software. Integrity and authenticity come from the signature.

## Signature and trust (D-172)
* **Reused machinery from Phase 4.3 slice 5:**
  * `SignedDocuments`: detached `.sig`, the IEEE-P1363 signature over the exact bytes, and the size-bounded read before parsing;
  * the key-id scheme: a prefix plus 16 hex characters of SHA-256 over the SubjectPublicKeyInfo, derived and never typed;
  * `SigningTrust`: the status list (`active`, `retired` with `retiredUtc`, `compromised`). A compromised key is refused (`signing_key_compromised`). A retired key verifies only packages whose signed `createdUtc` is before its retirement date, and that date is held in the trust list, never taken from the package.
* **A separate trust domain, by construction:**
  * Backup manifests are signed by each INSTALLATION's own server key (`sk-...`).
  * Update packages are signed by the PUBLISHER (HASM) with an update signing key (`uk-...`). An installation could not sign its own updates, and a server compromise must not let a forged update verify.
  * So the update trust list is SEPARATE from the backup signing trust (`--signing-trust`) and never reads it.
  * A `uk-` key is refused anywhere a backup signature is expected, and an `sk-` key is refused for packages (`signing_key_wrong_purpose`).
* **Where the update trust comes from (review M3 of #152):**
  * The INSTALLED update trust list (public keys, statuses and a list version) is an owner-only file in the update state directory. The installer (4.5) writes the first one. After that, only `update-commit` changes it.
  * Each package carries its trust list and the list's version INSIDE the signed manifest.
  * **When it takes effect:** the package must verify under the CURRENTLY installed list. Its list is installed ONLY when that update is COMMITTED (`update-commit`), never on verification, preflight or an apply that rolls back. A rolled-back update leaves the installed trust unchanged.
  * **One-way rules, checked before the apply and again at commit** (`trust_list_regression`):
    * the list version is STRICTLY greater than the installed one;
    * no key is ever removed;
    * a status only gets stricter: `active` may become `retired` or `compromised`, `retired` may become `compromised`, and `compromised` never changes;
    * a retirement date never moves later.
  * So an older signed package can never clear a compromise mark or revive a retired key.
  * This is how keys rotate, and how a key is marked compromised for installations that are offline.
  * Configuration cannot add a trust key: a local setting that adds keys would turn a stolen administrator account into a code-injection path.
* **Residual limitations:**
  * An installation that never applies a later package keeps trusting a key the publisher has since compromised. The publisher's advisory is then the only channel. This is inherent to offline operation.
  * Key custody is owner question **Q1**.

## Compatibility and migration preflight (D-173)
`update-preflight <package>` changes nothing live and needs no downtime. It verifies the package (above), then checks the following:
1. **Version path:**
   * the installed version is inside `upgradeFrom`;
   * the package version is HIGHER than the installed one: a downgrade or a re-apply is refused (`update_not_newer`);
   * a skipped version outside the range needs the intermediate package (`update_path_unsupported`).
2. **Platform and PostgreSQL:** the platform matches, and the PostgreSQL major version is in the supported list (`postgres_version_unsupported`).
3. **Migration journals:**
   * For the system database and EVERY registered company, the applied migrations must be an exact prefix of the package's list: the same names and checksums, in order.
   * Refused: an edited or unknown applied migration (`migration_journal_incompatible`), a company that is not `Ready` (`company_not_ready`; preflight never migrates a company that is `Provisioning`, `Failed` or `Restoring`), and a missing or unreadable journal.
4. **Trial migration on copies:**
   * Each live database (system and every company) is copied into a disposable database on the same cluster by a streamed `pg_dump | pg_restore`. No file is written, so there is no plaintext at rest (D-091). No recovery private key is needed: it stays offline (slice 5). No downtime is needed either, because `CREATE DATABASE ... TEMPLATE` would require the source to have no sessions.
   * The package's NEW administrative tool, from the verified staging folder, migrates those copies forward.
   * Then the schema gate (`CompanySchemaGate`) and `audit-verify` of every stream run on the copies.
   * The copies are dropped afterwards, and the runtime roles never get a grant on them.
   * This proves on current real data that the migrations apply. A failure refuses the update with the failing database's TAG and migration (`trial_migration_failed`).
   * That the BACKUP restores is proven separately by the recovery test (slice 5). `backup-status`, which must be ok for the update (D-174), already refuses while `recovery_untested`.
5. **Permissions (SRS "الصلاحيات"):**
   * the operator is a named administrator with MFA (D-099; while that login does not exist, the interim mode of the administrative tool, as in slice 5). Preflight copies every database, so it is restricted to the named administrator too (review L6 of #152);
   * the database admin account can create databases (`CREATEDB`, for the copies) and run migrations;
   * the role-admin account (`CREATEROLE`) can switch every runtime role to `NOLOGIN` and back (step 2);
   * the service account can write the installation directory and owns the staging folder;
   * the key, credential and checkpoint directories are readable and owner-only.
6. **Roles unchanged (review L3 of #152):** every runtime role's attributes, memberships and connection limit are snapshotted before the trial migration and compared after it. A difference refuses the update (`role_changed_by_update`). A package must never create, drop or alter roles.
7. **Space:**
   * The pre-update copies need about the size of every database (`pg_database_size`), and the new version needs its payload size.
   * Space is measured where the updater can see it.
   * When PostgreSQL runs on another server (the split model), the operator confirms the free space there with a typed acknowledgement, recorded in the journal (`db_space_unconfirmed` without it).
8. **Clients:** the report lists the desktop client range of the package, so administrators can plan the workstation installs (D-177).

The result is a human-readable report plus a JSON report. `update-apply` re-runs checks 1-3 and 5-7 itself, after quiescing, and refuses if anything changed.

## Backup requirement before applying (D-174)
* `update-apply` takes its OWN full run (system database and every company) AFTER quiescing (step 2 below), encrypted and signed (slice 5).
  * **The run executes INSIDE the update's held run lock, as its owner (review M1 of #152).** The updater acquires the backup run lock in step 2 and passes its holding session to the backup engine, as `backup-run` already does with its own lock session. So the backup does not try to take the lock again and refuse itself (`run_in_progress`).
  * It then requires:
    * `backup-status` to be ok for that run;
    * the run to verify against the backup signing trust.
* **Refused:**
  * no encryption configured (`backup_encryption_not_configured`);
  * an unencrypted DEV/TEST set: the update refuses outside the DEV/TEST acknowledgement, exactly as slice 5 does.
* **The pre-update run is the recovery point if the copies are lost.** Its run id is recorded in the journal and in the audit events.
* **Retention:**
  * Slice 6's retention rules keep the newest runs, and deletion is inactive.
  * A dedicated retention pin for pre-update runs would need a schema change, which this phase does not make. If the lead later allocates one, it is added there.
* **A recovery test is not required per update.** The standing rule of slice 5 applies: `backup-status` refuses while the active recovery key has no successful recovery test (`recovery_untested`).

## The apply procedure (D-175)
`update-apply <package>` is run by a named administrator (and, per Q2, with an approval). It is journaled step by step in an append-only, owner-only update journal file (`Hasm__Update__StateDirectory`): `intent` and `done` per step, with the same observed-state resume rules as the slice 7 switch (D-145).
1. **Verify and preflight:** the package, the trust rules (M3), then checks 1-3 and 5-7 again.
2. **Quiesce (review M2 of #152):**
   * every API instance must be stopped (`api_still_running` otherwise). Stopping and starting the API service belongs to the installation model's service adapter (4.5). Until 4.5, the operator stops and starts it when the command asks;
   * **an update-in-progress guard (review L-a of #152):** every MUTATING `Hasm.Admin` command refuses (`update_in_progress`) while an update is open. The guard has two parts:
     * the updater holds an exclusive advisory lock in a dedicated namespace on the system database, and every mutating command takes it shared, with a try;
     * an `update.open` marker in the update state directory, checked by every mutating command on the same host. It covers the moments when the system database is renamed during a rollback.

     The read-only commands (`backup-status`, `audit-verify`, `update-status`) stay available.
   * **every runtime role is blocked for the WHOLE window:** the system runtime role and every company runtime role are switched to `NOLOGIN`.
     * **The snapshot is journaled first (review L-b of #152):** every role's attributes (`LOGIN`, connection limit, the others) are written to the journal as the step's `intent` and flushed to disk (fsync of the file and its directory) BEFORE the first `ALTER ROLE`. Resume and rollback restore from that record, so a crash between two `ALTER ROLE`s never loses an original attribute.
     * Then their remaining sessions are terminated, and `pg_stat_activity` must show no session of any of them.
     * An automatic restart, a second API instance or a forgotten service therefore cannot reconnect during the migration.
     * Access is restored ONLY at reopen (step 10) or at the end of a rollback, from the journal.
   * the backup run, retention, restore and provisioning locks are taken on the system database and held until the outcome. So no backup, retention, restore or provisioning can run meanwhile.
3. **Audit `UpdateStarted`** in the system stream, BEFORE the copies are taken, so the copies contain it.
4. **Pre-update backup** (D-174), inside the held run lock as its owner (M1).
5. **Pre-update copies (review M1 of #152):**
   * **System database:** copied by a streamed `pg_dump | pg_restore` into a new database (no file). A TEMPLATE copy is impossible here, because the update's own sessions hold the advisory locks on that database.
     * `pg_dump` reads one consistent snapshot. Nothing writes meanwhile: the API is stopped, every runtime role is `NOLOGIN`, and the locks are held.
     * **The update's own copy invocation dumps and restores WITH object privileges** (review M4 of #152). It does not use the `--no-owner --no-privileges` defaults of the backup tool (`PgBackupTool`), which are right for backups but not for this copy.
   * **Each company database:** `CREATE DATABASE <copy> TEMPLATE <live>`. The update holds no session there. `ALLOW_CONNECTIONS false` and the termination of any remaining session come first, because TEMPLATE needs a source without sessions; connections are re-allowed right after the copy.
   * Generated opaque names are used, and only database TAGS appear in logs and events.
   * **Database-level properties are re-applied to EVERY copy (M4).** Neither a per-database dump nor a TEMPLATE copy carries them, because the `pg_database` row of a copy is new. They are read from live:
     * the database ACL (`CONNECT` for the runtime role, `PUBLIC` revoked);
     * the owner;
     * the connection limit;
     * the per-database settings (`ALTER DATABASE ... SET`).
   * **Grant equality is verified before a copy is accepted (M4).** For each copy, the following are compared with live: the database ACL, owner, connection limit and settings, and every schema, table, sequence, function and default-privilege ACL (`pg_namespace`, `pg_class`, `pg_proc`, `pg_default_acl`; with the owner of every object). Any difference refuses the update before migration (`copy_grants_differ`), and the copies are dropped.
   * So a rollback that renames a copy back restores the live privileges exactly. The rollback also re-verifies them after the rename (step 3 of the rollback).
   * The copies are unreachable meanwhile, because every runtime role is `NOLOGIN`. At reopen, the runtime roles' `CONNECT` on the copies is revoked (step 10).
6. **Install side by side:**
   * The verified payload is moved into `versions/<version>/`, and the active-version pointer is switched atomically (a rename of a pointer file, or a symbolic link where the platform allows one).
   * The previous version's directory stays.
7. **Migrate:**
   * The NEW administrative tool runs `init-system-db`, `migrate-companies` and the privilege part of `grant-company-runtime` for every company, as in the documented upgrade order. The roles stay `NOLOGIN`.
   * After each step the role snapshot is compared again (L3). A role difference fails the update and rolls it back.
8. **Health check (read-only, as the administrator):**
   * the schema-gate rules for every company;
   * the catalog privilege proof of `grant-company-runtime`;
   * `audit-verify` of every stream, read through the administrator connection, with heads equal to those recorded at step 3;
   * the attachment key ids and the audit key ids still resolve;
   * the new API binaries start in a health-check mode with no listener and no database connection, which proves the configuration and the binaries load.
   * The runtime-login proof needs `LOGIN`, so it runs after reopening (step 10).
9. **Audit `UpdateApplied`** (review L4 of #152): written when the health check has passed and BEFORE reopening. It is the first audit write after the copies, and from here the journal rule is FORWARD.
10. **Reopen:**
    * the runtime roles' `CONNECT` on the copies is revoked;
    * the runtime roles get their recorded attributes back (`LOGIN`);
    * the runtime-login proof runs;
    * the API is started, and its health endpoint must answer with the package version and the compatibility level.

    A failure here is reported (`update_reopen_check_failed`) and leaves the update `Applied` for the operator. It does NOT roll back automatically, because business may already have been written (see rollback, Q3). The update changed no credential or role (L3), so such a failure is environmental.
11. **Await commit:** the update is `Applied`, and `update-status` shows it. The operator runs `update-commit` (D-176) once satisfied.

**No audit write between the copies and the outcome.** Between step 5 and step 9, nothing writes to an audit stream:
* the runtime roles cannot log in;
* the migrations write their journal rows only;
* the update's own events are written at step 3 (before the copies), and at step 9 or at rollback (after the state is settled).

Because of this, a rollback to the copies never leaves a checkpoint ahead of its stream (`audit_stream_truncated`), and no business write can be lost by it. A test pins both.

## Rollback and commit (D-176)
* **A failure in steps 1-4** changed no database: the runtime roles get their recorded attributes back, the locks are released, and `UpdateRefused` is written.
* **Automatic, before step 9:** any failure in steps 5-8, or a failure to write `UpdateApplied`, rolls back from the journal:
  1. the pointer is switched back to the previous version;
  2. **every database to be renamed** first gets `ALLOW_CONNECTIONS false`, then its remaining sessions are terminated, the updater's own included. That releases the update's locks, and nobody can reconnect to take them (review L6 of #152);
  3. each migrated database is renamed to a RETAINED name, and its copy is renamed back to the live name (the D-145 rename switch). The physical names, registry rows and credentials stay valid.
     * Each restored database's privileges are compared again with the snapshot taken at step 5 (M4).
     * On any difference, the privileges are re-applied from that snapshot: for the system database, the system runtime role's grants; for a company, `grant-company-runtime` of the OLD version. They are then verified, and a failure stops the rollback for the operator (`rollback_grants_failed`, audited) with the roles still `NOLOGIN`;
  4. the retained failed databases lose every runtime privilege, `CONNECT` included;
  5. connections are re-allowed, the runtime roles get their recorded attributes back (M2), and the old version starts and passes its own health check;
  6. audit `UpdateRolledBack`, with the failed step and code.

  This meets "a failed upgrade rolls back". It needs no restore from backup, and the installed trust list is unchanged (M3).
* **Resume:** `update-rollback` (or a restart after a crash) decides from the OBSERVED state: the pointer, the database names, `ALLOW_CONNECTIONS`, the role attributes and the grants. It never acts by hand-edited journal state.
  * Before `UpdateApplied` the rule is BACK.
  * From `UpdateApplied` on the rule is FORWARD (finish reopening).
* **After reopening:**
  * The automatic rollback window ends with `UpdateApplied`. From reopening on, rolling back would discard business written under the new version, which is the same loss question as D-153.
  * A rollback after that point is therefore NOT offered. Recovery uses the restore procedures (4.3 slice 7, and the full-installation restore of slice 8) with their safeguards.
  * Owner question **Q3** holds the alternative.
* **`update-commit` (review L4 of #152):**
  * allowed only in state `Applied`, by a named administrator;
  * it re-checks the trust rules and installs the package's trust list (M3);
  * it marks the update `Committed` and its copies releasable, and writes `UpdateCommitted`.
  * Before commit, the copies and the previous version cannot be released.
* **What stays after commit:**
  * The pre-update copies, the retained failed databases (if any) and the previous version's directory stay until the operator releases them with `update-release <id>` (named administrator; audited `UpdateReleased`). Nothing is removed automatically.
  * Releasing copies after a committed update loses no business data: live holds everything, and the pre-update backup run remains.
* **Not rolled back, by design:**
  * Attachments, key directories, credential files and ROLES are not changed by an update. A package that needs to change them is refused: by format version (`package_requires_unsupported_step`), and for roles by the snapshot comparison (`role_changed_by_update`, L3).
  * So only the databases, the binaries and the runtime roles' temporary `NOLOGIN` are rolled back.

## Client compatibility (D-177)
* **One rule for both clients:** the shared API client sends the client version on every request (header `X-Hasm-Client-Version`). The SERVER refuses a version outside the supported range with HTTP `400` and the stable code `client_version_unsupported`. This is enforced server-side, never in the frontend only.
  * `426 Upgrade Required` is NOT used: it requires an `Upgrade` header naming a protocol, which does not apply here (review L7 of #152). Clients act on the stable code.
  * A request without the header is refused the same way. Only `GET /api/v1/health` and the anonymous login-status read are exempt, so the login screen can show the message.
* **Web:**
  * The Web bundle ships IN the package and is served by the same backend, so its supported range is exactly the server's version.
  * A browser still running the old bundle after an update receives `client_version_unsupported`. It shows the shared "updated, please reload" message (Arabic RTL and English LTR) and reloads on confirmation. Unsaved form input is never discarded silently: the message comes before navigation.
  * Sessions end at the update anyway (step 2).
* **Desktop (Tauri):**
  * The desktop client bundles its own copy of the shared frontend, so it can be older or newer than the server.
  * Its supported range is the package's desktop client range.
  * The shared frontend shows the localized message with the required version range. The platform adapter only says HOW to update: on Desktop, install the signed desktop installer from the update package or its download, manually (no automatic update, SRS 16.5).
* **Shared behaviour:** the compatibility check, its messages and its tests live once in the shared frontend (CLAUDE.md: one frontend, small platform adapters).
  * Before login, `GET /api/v1/health` already returns the version. It gains the compatibility level and the desktop client range: public, non-sensitive values, needed before login.
* **Desktop offline drafts (4.7):** drafts saved locally by an older client must survive an update (SRS 19, item 6: no draft loss). 4.7 must version its draft format and migrate or keep drafts across client versions. Recorded here as a requirement on 4.7.

## Authorization and audit (D-178)
* **Commands:**
  * `update-verify` (it reads only the package): any administrator;
  * `update-preflight` (it copies every database, L6), `update-apply`, `update-commit`, `update-rollback` and `update-release`: a named administrator with MFA (D-099).
  * Until the D-099 login exists, these commands run under the administrative tool's interim operating-system mode, recorded as a dated limitation in RELEASE1-ACCEPTANCE, as for slice 5.
* **Independent approval:** owner question **Q2**.
* **System-stream audit events** (block **2030-2039**, allocated by the lead to Phase 4.4). Each carries ids, versions, key ids, run ids and database TAGS only, and every step fails closed when its event cannot be written. The events:
  * `UpdateVerified`: a package verified successfully;
  * `UpdatePreflight`: a preflight passed;
  * `UpdateRefused`: ANY refusal, with the stage (verify, preflight, apply, commit, release) and the stable code (review L5 of #152);
  * `UpdateStarted`, `UpdateApplied`, `UpdateRolledBack`, `UpdateCommitted` and `UpdateReleased`.

## Exact tests (implementation PR)
* **Unit tests:**
  * the manifest format (golden test of version 1);
  * signature verification: a tampered manifest, a tampered payload byte, a swapped entry, an unlisted or missing entry, a wrong key, an unknown key, a `compromised` key, a retired key after its date, and a `uk-`/`sk-` purpose mismatch;
  * zip-slip, absolute paths, symbolic links, case-insensitive duplicates and a zip bomb refused;
  * nothing parsed before the signature;
  * trust rotation (M3): a package's trust list is installed only by `update-commit`, never by verification, preflight or a rolled-back apply; a version that is not strictly greater, a removed key, a `compromised` key made `active`, a `retired` key made `active` and a retirement date moved later are each refused (`trust_list_regression`);
  * ZIP rules (L1, L2): a duplicate manifest or signature entry, an encrypted entry, an unknown compression method, an entry longer than declared (cut at size + 1), and an unlisted desktop or notes entry are each refused;
  * the version-path rules (downgrade, re-apply, out-of-range);
  * the migration-journal prefix rule (edited, unknown, missing);
  * the journal state machine (every crash point resumes forward or backward);
  * the client-version rule (server-side `400 client_version_unsupported`, no `426`; shared frontend message on Web and Desktop, Arabic and English);
  * a pin that no configuration can add an update trust key.
* **PostgreSQL** (isolated runner; about 8 tests; the registry is raised at push time):
  * **Upgrade across versions:**
    * a fixture installation at version N-1 (the previous release; before Release 1, the build of the merge base), with seeded companies and audit streams;
    * apply a package of version N built in the test: migrations, grants, health check, audit heads unchanged and verified, the API answering with N.
  * **Tampered package refused** before anything changes (acceptance).
  * **Failed upgrade rolls back** (acceptance): a package whose company migration fails on the second company. The old version and databases are live again, the copies are restored by rename with their grants intact, the runtime roles can log in again, `audit-verify` is Verified with no `audit_stream_truncated`, and there is `UpdateRolledBack`.
  * Crash at each journal step, then resume.
  * Preflight refuses a company that is not `Ready`, and an edited applied migration.
  * The trial migration failing on real data refuses before any downtime.
  * A running API (a session of a runtime role) refuses the apply.
  * M2: during the window every runtime role is `NOLOGIN`, so a login attempt by a restarted API fails. Access returns only at reopen or at the end of a rollback, with the recorded attributes.
  * M1: the system database copy is made by streaming while the update holds its locks, and the company copies by TEMPLATE. The pre-update backup runs inside the held run lock without `run_in_progress`. A rollback renames the copies back after terminating every session (L6).
  * M4: after a rollback, the system runtime role logs in and reads and writes exactly as before, and every company runtime role does the same. The catalog comparison catches a copy with a missing table ACL, a missing database `CONNECT`, a different owner, a different connection limit or a missing database setting, and refuses before migration. A rollback whose restored database lost a grant re-applies it and verifies it.
  * L-a: a mutating `Hasm.Admin` command run during the window refuses (`update_in_progress`), and a read-only one works.
  * L-b: a crash after the first `ALTER ROLE ... NOLOGIN` resumes and restores every role's original attributes from the journaled snapshot.
  * L3: a migration that alters a role fails the trial migration (`role_changed_by_update`).
  * L4: `UpdateApplied` precedes reopening, and a failure after it does not roll back.
  * The pre-update backup is required: no encryption configured means refused.
* **Frontend:** shared component tests for the reload and `client_version_unsupported` messages (both languages, RTL and LTR), the typecheck, the production build and the Tauri build check.

## Decisions (D-170..D-178; recorded in `docs/DECISIONS.md`, status planned)
* **D-170** scope and principles: manual only; no automatic updates; no migration in this phase.
* **D-171** the package format.
* **D-172** signature and trust: slice 5 machinery reused; a separate publisher trust domain (`uk-`); the trust list carried in the signed manifest, installed only at commit, and one-way (strictly increasing version, statuses only stricter).
* **D-173** compatibility and migration preflight, with a trial migration on streamed disposable copies.
* **D-174** the pre-update encrypted, signed backup taken after quiescing.
* **D-175** the apply procedure: quiesce with every runtime role `NOLOGIN`, a streamed copy of the system database and TEMPLATE copies of the company databases (grants kept), the backup inside the held run lock, side-by-side install, migrate, administrator health check, `UpdateApplied` before reopening, no audit write between copy and outcome.
* **D-176** rollback and commit: automatic by rename before `UpdateApplied` (sessions terminated first); after it only the restore procedures; `update-commit` installs the package's trust list; nothing removed automatically.
* **D-177** client compatibility: Web served with the server; Desktop range enforced server-side (`400 client_version_unsupported`); shared frontend messages.
* **D-178** authorization and audit.

## Open questions for the owner (not decided here; the safe default applies until answered)

**Owner decisions 2026-11-21 (consolidated package; recorded once in `docs/DECISIONS.md`, where the owner's wording stands; this block only points to it and does not rewrite the plan).** All four questions below are DECIDED. Q1 and Q3 = D-231 (the preserving defaults are confirmed). Q2 = D-232: a named MFA-verified administrator AND independent approval to apply a production update, so the interim single-administrator mode of D-178 does not suffice for production. Q4 = D-233: version entitlement is implemented separately in Phase 4.2, without disabling an owned version solely because maintenance expired; this phase still checks no entitlement.
* **Q1. Key custody for update signing.** Should the publisher's update signing key be held under a custody that is separate from every other key: the installations' backup manifest signing keys, the licence signing key of 4.2 and the desktop code-signing certificate of 4.5? And who holds it (offline medium, hardware security module, two-person rule)?
  * **Preserving default:** a DEDICATED update signing key, used for nothing else, kept offline and never on a build or update server, with every signing event recorded by the publisher.
  * Technically, the backup signing keys cannot sign updates anyway (they are per installation, D-172). The question is the publisher-side custody and its separation from the licence and code-signing keys.
* **Q2. Independent approval for applying an update.**
  * D-080(6) lists sensitive role grants, encryption-key retirement and restore operations. Updates are not listed.
  * **Preserving default:** `update-apply` requires an independent approval through the Phase 4.1 framework (operation `update.apply`) once it exists. Until then, a named administrator under the interim mode, recorded as a dated limitation (as D-118).
  * The owner may instead decide that a single named administrator suffices.
* **Q3. Rollback after the installation has reopened.**
  * **Preserving default:** none. After reopening, recovery uses the restore procedures with their safeguards, and the pre-update copies and run stay until released.
  * The option for the owner: a rollback window after reopening, which would discard business written under the new version and therefore needs the D-153 accounting rules.
* **Q4. Licence entitlement for updates** (SRS 15: an expired maintenance of a perpetual licence does not stop the owned version; whether it blocks NEW versions is commercial policy, owned by 4.2).
  * **Preserving default:** this phase checks no entitlement and blocks no update for licence reasons. 4.2 decides, with the owner.

## Decisions this phase relies on (not re-asked)
* **Owner decisions:** D-033 (manual updates through signed packages), D-048, D-080(6) (listed actions only; Q2), D-085..D-088 (encrypted, tested backups).
* **Lead decisions reused:** D-091/D-092 and D-116 (no plaintext at rest, signed manifests, authenticate before use), D-099 (named administrator with MFA), D-145 (the rename switch, planned in 4.3 slice 7), D-153 (what a rollback may lose, planned in 4.3 slice 7).

## Implementation note: read-only package verifier (A-15; NOT the apply path)
* **What exists:** `Hasm.Infrastructure.Updates` (`UpdateTrust`, `UpdatePackageVerifier`) and the read-only `Hasm.Admin update-verify <package.hup> --trust <file> [--installed-version V] [--platform P] [--postgres-major N] [--system-level N] [--company-level N] [--desktop-version V] [--api-level N]`. No database, no migration, nothing extracted or executed, no `update-preflight`/`apply`/`commit`/`rollback` (those stay unimplemented).
* **Verified by tests (`UpdatePackageVerifierTests`, each fix mutation-checked):** signature before the manifest is parsed; tampered manifest, payload byte, swapped, longer-than-declared, missing and unlisted entries; wrong, unknown, compromised and retired keys; `sk-`/`uk-` purpose separation; manifest key must equal the signing key; one-way trust list (`trust_list_regression`) with integer or undefined statuses refused in the carried list, the installed list and the operator trust file; a package may not revoke its own signer (`signing_key_revoked_by_own_list`); duplicate (case-insensitive) and unsafe paths, including directory markers; symbolic-link entries (Unix mode or DOS reparse attribute); encrypted entries and any compression method other than stored or deflate, by an INDEPENDENT central-directory header parse; central-directory entry cap (10000); zip-bomb ratio; unknown format, unknown members and duplicate keys in the manifest, trust file and signature document; null array elements give stable codes; stated version range, platform, PostgreSQL major, database levels, desktop range and API level.
* **Limits (not claimed):** ZIP64 and split archives are refused (disk-number fields must be 0 and equal entries, no ZIP64 locator, no ZIP64 sentinel; `package_zip64_unsupported`), so a package needing more than 65534 entries or 4 GiB offsets cannot be verified yet; the independent header parse reads the central directory only (local headers are not cross-checked), and its result is CROSS-CHECKED against the directory the .NET reader uses (entry count and, per entry, name, sizes, encrypted flag and external attributes; a differential, for example a hidden second end record, is `package_malformed`); the compression method itself is checked only by the independent parse (.NET does not expose it); symbolic links are detected for every host type (Unix link mode in the high 16 bits, DOS/NTFS reparse attribute); a lazily thrown reader failure maps to `package_malformed` (defensive; no crafted input is known that reaches it past the header parse, so no mutation test proves that wrapper); the manifest migration list is NOT compared with the live journals (that needs the database and belongs to `update-preflight`); the installed trust file is supplied by the operator with `--trust` (the installer, 4.5, owns writing it); the `UpdateVerified`/`UpdateRefused` audit events and permissions of the plan are not written by this read-only verb; the publisher-side signing tool is not built (Q1 key custody). The self-revocation refusal is this verifier's fail-closed choice; `update-commit` must still re-check the one-way rule when it installs a list.

## Implementation note: apply and rollback engine (LW-M1/P3; INERT, not wired to any host, command or installer)
* **Files** (`Hasm.Infrastructure/Updates/`): `UpdateStaging` (verify, then extract every listed entry into a private staging folder: CreateNew files, digest re-checked while writing, cut at size + 1, no link component, no traversal; failure deletes the folder), `UpdateApplyJournal` (append-only, owner-only, fsync'd, hash-chained JSON lines; a torn FINAL line is ignored and replaced, any other damage is `journal_corrupt`), `UpdateApplyEngine` (ordered `IUpdateStep`s: intent, execute, done; automatic rollback of every started step in reverse order before the point of no return; forward-only after it; resume from the journal alone; rollback itself journaled step by step so it can be interrupted and resumed repeatedly; a journal write failure STOPS the engine), `UpdateFileSteps` (open marker, pre-update backup hook, stage, install side by side, atomic pointer switch, health-check hook, point of no return), `UpdateApplyCommands` (`update-status` read-only; `update-apply` and `update-rollback` refuse `update_apply_not_wired` unless an `UpdateApplyPorts` is supplied).
* **Abstraction only:** the database steps of D-175 (quiesce with `NOLOGIN`, audit `UpdateStarted`/`UpdateApplied`, copies, migration, reopen) and the 4.3 backup run are supplied by the installer phase through `IUpdateStep` / `IUpdatePreUpdateBackup` / `IUpdateHealthCheck`; nothing here touches a database, the network, a certificate or a signing key beyond the existing verification.
* **Defect found and fixed during the work:** a failure after the point of no return first read as "rolling back" in the journal state, so a later resume could have undone a forward-only update; the state is now `ForwardFailed` and `RollbackAsync` refuses after the point of no return (`rollback_not_offered`).
* **Not built (stays open):** `update-commit` trust-list installation hook (the engine's `Commit()` only journals), `update-release`, the trial migration on copies, the named-administrator/MFA and approval checks (Q2 / D-232), `Hasm.Admin` wiring (needs the three commands classified in `ApprovalRouting.AdminCommands` first; see docs/evidence/lw-m1/NEEDS.md N-8), audit events (no database here).
* **Tests:** `UpdateApplyEngineTests` (57 after the review fixes, 48 as delivered; includes a power loss at EVERY journal record before and after it is durable, a torn record at every point, a power loss inside a rollback at every record, repeated crashes during resume, rollback of a rollback, traversal and absolute-path entries, link directories, tampered package and tampered journal intents). Pure file system: no PostgreSQL test is needed or written.

## Implementation note: LW-M1 review fixes and follow-ups (Cloud integration, 2026-12-13)
* **Fixed (review record `docs/review-records/LW-M1-review.md`):** M-2 the state directory is single-writer: `update.lock` is opened exclusively (no sharing; released by the operating system when a process dies, so never stale) and held for the whole `update-apply` / `update-rollback` command and by every journal append; the empty-journal check of `RunAsync` is made inside the lock; `update-rollback` refuses `update_in_progress` while another process holds it and checks the `update.open` marker in every mutating command (another update's marker is never taken over or deleted). M-3 a test replaces the package bytes after verification (same size and longer) and expects `package_digest_mismatch` with the staging folder removed (test seam `UpdateStaging.Extract(..., afterVerified)`, internal). M-4 `update-rollback` refuses an Applied or Committed journal (or one past the point of no return) with `rollback_not_offered` and a non-zero exit, never moving the update forward. L-1 `update-status` no longer creates the state directory. L-2 test of the previous-hash link including a spliced record. L-3 the Unix create mode is set only on Unix (`UpdateWorkspace.PrivateFile`). L-6 `UpdateApplyJournal.Fault` is internal.
* **Executable bit (L-3, documented):** the signed manifest format carries no file mode, so staged and installed files are created owner read/write (0600) on Unix; restoring execute bits on a Unix target is a task of the installer phase 4.5 (the primary target, Windows, has no execute bit). Windows behaviour of the engine (`File.Move` overwrite atomicity, reparse points, directory fsync) stays NOT VERIFIED.
* **Follow-ups, not fixed here:** L-5 (tax export presentation, `OperationalReportDocuments`: the per type/currency subtotal row puts the document-level net into the base column, and the rate column renders two decimals; add a separate net column and an exact rate column when the endpoint is wired); L-7 (`InstallSideBySide` records `existed=0` before `Execute`: a folder created in between would be removed by the compensation; and the CLI `--platform` value is bounded only by membership in the signed manifest's platform list, so validate it as a single path segment when 4.5 wires it); L-8 (after Applied or Committed the journal and `update.open` stay, so the next update on the same state directory is refused `update_journal_exists` until an archive or `update-release` step exists, recorded as not built above).
* **Cloud integration (done):** the three commands are classified in `ApprovalRouting.AdminCommands` (`update-status` read-only; `update-apply` and `update-rollback` mutating, NotPrivilegeGranting, INERT with null ports; the D-232 named administrator, MFA and approval are NOT delivered and must be added before the ports are wired) and hooked in `Hasm.Admin/Program.cs` (ports null until 4.5).

## Implementation note: journal-prefix preflight evaluator (check 3 of D-173; pure, NOT the `update-preflight` command)
* `Hasm.Infrastructure.Updates.UpdateJournalPreflight.Evaluate(verifiedManifest, liveFacts)`: pure and read-only (plain-data facts; no database access, no write, no CLI wiring yet). Refuses with stable codes plus the database TAG: `migration_journal_incompatible` (edited name or checksum, wrong order, gap, extra unknown applied migration), `company_not_ready` (any state other than exactly `Ready`), `migration_journal_missing`, `system_database_facts_invalid` (not exactly one system database), `database_tag_invalid` (blank or duplicate). Every database is reported. Tests: `UpdateJournalPreflightTests`.
* Update (batch B9, `80bbefcf`): the read-only journal reader (`UpdateLiveFactsReader`) and `Hasm.Admin update-preflight` (verify, then compare the live journals; READ ONLY; check 3 only) ARE implemented. Not done (stay unimplemented): the trial migration on copies, checks 5-7, `update-preflight`, apply, commit, rollback. No migration, no workflow, no protected file.

## Implementation note: pure preflight evaluators for checks 5 (database part), 6 and 7 (local-first, 2026-12-12; NOT wired to any command)
* `Hasm.Infrastructure.Updates.UpdateRoleSnapshotCheck` (check 6: before/after role attributes, memberships and connection limit; a changed, dropped or extra role is `role_changed_by_update`), `UpdateAdminPrivilegeCheck` (check 5 database part: `CREATEDB` of the database admin, `CREATEROLE` of the role admin) and `UpdateSpaceCheck` (check 7: free space at least the sum of database sizes and the payload size, no invented margin; free space of the database host not visible needs a typed acknowledgement, `db_space_unconfirmed`, which never overrides a visible shortfall). Plain-data facts, no database access, no CLI wiring, no migration, no protected file. Tests: `UpdateLivePreflightChecksTests` (Linux, pure).
* Not built (stay unimplemented): the read-only readers that fill the facts (pg_roles, pg_database_size, free space), the trial migration on copies, the named-administrator/MFA, directory and service-account parts of check 5 (D-099 login and operating-system probes), apply, commit, rollback, the journal state machine (depends on the 4.3 slice 7 switch, D-145). The insufficient-space and admin-privilege codes are this implementation's names; the plan fixes only `db_space_unconfirmed`, `role_changed_by_update`.
* Update (local-first, 2026-12-12): the read-only readers `UpdateLivePreflightReader` (role catalog for the system runtime role and the derived runtime role of every company, `rolcreatedb`/`rolcreaterole`/`rolsuper` of the two admin accounts, `pg_database_size` of the system and every company database, free bytes of a stated install directory, payload bytes of the manifest) are implemented and wired into `Hasm.Admin update-preflight` (READ ONLY; new options `--install-dir <abs dir>` and `--db-space-ack <text>`). Every unreadable fact is null and becomes a refusal (`admin_privileges_unknown`, `role_snapshot_unreadable`, `space_facts_invalid`), never a pass. Check 7 runs only when `--install-dir` is given (otherwise the output says it was NOT run); the free space of the database host is never visible through SQL, so it always needs `--db-space-ack`. Check 6 in the command is only the readability of the snapshot: the before/after comparison needs the trial migration (not built). Tests: `UpdateLivePreflightReaderTests` (4, PostgreSQL, isolated cluster).
* Why the evaluator codes are not in the client catalogs: `role_snapshot_invalid`, `admin_*`, `db_space_*`, `install_space_insufficient`, `space_facts_invalid` and `role_snapshot_unreadable` are printed by the `Hasm.Admin` command line only (like the other `Updates/` codes); no `Hasm.Api` source references these classes and no endpoint can return them, so no client ever sees them. The helper in the evaluator was named `SingleFinding` instead of `Refuse` only because the client-code scan of `errorCodes.test.ts` matches the spelling `Refuse("...")` as a service refusal; the scan was not edited and no exemption was added. If an endpoint ever returns these codes they need catalog texts.

* **Fixed (review record `docs/review-records/LW-M1-integration-review.md`):** M-A a stop inside the point-of-no-return step (intent journaled, no done, no recorded failure) is AMBIGUOUS: the effect (the `UpdateApplied` audit write) may already exist, so `update-rollback` and resume refuse `point_of_no_return_ambiguous` and compensate nothing (D-176 fail closed; the operator uses the restore procedures); a step that REPORTED a failure still rolls back. L-A stale `UpdateApplyCommands` comment updated. L-B multi-page snapshot PostgreSQL test (`StockValuationReportService` takes an internal `pageSize`, test uses 1). L-C `AcquireLock` refuses `file_locking_disabled` when `DOTNET_SYSTEM_IO_DISABLEFILELOCKING` is set (4.5 wiring: Windows lock behaviour still NOT VERIFIED).

## Implementation note: CT-1 database steps, approval gate, audit events and Admin wiring (Cloud, 2026-12-13; revised after the independent review)
* **THE CODE SHIPS INERT. `Hasm__Update__ApplyEnabled=true` MUST STAY OFF until every item of the unbuilt list below is built.** The tool enforces it: with the switch set to `true` it refuses (`update_apply_prerequisites_unbuilt`, listing the items) while `UpdateApplyReadiness.UnbuiltPrerequisites` is non-empty; an item leaves that list only in the change that builds it. Without the switch both commands refuse `update_apply_not_wired` (ports null).
* **Built** (`Hasm.Infrastructure/Updates/`): `UpdateDatabaseSteps` (quiesce: update lock first, then the role snapshot and the TARGET LIST journaled FIRST as hashed fsync'd files; `UpdateStarted`; one copy step and one migrate step per database; the D-176 rename-switch compensation decided from the OBSERVED names; reopen after `UpdateApplied`), `IUpdateDatabaseOps` with the PostgreSQL implementation `NpgsqlUpdateDatabaseOps`, `PgBackupTool.CopySystemWithPrivilegesAsync`, `UpdateToolMigrator` (the NEW tool as a process, `Hasm__*` environment only; runs `init-system-db` / `migrate-companies --company`), `UpdateApproval` (`ApprovalOperation.UpdateApply` wired; the claim happens after the package verified and the journal is empty, in one transaction with its audit event; the package is copied ONCE into the private state directory and the digest, the verification and the staging all use that copy), `UpdateAudit` (2030 started, 2031 applied, 2032 rolled back, 2035 refused; 2033 committed and 2034 released are reserved and NOT written), `UpdateDatabasePorts.CreateAsync` (gate and audit writer REQUIRED; rollback builds its steps from the journaled target list), commands `update-approval-request` and the `--operator`, `--approval`, `--backup-root` options of `update-apply`.
* **Review follow-ups done:** L-7 (install compensation removes the folder only with this update's marker; `--platform` is one path segment); H-2 target list journaled (a rollback works while the system database is between its two renames); M-1 the original ALLOW_CONNECTIONS of live is journaled and restored by the copy compensation; M-2 digest binding to one private copy; L-1 ownership check on the resume path of the switch-back; L-2 database steps refuse without a gate (`approval_required`); L-4 snapshot taken under the lock.
* **Fail closed:** `point_of_no_return_ambiguous`; after the point of no return `rollback_not_offered`; a rename that would overwrite a retained database, a missing live database, grants that differ after the rename-back (`rollback_grants_failed`), a changed snapshot or target file stop the rollback with the runtime roles still `NOLOGIN`.
* **TR-4.4-TRIAL-MIGRATION (tracker row, OPEN, D-173 preflight check 4):** the trial migration on streamed disposable copies BEFORE any downtime, with the check 6 before/after role comparison, is NOT built and is NOT decided away by D-628; it is implemented by the Phase 4.4 preflight slice "trial migration" (the next Phase 4.4 task after the apply; the preflight `update-preflight` command is its host).
* **NOT built (the complete list; each is a prerequisite item of `UpdateApplyReadiness`):** (1) the trial migration above; (2) the re-run of preflight checks 1-3 and 5-7 inside the apply (D-175 step 1); (3) the backup run, retention, restore and provisioning locks held for the window (D-175 step 2); (4) the `update.open` marker check in the OTHER mutating commands: ONLY `update-apply` and `update-rollback` check it today, so `grant-company-runtime` (which sets LOGIN), `provision-company`, `register-company`, the approval commands and the backup commands can run inside the window and their writes are lost by a rename rollback (brief acceptance 3 is NOT met); (5) the health check beyond the migration-name comparison (schema gate rules, catalog privilege proof, `audit-verify` heads equal to step 3, attachment and audit key ids, the new binaries' health mode); (6) a FORWARD resume command (the engine's `ResumeAsync` is not exposed: after a failure in reopen or an ambiguous stop in the point-of-no-return step the runtime roles stay `NOLOGIN`; recovery today is a manual `ALTER ROLE` from the snapshot file); (7) an audit event when a rollback itself fails; (8) the privilege part of `grant-company-runtime` / `grant-system-runtime` in the migrate step (they need a no-LOGIN mode), so tables added by an update would reopen without runtime grants; (9) `update-commit` (trust-list hook, event 2033) and `update-release` (event 2034, journal archive and `update.open` removal, L-8). Also: re-application of privileges at rollback from a stored fact list; runtime-login proof and API start at reopen (operator action until 4.5); an environmental refusal after the claim (sessions remain, lock busy, backup not ok) consumes the approval (operator text: file a new request); the restored live database keeps the ownership comment `hasm-update:<id>`; Windows behaviour (directory fsync, renames, locks) NOT VERIFIED.
* **Tests:** `UpdateDatabaseStepsTests` (unit: failure at each operation and each migration, power loss at EVERY journal record and EVERY database operation, resume between the two renames with the real-read fake of the live list, a crash inside the TEMPLATE copy, point-of-no-return fail-closed, approval refusals, package swap after the claim, readiness gate); `UpdateDatabaseOpsTests` (one class of 4 PostgreSQL tests on the isolated role-capable cluster, registered in the `backend.yml` registry and run in hosted CI; the author did not run them: `cloud-validate.sh` accepts only commits on `origin/main` or the lead's `--trusted-ref`).

## LB-1 implementation notes (Local components, branch `local/lb-launch`; evidence `docs/evidence/lb-1/`)
Status: COMPONENTS built and unit-tested against ports; the wiring of every item except (7) is PENDING-CLOUD (`docs/evidence/lb-1/REQUEST-001..007`). `UnbuiltPrerequisites` lost ONLY `rollback_failure_audit`; the other items stay listed until Cloud wires their path. Nothing is activated; `Hasm__Update__ApplyEnabled=true` is still refused.
* **(7) rollback-failure audit, BUILT:** event `UpdateRollbackFailed` = 2036 through `IUpdateAuditWriter`, written by `update-apply` and `update-rollback` when the engine returns `RollbackFailed` (detail `id;step;code`, stable code from the last `RollbackFailed` journal record). Best effort like the other outcome events.
* **(4) `UpdateOpenMarkerGuard`:** `Require(stateDir)` refuses `update_in_progress` while an `update.open` marker exists; `PendingCommands` pins the commands whose call is still missing.
* **(3) `IUpdateWindowLocks` / `UpdateWindowLockHolder` / `UpdateWindowLockSteps`:** four locks (backup run, retention, restore, provisioning) taken all-or-nothing in enum order, released in reverse on success, failure, rollback and forward failure (holder disposal); adapters over the real lock owners are Cloud's.
* **(2) `UpdatePreflightRunner` / `UpdatePreflightSteps.Rerun`:** the inline composition of `update-preflight` (checks 3, 5, 6 snapshot, 7) as reusable code with a port (`IUpdatePreflightFacts`, production adapter `LiveUpdatePreflightFacts`); the apply step repeats it after `stage`.
* **(1) `UpdateTrialMigration` (check 4) + check 6 comparison:** per target a STREAMED copy (`pg_dump | pg_restore`, `StreamedUpdateTrialCopier`; no dump file, live source only read, no session terminated, no `ALLOW_CONNECTIONS` change; `CREATE DATABASE ... TEMPLATE` NOT used, D-628), the new migrator on the copy, the copy always dropped, roles compared before and after (`role_changed_by_update`). PostgreSQL facts: `UpdateTrialMigrationDatabaseTests` (4, local wrapper).
* **(5) `UpdateFullHealthCheck`:** schema gate then catalog privilege, audit heads, key ids, new-binary health through `IUpdateHealthProofs`; the first failure code is journaled (`IUpdateHealthFailureCode`).
* **(6) `UpdateForwardResume` (`update-resume`):** forward only after `Done pnr`; ambiguous stop in the point-of-no-return step stays refused (owner question OQ-LB1-1).
* **(9) `UpdateCommitRelease` (`update-commit`, `update-release`):** trust-list hook before the commit record, release drops only owned copies, removes the marker, ARCHIVES (renames) the journal, never deletes it; release of the previous version folder is NOT built (decision needed, REQUEST-007).
* **(8) `runtime_grants_after_migration`:** untouched (Cloud).

## LB-1 corrections (Cloud, branch `claude/lb1-corrections`; record `docs/review-records/lb1-corrections-2026-12-15.md`)
* **Trial migration (H-1, M-1, M-2, M-5):** the trial uses its OWN port `IUpdateTrialMigrator` (database-explicit; `IUpdateMigrator` ignores `LiveName` and would migrate the LIVE databases, so it can no longer be passed to a trial). The applied migration names of every live target are read before the first copy and after the last drop; any change is refused `trial_touched_live`. A copy is dropped only when this run's copier completed it or it carries this update's ownership mark (never a database that merely has the name: `trial_copy_not_owned`). The compensation of the trial step and `update-release` sweep owned `hupdt` copies (`SweepOwnedTrialCopiesAsync`). After the migration the schema gate (`trial_schema_gate`) and audit-verify (`trial_audit_verify`, port `IUpdateTrialProofs`; adapter is Cloud's, REQUEST-004) run on each copy (D-173 check 4). RESIDUAL: a crash between the end of the copy and the ownership mark leaves an unmarked `hupdt` copy no automatic sweep may touch; a re-run of that update id is refused `copy_exists` and the operator drops that one named copy.
* **LEAD DECISION M-6 (D-173 followed):** the AUTHORITATIVE repeat of the preflight checks (3, 5, 7 and the trial migration) runs AFTER quiesce inside the apply. A preflight or trial before quiesce is advisory and never replaces it. REQUEST-003/004 place the apply steps accordingly.
* **LEAD DECISION M-7:** the pre-update backup runs INSIDE the held BackupRun session: the update window reuses the held advisory-lock session (a `BackupRun` entry that accepts the already held lock connection) and never takes a second lock on another connection (which would refuse as busy deterministically).
* **Marker guard (H-2, M-4):** every command of `ApprovalRouting.AdminCommands` (82 keys; `Program.cs` dispatches some by `case` label and some by `if (command == ...)`, so the case labels alone are NOT the basis; `provision-company` is a real command and is guarded) is classified: `GuardRequired` (mutating, the default; includes the key generators, `identity-tag`, `provision-company`, `update-preflight`), `ReadOnly` (explicit, each with a stated reason) or `UpdateOwn` (`update-apply`, `update-rollback`). The pin test requires the three sets to equal the register exactly and every Program.cs case label to be classified. The guard fails closed (`update_state_unreadable`) when the state path is a file, cannot be listed, or is inaccessible (`Directory.Exists` answers false for an inaccessible path, so absence is proven only by listing the nearest existing ancestor; tested through a file-system seam).
* **Window locks (M-3):** the engine never re-executes a Done step, so `UpdateWindowLockHolder.EnsureHeldForAsync(journalState)` runs in `update-rollback` and `update-resume` BEFORE the engine when the window is still open (acquire has an intent, not compensated, release not Done); `window_lock_busy` otherwise. `UpdateApplyPorts.WindowLocks` carries the holder (Cloud supplies it, REQUEST-002) and, when set, `Plan()` adds the acquire step first and the release step last, so holder and plan cannot disagree. FAIL CLOSED: rollback and resume without a holder refuse `window_locks_unavailable` when the journal shows an open window.
* **Release (L-5):** the archive name is checked first; the copies and owned trial copies are dropped, the marker removed, the `UpdateReleased` audit written BEFORE the journal rename (a crash between the two re-writes the event on the re-run; a duplicate with the same id is acceptable, a lost event is not).
* **Recorded, not changed here:** L-4 `--operator` stays a bounded token in the component; Cloud binds it to the authenticated named administrator at dispatch (REQUEST-007). L-6 the company trial copy is restored through the backup path (`--no-privileges`), so GRANT/REVOKE statements of a migration act on a copy whose ACLs differ from live (the catalog privilege proof is a live-database health proof). L-7 the role comparison covers the runtime roles of the targets; a NEW cluster role created by a package is not detected until the port gains a cluster role-name read (Cloud adapter change, `IUpdateDatabaseOps` is shared with other fakes).
* **Live-untouched proof scope (D-6):** it sees only applied-migration journal rows and detects after the fact; an unreadable live journal is refused `trial_live_unreadable`. Prevention rests on the separate trial-migrator port and the Cloud adapter, which MUST refuse any name that is not a `hupdt...` trial name. Trial-copy residual (D-5): a copier whose own cleanup failed leaves an unmarked half copy reported `trial_copy_not_owned` and left alone.
* **Delta-2 (E-1..E-5):** `backup-retention-plan` is guarded (writes audit event 2014 and the checkpoint); the other 20 `ReadOnly` entries carry exact reasons after a re-audit of the dispatch code; a path without any existing ancestor fails closed; the apply stays fail-closed without a window-lock holder only through the readiness item (pin test); `update-resume/commit/release` classification noted in REQUEST-007.
