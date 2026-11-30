# Windows internal preview: in-place upgrade of an existing installation

**Status: INTERNAL, UNSIGNED preview procedure. DRAFT. NOT VERIFIED: this upgrade has never been executed by us on a real existing installation (not on Windows, not on PostgreSQL 18, not from the owner's older package).** It is not Phase 4.4 / 4.5 (signed updates, installer-integrated backup-before-update, rollback). Nothing here changes data automatically: every step is an explicit operator action, and the first four steps change nothing.

Scope: an installation created with an older package and the manual procedure of `docs/WINDOWS-PREVIEW.md` section 2 (example: `C:\HASM-Preview`, API `https://localhost:7241`, PostgreSQL 18 on port 55432, company Al Noor Trading, SYP). Target: package from run 46360862654 (main `0e0943d9de726130d473eb8a4207b4f0c34022af`).

A desktop installer alone is NOT a deployment: it contains no backend, no database and no setup. The backend (`backend\Hasm.Api.exe`) and `admin\Hasm.Admin.exe` of the package are replaced by hand, and the database is migrated by hand.

## 0. What the code does (facts from `origin/main`)

| Question | Answer (source) |
|---|---|
| Does the API migrate at startup? | **No.** `Hasm.Admin` header: "Never started by the API"; the API runtime holds no DDL rights. Migrations run only through `Hasm.Admin`. |
| System database upgrade | `Hasm.Admin init-system-db` is idempotent on an existing database ("System database already exists (left unchanged)"; "Schema up to date; N already applied" or "Applied migration(s): ..."). It does NOT recreate it. |
| Company database upgrade | `Hasm.Admin migrate-companies [--company <id>]` applies pending forward-only migrations to every Ready company; per-company outcome UpToDate / Migrated / NotReady / Busy / Failed; exit 8 on partial failure; idempotent. `provision-company` is for new companies ("safe to repeat/resume") and is NOT the upgrade command; do not repeat it, `register-company`, `bootstrap-admin` (refuses when an admin exists) or the key generators. |
| Loader rules (`MigrationRunner`) | Each script in its own transaction, journal with checksum, advisory lock. Refuses: an applied script whose checksum changed; a database containing a migration the binary does not know (database newer than the application: this is what blocks an OLD binary after migration, hence the rollback rule in section 6); a session with `session_replication_role` not `origin`; any switched-off trigger (before and after). Nothing is dropped. Refuses a PostgreSQL superuser migration account (owner decision Q3) unless the development switch is given: use the CREATEDB admin account, not `postgres`. |
| API behaviour with an un-migrated company | `CompanySchemaGate`: if any known migration is missing the company is refused (`schema_unmigrated`), fail closed. So run `migrate-companies` BEFORE starting the new API. |
| Migrations on main | System 0001-0042; company 0001-0045. |
| Added since "package of 2026-11-28/29" (older revision NOT established) | Candidates by commit date: system **0042** `audit_head_link` (2026-11-28), company **0042** `audit_head_link` (2026-11-28), company **0043** `replay_epoch_commit`, **0044** `physical_events` (S3b, inert), **0045** `execution_integrity` (S3g, inert, with existing-data test) (all 2026-11-29). Earlier ones are older than 2026-11-28 and may or may not be in the owner's installation. **Do not rely on this list: read the journal (section 3, step 3) and compare.** |
| Existing data | Migrations are additive/inert for these versions (S3b/S3g "inert"; S3g has an existing-data migration test). Not verified on the owner's data. |

### Behaviour changes that matter for an old installation

1. **Audit checkpoints (QA-01).** Before an audited write the API calls `EnsureWritable` on the checkpoint directory (creates it owner-only if absent, rejects broad write ACLs, does a real scratch write). On an existing stream with events and **no** checkpoint the API refuses to write (`audit_baseline_missing`) and nothing is baselined automatically. A baseline is only ever created by a person: `audit-anchor <stream> --establish-baseline` after review. Existing streams WITH checkpoints (the owner's "protected checkpoints") continue unchanged.
2. **ACLs.** On Windows the checkpoint directory is refused if Everyone, BUILTIN\Users or Authenticated Users have write/append/create rights (`audit_checkpoint_permissions`); audit key files are refused if those groups can read them (`audit_key_permissions`). A folder created by hand under `C:\HASM-Preview` normally inherits "Authenticated Users: Modify" from `C:\`, so the old directories may now be refused. Fix explicitly (section 4), never by re-baselining.
3. **CORS (QA-06).** `Cors:AllowedOrigins` must be a list (`Cors__AllowedOrigins__0`, `__1`, ...), never a single or comma-separated value, and each entry an exact lower-case origin such as `https://localhost:7241` or `tauri://localhost` equivalent actually used by the desktop build (no default port, trailing dot, path, wildcard or whitespace). Otherwise the API **does not start** (exception at startup). Take the exact origin from your current configuration; do not guess.
4. **Runtime privileges.** The API checks the system and company runtime roles. After migrating, run `grant-system-runtime` and `grant-company-runtime <company-id>` (idempotent, no credential rotation without `--rotate-credential`) so privileges converge to the reviewed catalog. Do not pass `--rotate-credential` during an upgrade.
5. **`audit-readiness`** (read-only; creates NO checkpoint and NO baseline): checks key + checkpoint directory (writes and deletes a scratch probe file only), verifies the system stream and, per Ready company, the access and business streams. Exit 0 all VERIFIED; 6 failed; 7 incomplete (including "NOT VERIFIED: business stream not checked" when the company runtime credential file is missing). Needs the same `Hasm__Audit__*` and `Hasm__Database__*` variables as the original setup, including `CompanyCredentialDirectory`.

## 1. Preconditions and what must stay untouched

Keep (never delete, overwrite or regenerate): the audit key directory and key files (`Hasm__Audit__KeyDirectory`, active key id), the encryption key directory (`Hasm__Encryption__KeyDirectory`), the company credential directory (`Hasm__Database__CompanyCredentialDirectory`), the audit checkpoint directory (`Hasm__Audit__CheckpointDirectory`), attachment directory (`Hasm__Attachments__*`), backend/admin environment or settings, TLS certificate files, the PostgreSQL data directory and port 55432 instance. Do not run `audit-keygen`, `encryption-keygen`, `register-company`, `bootstrap-admin` again. Never run anything from this document against another PostgreSQL instance (port 5432).

Placeholders used below: `<PGBIN>` PostgreSQL 18 bin dir; `<ADMIN_PG_USER>` the CREATEDB admin account; `<SYS_DB>`, `<CO_DB>` physical database names (see step 3 for how to find them; the registry stores them); `<BK>` backup folder, e.g. `C:\HASM-Backup\upgrade-<yyyymmdd-hhmm>` on a volume with enough space.

## 2. Backup (before anything is changed)

1. Stop the API (the process or console that runs `Hasm.Api.exe`), and close the desktop app. Leave PostgreSQL running. Confirm no connections other than yours: `SELECT datname, count(*) FROM pg_stat_activity GROUP BY 1;`.
2. Read the password for this shell only: `$env:PGPASSWORD = (Read-Host -AsSecureString ... | convert)`; never write it into a file, clear it afterwards (`Remove-Item Env:PGPASSWORD`).
3. Dump every HASM database (custom format) from the 55432 instance:
   ```
   & "<PGBIN>\psql.exe" -h localhost -p 55432 -U <ADMIN_PG_USER> -d postgres -At -c "SELECT datname FROM pg_database WHERE NOT datistemplate AND datname <> 'postgres' ORDER BY 1"
   & "<PGBIN>\pg_dump.exe" -h localhost -p 55432 -U <ADMIN_PG_USER> -Fc -f "<BK>\<db>.dump" <db>      # once per database listed (system + every company)
   & "<PGBIN>\pg_dumpall.exe" -h localhost -p 55432 -U <ADMIN_PG_USER> --globals-only -f "<BK>\globals.sql"   # roles (runtime/company roles); contains password verifiers: protect like a secret
   ```
   `pg_dump` run by an account with insufficient rights on a database reports an error: stop and fix before continuing. Exit code of each command must be 0.
4. Copy the files (read-only copy; keep the originals):
   ```
   robocopy "<keys dir audit>"      "<BK>\files\audit-keys"        /E /COPY:DAT
   robocopy "<keys dir encryption>" "<BK>\files\encryption-keys"   /E /COPY:DAT
   robocopy "<company credential dir>" "<BK>\files\company-credentials" /E /COPY:DAT
   robocopy "<checkpoint dir>"      "<BK>\files\audit-checkpoints" /E /COPY:DAT
   robocopy "<attachment dir>"      "<BK>\files\attachments"       /E /COPY:DAT
   robocopy "C:\HASM-Preview\backend" "<BK>\old-binaries\backend" /E ; robocopy "C:\HASM-Preview\admin" "<BK>\old-binaries\admin" /E
   ```
   Also save the API/Admin environment/settings (names and non-secret values; secrets only to the same protected location) and the list of current ACLs: `icacls "<checkpoint dir>" /save "<BK>\acl-checkpoints.txt" /T`, same for the key directories. robocopy exit codes 0-7 are success.
5. Checksums: `Get-ChildItem <BK> -Recurse -File | Get-FileHash -Algorithm SHA256 | Export-Csv "<BK>\SHA256.csv" -NoTypeInformation`. Verify the dumps are readable: `pg_restore --list "<BK>\<db>.dump" > $null` (exit 0).
6. Keys must be kept in a separate protected place from the data backup (decision recorded in `Hasm.Admin` help: "back up SEPARATELY from the data"). Without the encryption keys, encrypted attachments/imports in a backup are unreadable.
7. **Restore test on a THROWAWAY instance only** (new data directory, different port, e.g. 55433; never the owner's 55432 databases): `initdb`, start it, `createdb`, `pg_restore --no-owner -d <throwaway-db> "<BK>\<db>.dump"` for each dump, then `SELECT version, name FROM <migration journal table> ORDER BY 1` and a row count of the journal entries/journals table against the live databases. Stop and delete the throwaway instance afterwards. Status: NOT VERIFIED.
8. Optional extra (not a substitute): `Hasm.Admin backup-run <root>` writes an encrypted, signed set but needs the backup configuration (`Hasm__Backup__*`, recovery key, signing key) that an old manual install does not have; do not set it up during the upgrade window.

## 3. Compatibility check BEFORE migrating (read-only)

With the NEW `admin\Hasm.Admin.exe` (copied to a new folder, e.g. `C:\HASM-Preview\admin-new`; keep the old folder) and the original admin environment:

1. `Hasm.Admin audit-readiness` with the OLD configuration. Expected for an untouched old installation: system, company access and business streams `VERIFIED` and "Audit readiness: COMPLETE". Exit 6 (failed) = stop: do not upgrade, restore nothing, investigate (the verifier names the finding code). Exit 7 with `audit_checkpoint_permissions` / `audit_key_permissions` = ACL issue, see step 4 of section 4 (this is a configuration fault, not data damage). Exit 7 / "no_checkpoints" on a stream with events = the old install never wrote checkpoints for that stream: STOP, this needs an owner/review decision (`--establish-baseline` makes the current database content the trusted baseline; never run it unreviewed).
2. Service state: the API is stopped (section 2 step 1).
3. Applied migrations (read-only SQL, per database):
   `SELECT version, name, applied_at FROM <migration journal table> ORDER BY version;` The journal table name is `SystemSchema.MigrationJournalTable` in the code (look it up in `src/backend/Hasm.Infrastructure/SystemDatabase/SystemSchema.cs` of the commit, or `\dt` in the database). Record the highest system and company versions. Expected after upgrade: system 42, company 45. If the journal holds a version the new package lacks, or a checksum differs, the loader will refuse (the old package is then a NEWER or modified build: stop).
4. Triggers: the loader aborts if any trigger is switched off (`SELECT tgrelid::regclass, tgname, tgenabled FROM pg_trigger WHERE NOT tgisinternal AND tgenabled <> 'O';` must return no rows).
5. Admin account: use the CREATEDB admin login, not a PostgreSQL superuser (refused).

## 4. Upgrade steps (after sections 2 and 3 passed)

1. API stopped; desktop app closed; backup complete and verified.
2. Replace binaries: extract the new package into a NEW folder, verify `manifest.sha256`, then rename the old `backend` and `admin` to `backend.old-<date>` / `admin.old-<date>` and move the new ones into place. Do not copy new files over old ones (stale DLLs). Do not overwrite settings: the package `appsettings.json` has an empty CORS list and no secrets; configuration comes from your environment variables.
3. Configuration check: `Cors__AllowedOrigins__0=<exact origin>` (list form), `Hasm__Audit__*`, `Hasm__Encryption__*`, `Hasm__Attachments__*`, `Hasm__Database__*` unchanged. API environment must not contain admin variables (`Hasm__Database__Admin*`, `RoleAdmin*`, `PG*`, bootstrap/setup variables).
4. ACL correction (only if section 3 step 1 or the API reported `*_permissions`). Manual, explicit, reversible with the saved ACL file:
   ```
   icacls "<checkpoint dir>" /inheritance:r
   icacls "<checkpoint dir>" /grant:r "<API/Admin account>:(OI)(CI)M" "SYSTEM:(OI)(CI)F" "BUILTIN\Administrators:(OI)(CI)F"
   icacls "<audit key dir>" /inheritance:r
   icacls "<audit key dir>" /grant:r "<API/Admin account>:(OI)(CI)R" "BUILTIN\Administrators:(OI)(CI)F"
   ```
   (the audit key dir needs write for the account only while `audit-keygen` runs; the same account runs API and Admin in the preview.) Check with `icacls <dir>`; Everyone, Authenticated Users and Users must not appear. Re-run `audit-readiness`. NOT VERIFIED on Windows; `scripts/windows-preview/setup-helpers.ps1` contains the reference ACL logic for fresh installs (`-ServiceAccount`), but has no "existing installation" mode. Never delete checkpoint files and never run `--establish-baseline` to "fix" a permission error.
5. `Hasm.Admin init-system-db` (expect "System database already exists (left unchanged)" and "Applied migration(s): ...").
6. `Hasm.Admin migrate-companies` (expect `Migrated` for the Al Noor company; any `Failed`/`Busy`/`NotReady`: stop, do not start the API, go to section 6).
7. `Hasm.Admin grant-system-runtime`, then `Hasm.Admin grant-company-runtime <company-id>` (no `--rotate-credential`).
8. `Hasm.Admin audit-readiness` with the NEW binary: must end "COMPLETE", exit 0. Not 0: do not start the API.
9. Start the new API with the runtime-only environment. Checks: `Invoke-RestMethod https://localhost:7241/api/v1/health` (healthy, liveness only) and `.../health/ready` (`ready`; `database_unavailable` = 503).
10. Install the new desktop installer over the old one (see section 5), start the app, sign in (password and TOTP; the desktop session is not persisted).
11. Verify the preserved scenario (`docs/MANUAL-QA-2026-11-29.md`, as entered by the owner; compare to the pre-upgrade screenshots/exports): JV-2026-000001 (Dr 1101 Cash 10,000,000 / Cr 3101 Capital 10,000,000), JV-2026-000002 (Dr 5202 Rent 500,000 / Cr 1101 500,000), cash 9,500,000, total assets 9,500,000, fiscal years, chart of accounts, classification version 1, users and company membership unchanged. Then one audited write (for example open and save a harmless draft) to prove checkpoints still anchor, and `audit-readiness` again.

## 5. Desktop installer over the old installation

* The package is an NSIS installer for "HASM Preview" (unsigned; SmartScreen warns). The CI smoke test (hosted `windows-latest`, NOT a clean VM and NOT the owner's machine) covers silent install, launch, uninstall and that sibling/foreign files and `%APPDATA%`/`%LOCALAPPDATA%` canaries survive; it states that silent uninstall keeps app data. **Installing a newer version over an existing one was NOT tested** (no upgrade smoke step). Conservative path: use Apps > uninstall of the old HASM Preview (it removes only app-owned files and does not touch PostgreSQL, keys or checkpoints per the design and CI canaries), then run the new setup. The desktop app holds no business data and no token on disk, so nothing in it needs to be migrated.
* If the new installer's version string changes the product identity or install folder, two entries may appear in Apps: remove the old one only after the new one starts.
* The default build talks to `https://localhost:7241`; a package built for another address needs the matching exact origin in the CORS list.

## 6. Rollback

The loader refuses a database newer than the binary, so rolling back binaries alone does NOT work after step 5/6 succeeded: the old API will be refused by its schema gate. Rollback is therefore a full restore, performed by an operator and NOT automated:

1. Stop API and app. 2. Keep the failed state for analysis: rename (do not drop) the databases `ALTER DATABASE <db> RENAME TO <db>_failed_<date>` after terminating connections, or, if space is short and the owner accepts it, drop after the review. 3. Restore every dump: `createdb ... <db>`; `pg_restore --no-owner -d <db> "<BK>\<db>.dump"`; replay globals only if roles were lost (`psql -f globals.sql`), then re-run the OLD package's `grant-system-runtime` / `grant-company-runtime <company-id>` so privileges match the old catalog. 4. Restore the key, credential, checkpoint (with the saved ACL) and attachment directories from `<BK>\files` (checkpoints MUST match the database state: a database restored without its checkpoints, or checkpoints newer than the database, fails verification as truncated/fork). 5. Put the old `backend`/`admin` folders back, start the old API, health/ready, sign in. 6. Re-run `audit-readiness` of the old tool. A restore on the real databases has NOT been tested; do the throwaway restore test first.

## 7. Gaps (honest list)

* No installer-integrated upgrade, no compatibility pre-check inside any tool (this document composes `audit-readiness`, the journal query and `init-system-db`/`migrate-companies`), no automatic backup before migrating, no automated rollback.
* No Windows service management for the API; no managed certificate, secrets or configuration wizard; no signed packages; no signed update packages.
* PostgreSQL 18: only manually confirmed by the owner; the preview documentation and CI target PostgreSQL 16. NOT VERIFIED with our tests.
* The older package's revision is not established; the migration range of the owner's installation is unknown until step 3.3.
* The upgrade has never been run by us on a real existing installation. Clean install and upgrade are separate validations: (a) clean install = `docs/WINDOWS-PREVIEW.md` section 2 on an empty instance with the new package; (b) upgrade = this document on a COPY (restore the owner's backup into a second instance/folder set) before the real one.
* Hasm.Admin has no read-only "pending migrations" listing; the journal query is the check.

## 8. Checks the owner must run (record each result)

1. Before: scenario numbers (cash 9,500,000, journals 1 and 2, classification v1) screenshot/exported; `audit-readiness` exit 0 with the old binary; journal versions noted.
2. Backup: each `pg_dump` exit 0; `pg_restore --list` exit 0; `SHA256.csv` exists; throwaway restore shows the same journal versions and journal counts; keys stored separately.
3. After `init-system-db` and `migrate-companies`: outcomes as expected; journal system max 42 and company max 45; no row in the switched-off-trigger query.
4. New `audit-readiness`: exit 0, "COMPLETE", every stream VERIFIED (system, company, business) with the same record counts or more.
5. API starts (CORS valid), `/health` healthy, `/health/ready` ready.
6. Login (password + TOTP), company opens, fiscal years, chart, journals JV-2026-000001/2 identical, balance sheet 9,500,000, classification version 1, users and audit history visible.
7. One audited write succeeds; `audit-readiness` still exit 0 afterwards; checkpoint file lines increased.
8. Desktop: installer SHA-256 matches the `.sha256` file; app starts, connects without a certificate warning.
9. Rollback rehearsal on the throwaway copy (restore dumps + old binaries + old keys/checkpoints) shows the old state.
