# Windows internal preview: in-place upgrade of an existing installation

**Status: INTERNAL, UNSIGNED preview procedure. DRAFT. NOT VERIFIED: this upgrade has never been executed by us on a real existing installation (not on Windows, not on PostgreSQL 18, not from the owner's older package).** It is not Phase 4.4 / 4.5 (signed updates, installer-integrated backup-before-update, rollback). Nothing here changes data automatically: every step is an explicit operator action, and the first four steps change nothing.

> **PORT SAFETY (added 2026-11-30 after independent review).** PostgreSQL command-line tools default to port 5432, the UNRELATED instance. Every `psql`, `pg_dump`, `pg_restore`, `createdb`, `pg_ctl` and `initdb`-started server command in this document must carry an explicit `-h localhost -p <port>` (live HASM instance, e.g. 55432; throwaway test instance, e.g. 55433), and `PGPORT`, `PGHOST`, `PGPASSWORD`, `PGSERVICE` must not be set in the shell. Where a command below omits the port, add it. `Hasm.Admin` and the API have no port argument: they read `Hasm__Database__Host`, `Hasm__Database__Port`, `Hasm__Database__SystemDatabaseName` from the environment and DEFAULT TO PORT 5432 if `Hasm__Database__Port` is unset, so check these variables (host localhost/127.0.0.1, port 55432) in every shell before running any `Hasm.Admin` command or starting the API (see the guard in the quickstart). In section 6, `createdb` and `pg_restore` need `-h localhost -p 55432 -U <ADMIN_PG_USER>`; in section 2 step 7 every command of the throwaway instance needs `-p 55433`. Also: `migrate-companies` without `--company` can exit 0 while a company is `NotReady`; use `migrate-companies --company <id>` and require the outcome `Migrated` or `UpToDate` AND exit code 0. The shortest procedure for the current test installation is `docs/WINDOWS-UPGRADE-QUICKSTART-2026-11-30.md`.

Scope: an installation created with an older package and the manual procedure of `docs/WINDOWS-PREVIEW.md` section 2 (example: `C:\HASM-Preview`, API `https://localhost:7241`, PostgreSQL 18 on port 55432, company Al Noor Trading, SYP). Target: package from run 46360862654 (main `0e0943d9de726130d473eb8a4207b4f0c34022af`).

A desktop installer alone is NOT a deployment: it contains no backend, no database and no setup. The backend (`backend\Hasm.Api.exe`) and `admin\Hasm.Admin.exe` of the package are replaced by hand, and the database is migrated by hand.

## 0. What the code does (facts from `origin/main`)

| Question | Answer (source) |
|---|---|
| Does the API migrate at startup? | **No.** `Hasm.Admin` header: "Never started by the API"; the API runtime holds no DDL rights. Migrations run only through `Hasm.Admin`. |
| System database upgrade | `Hasm.Admin init-system-db` is idempotent on an existing database ("System database already exists (left unchanged)"; "Schema up to date; N already applied" or "Applied migration(s): ..."). It does NOT recreate it. |
| Company database upgrade | `Hasm.Admin migrate-companies [--company <id>]` applies pending forward-only migrations to every Ready company; per-company outcome UpToDate / Migrated / NotReady / Busy / Failed; exit 8 on partial failure; idempotent. `provision-company` is for new companies ("safe to repeat/resume") and is NOT the upgrade command; do not repeat it, `register-company`, `bootstrap-admin` (refuses when an admin exists) or the key generators. |
| Loader rules (`MigrationRunner`) | Each script in its own transaction, journal with checksum, advisory lock. Refuses: an applied script whose checksum changed; a database containing a migration the binary does not know (database newer than the application: this is what blocks an OLD binary after migration, hence the rollback rule in section 6); a session with `session_replication_role` not `origin`; any switched-off trigger (before and after). Nothing is dropped. Refuses a PostgreSQL superuser migration account (owner decision Q3) unless the development switch is given: use the CREATEDB admin account, not `postgres`. |
| API behaviour with an un-migrated company | `CompanySchemaGate`: if any known migration is missing the company is refused (`company_schema_unmigrated`), fail closed. So run `migrate-companies` BEFORE starting the new API. |
| Migrations on main | System 0001-0042; company 0001-0045. |
| Added since "package of 2026-11-28/29" (older revision NOT established) | Candidates by commit date: system **0042** `audit_head_link` (2026-11-28), company **0042** `audit_head_link` (2026-11-28), company **0043** `replay_epoch_commit`, **0044** `physical_events` (S3b, inert), **0045** `execution_integrity` (S3g, inert, with existing-data test) (all 2026-11-29). Earlier ones are older than 2026-11-28 and may or may not be in the owner's installation. **Do not rely on this list: read the journal (section 3, step 3) and compare.** |
| Existing data | Migrations are additive/inert for these versions (S3b/S3g "inert"; S3g has an existing-data migration test). Not verified on the owner's data. |

### Behaviour changes that matter for an old installation

1. **Audit checkpoints (QA-01).** Before an audited write the API calls `EnsureWritable` on the checkpoint directory (creates it owner-only if absent, rejects broad write ACLs, does a real scratch write). On an existing stream with events and **no** checkpoint the API refuses to write (`audit_baseline_missing`) and nothing is baselined automatically. A baseline is only ever created by a person: `audit-anchor <stream> --establish-baseline` after review. Existing streams WITH checkpoints (the owner's "protected checkpoints") continue unchanged.
2. **ACLs.** On Windows the checkpoint directory is refused if Everyone, BUILTIN\Users or Authenticated Users have write/append/create rights (`audit_checkpoint_permissions`); audit key files are refused if those groups can read them (`audit_key_permissions`). A folder created by hand under `C:\HASM-Preview` normally inherits "Authenticated Users: Modify" from `C:\`, so the old directories may now be refused. Fix explicitly (section 4), never by re-baselining.
3. **CORS (QA-06).** `Cors:AllowedOrigins` must be a list (`Cors__AllowedOrigins__0`, ...), never a single or comma-separated value, and each entry an exact lower-case http/https origin without default port, trailing dot, path, wildcard or whitespace, otherwise the API **does not start**. The only supported desktop origin is `http://tauri.localhost` (`Cors__AllowedOrigins__0=http://tauri.localhost`); `tauri://localhost` is rejected and `https://localhost:7241` is the API's own address, not the desktop's. An old configuration value may be invalid under the new validator: list the `Cors*` variables and remove any single-value `Cors__AllowedOrigins` before starting (section 4 step 3).
4. **Runtime privileges.** The API checks the system and company runtime roles. After migrating, run `grant-system-runtime` and `grant-company-runtime <company-id>` (idempotent, no credential rotation without `--rotate-credential`) so privileges converge to the reviewed catalog. Do not pass `--rotate-credential` during an upgrade.
5. **`audit-readiness`** (read-only; creates NO checkpoint and NO baseline): checks key + checkpoint directory (writes and deletes a scratch probe file only), verifies the system stream and, per Ready company, the access and business streams. Exit 0 all VERIFIED; 6 failed or a permission/availability condition such as `audit_checkpoint_permissions`; 7 incomplete (including "NOT VERIFIED: business stream not checked" when the company runtime credential file is missing). Needs the same `Hasm__Audit__*` and `Hasm__Database__*` variables as the original setup: the admin AND the runtime system credentials and `CompanyCredentialDirectory`. **It does not exist in the owner's old package** (added by PR 291, merged 2026-11-30): run it only with the NEW tool.

## 1. Preconditions and what must stay untouched

Keep (never delete, overwrite or regenerate): the audit key directory and key files (`Hasm__Audit__KeyDirectory`, active key id), the encryption key directory (`Hasm__Encryption__KeyDirectory`), the company credential directory (`Hasm__Database__CompanyCredentialDirectory`), the audit checkpoint directory (`Hasm__Audit__CheckpointDirectory`), attachment directory (`Hasm__Attachments__*`), backend/admin environment or settings, TLS certificate files, the PostgreSQL data directory and port 55432 instance. Do not run `audit-keygen`, `encryption-keygen`, `register-company`, `bootstrap-admin` again. Never run anything from this document against another PostgreSQL instance (port 5432).

Placeholders used below: `<PGBIN>` PostgreSQL 18 bin dir; `<ADMIN_PG_USER>` the CREATEDB admin account; `<SYS_DB>`, `<CO_DB>` physical database names (see step 3 for how to find them; the registry stores them); `<BK>` backup folder, e.g. `C:\HASM-Backup\upgrade-<yyyymmdd-hhmm>` on a volume with enough space.

## STOP RULE (applies to sections 2 and 3)

Any non-zero exit code, any error line, or any result that differs from the expected one in sections 2 (backup) and 3 (compatibility check) means: **STOP. Do not touch the binaries, do not run `init-system-db` / `migrate-companies`, do not start the API. Nothing has been changed yet, so no rollback is needed.** Fix the cause (or ask), then repeat the failed section from its beginning. Check `$LASTEXITCODE` after every external command. Run PowerShell elevated (Administrator) for the icacls steps.

## 2. Backup (before anything is changed)

1. Stop the API (the process or console that runs `Hasm.Api.exe`) and close the desktop app. Leave PostgreSQL running. Confirm no other connections: `SELECT datname, count(*) FROM pg_stat_activity GROUP BY 1;`.
2. **Create and lock down the backup folder FIRST** (it will hold audit keys, the encryption master key, company runtime credentials and checkpoints; under `C:\` a new folder inherits "Authenticated Users: Modify"). One command, same pattern as `Protect-Directory` in `scripts/windows-preview/setup-test-environment.ps1`, by SID (works on localized Windows), elevated:
   ```
   New-Item -ItemType Directory -Force -Path "<BK>" | Out-Null
   $me = [System.Security.Principal.WindowsIdentity]::GetCurrent().Name
   icacls.exe "<BK>" /inheritance:r /remove:g '*S-1-1-0' '*S-1-5-11' '*S-1-5-32-545' '*S-1-5-32-546' /grant:r "${me}:(OI)(CI)F" '*S-1-5-18:(OI)(CI)F' '*S-1-5-32-544:(OI)(CI)F'
   if ($LASTEXITCODE -ne 0) { throw "icacls failed ($LASTEXITCODE): STOP" }
   icacls.exe "<BK>"      # Everyone, Authenticated Users, Users must NOT appear
   ```
   The separate medium must be **NTFS** (FAT/exFAT cannot keep or enforce the ACLs, and `icacls` and `/COPY:DATS` then give no protection). Preferably put `<BK>` (or at least `files\audit-keys`, `files\encryption-keys`, `files\company-credentials`, `globals.sql`) on a separate protected or encrypted medium: keys must not live next to the data backup.
3. Database access without secrets in files: use a password prompt for this shell only, or a `.pgpass` file (`%APPDATA%\postgresql\pgpass.conf`, protected to your account, line `localhost:55432:*:<ADMIN_PG_USER>:<password>`), and delete it afterwards. Example for the prompt: `$env:PGPASSWORD = [System.Net.NetworkCredential]::new('', (Read-Host -AsSecureString 'PostgreSQL password')).Password` and, when finished, `Remove-Item Env:PGPASSWORD`. **PG\* variables must never be present in the API's environment** (the API is started later from a clean shell).
4. Dump every HASM database (custom format) from the 55432 instance:
   ```
   & "<PGBIN>\psql.exe" -h localhost -p 55432 -U <ADMIN_PG_USER> -d postgres -At -c "SELECT datname FROM pg_database WHERE NOT datistemplate AND datname <> 'postgres' ORDER BY 1"
   & "<PGBIN>\pg_dump.exe" -h localhost -p 55432 -U <ADMIN_PG_USER> -Fc -f "<BK>\<db>.dump" <db>      # once per database listed (system + every company); check $LASTEXITCODE -eq 0
   ```
   Roles: `pg_dumpall --globals-only` reads `pg_authid` and **needs a PostgreSQL superuser**; run it only as that account, read-only, and treat `globals.sql` as a secret (it holds password verifiers): `& "<PGBIN>\pg_dumpall.exe" -h localhost -p 55432 -U <SUPERUSER> --globals-only -f "<BK>\globals.sql"`. Without a superuser, use `--no-role-passwords` and note that the runtime roles can be recreated for a restore only: the system runtime login by hand (`CREATE ROLE` as in `docs/WINDOWS-PREVIEW.md` section 2 step 2; `grant-system-runtime` never creates a role) and a company login by `grant-company-runtime <company-id> --rotate-credential` (writes a NEW credential file; never during a normal upgrade).
5. Copy the files with security descriptors (`/COPY:DATS`, not `DAT`, so the protected ACLs are kept; run elevated):
   ```
   robocopy "<audit key dir>"          "<BK>\files\audit-keys"          /E /COPY:DATS /DCOPY:DAT
   robocopy "<encryption key dir>"     "<BK>\files\encryption-keys"     /E /COPY:DATS /DCOPY:DAT
   robocopy "<company credential dir>" "<BK>\files\company-credentials" /E /COPY:DATS /DCOPY:DAT
   robocopy "<checkpoint dir>"         "<BK>\files\audit-checkpoints"   /E /COPY:DATS /DCOPY:DAT
   robocopy "<attachment dir>"         "<BK>\files\attachments"         /E /COPY:DATS /DCOPY:DAT
   robocopy "C:\HASM-Preview\backend"  "<BK>\old-binaries\backend"      /E /COPY:DATS
   robocopy "C:\HASM-Preview\admin"    "<BK>\old-binaries\admin"        /E /COPY:DATS
   ```
   robocopy exit codes 0-7 are success, 8 or more is a failure (STOP). Then verify: `icacls "<BK>\files" /T` shows no Everyone / Authenticated Users / Users entry. Also save the current ACLs for the undo of section 4 step 4: `icacls "<checkpoint dir>" /save "<BK>\acl-checkpoints.txt" /T`, same for the key directories (`/save` records paths relative to the parent: remember the parent for `/restore`). Save the API/Admin environment or settings (names and non-secret values) in `<BK>`.
6. Checksums: `Get-ChildItem "<BK>" -Recurse -File | Get-FileHash -Algorithm SHA256 | Export-Csv "<BK>\SHA256.csv" -NoTypeInformation`. Verify each dump is readable: `pg_restore --list "<BK>\<db>.dump" > $null` (exit 0).
7. **Restore test on a THROWAWAY instance only** (new data directory, different port such as 55433; never the owner's 55432 databases): `initdb`, start, `createdb <test-db>`, then `pg_restore --no-owner --no-privileges --exit-on-error -d <test-db> "<BK>\<db>.dump"` (the options of the code's own `PgBackupTool`; without them the missing roles cause GRANT/OWNER errors). Require exit 0. Compare `SELECT version, name FROM migration_journal ORDER BY version;` and journal row counts with the live databases. Stop and delete the throwaway instance. Status: NOT VERIFIED.
8. Optional, not a substitute: `Hasm.Admin backup-run <root>` writes an encrypted, signed set but needs `Hasm__Backup__*` configuration, a recovery key and a signing key that an old manual install does not have.

## 3. Compatibility check BEFORE migrating (read-only)

The STOP RULE applies. Copy the NEW admin tool to a new folder (e.g. `C:\HASM-Preview\admin-new`; the old folder stays) and use the original admin environment (the checks need the admin AND the runtime system credentials and `Hasm__Database__CompanyCredentialDirectory`, as `audit-readiness` reads each company's runtime credential file; a missing file is reported as NOT VERIFIED and exit 7).

1. **Audit state.** The owner's OLD package predates `audit-readiness` (it arrives with PR 291, merged 2026-11-30). Therefore:
   * with the OLD `Hasm.Admin`: `audit-verify system`, `audit-verify <company-id>`, `audit-verify business:<company-id>` (read-only; exit 0 verified, 6 failed, 7 incomplete). All must be 0.
   * with the NEW `Hasm.Admin` (still before any migration): `audit-readiness`. Record the output. Do not judge it yourself: **the old-tool `audit-verify` runs above must all exit 0, and the new tool's `audit-readiness` in section 4 step 8 (after the migrations) must exit 0 before the API is started.** A non-zero result of the old-tool checks is a STOP; the pre-migration `audit-readiness` output is information to keep, not a gate you may waive.
   * Exit codes: 0 verified; **6 = failed, and also an `AuditUnavailable` condition such as `audit_checkpoint_permissions` / `audit_key_permissions`** (read the code printed on stderr: a permission code means the ACL fix of section 4 step 4, which may be applied straight away (it changes no database and no checkpoint; take the `icacls /save` first) and after which section 3 is repeated from step 1, a verifier finding means STOP and investigate, never repair); 7 = incomplete (missing credential, `no_checkpoints`). A stream with events and **no** checkpoint (`no_checkpoints`) is a STOP needing a review decision: `--establish-baseline` makes the current database content the trusted baseline and must never be run unreviewed.
2. Service state: API stopped (section 2 step 1).
3. Applied migrations, per database (read-only): `SELECT version, name, applied_at FROM migration_journal ORDER BY version;` Record the highest system and company versions; expected after the upgrade: system 42, company 45. A version the new package lacks, or a checksum difference, is refused by the loader (the old build is newer or modified): STOP.
4. Switched-off triggers (the loader aborts on any), per database: `SELECT tgrelid::regclass, tgname, tgenabled FROM pg_trigger WHERE NOT tgisinternal AND tgenabled NOT IN ('O','A');` and `SELECT evtname, evtenabled FROM pg_event_trigger WHERE evtenabled <> 'O';` must both return no rows.
5. Use the CREATEDB admin login, not a PostgreSQL superuser (refused).

## 4. Upgrade steps (only after sections 2 and 3 passed)

1. API stopped; desktop app closed; backup complete and verified.
2. Replace binaries: extract the new package into a NEW folder and verify its integrity files (`SHA256SUMS.txt` for the package contents, `HASM-Backend-win-x64.zip.sha256` for the backend zip, the `.sha256` of the installer). Rename the old `backend` and `admin` to `backend.old-<date>` / `admin.old-<date>` and put the new ones in place. Do not copy new files over old ones (stale DLLs). Keep your environment/settings: the package `appsettings.json` has an empty CORS list and no secrets.
3. **CORS and configuration check (the API does not start otherwise).** The only supported desktop origin is `http://tauri.localhost`. In the shell that starts the API:
   ```
   Get-ChildItem Env: | Where-Object Name -like 'Cors*' | Format-Table Name, Value
   ```
   Remove any single-value `Cors__AllowedOrigins` (and any comma-separated value), and set exactly `Cors__AllowedOrigins__0=http://tauri.localhost` (list form; add `__1`, ... only for further exact origins you really use). `tauri://localhost` and `https://localhost:7241` are NOT the desktop origin (the latter is the API's own address) and the first is rejected by the startup validator; an old value copied from the previous configuration may also be invalid. Keep `Hasm__Audit__*`, `Hasm__Encryption__*`, `Hasm__Attachments__*`, `Hasm__Database__*` unchanged. The API environment must not contain `Hasm__Database__Admin*`, `Hasm__Database__RoleAdmin*`, `PG*` or bootstrap/setup variables (use a clean shell).
4. **ACL correction (only if a check or the API reported `audit_checkpoint_permissions` / `audit_key_permissions`).** Apply to the checkpoint directory, the audit key directory AND the key files inside it (the key check reads the files; also the encryption key directory), elevated, one command per path, never `/inheritance:r` as a separate first step (a failing grant would leave an empty ACL). Pattern of `Protect-Directory`:
   ```
   icacls.exe "<checkpoint dir>" /save "<BK>\acl-checkpoint.txt" /T          # undo data, taken first
   $me = [System.Security.Principal.WindowsIdentity]::GetCurrent().Name       # the account that runs API and Admin; add the service account the same way if different
   icacls.exe "<checkpoint dir>" /inheritance:r /remove:g '*S-1-1-0' '*S-1-5-11' '*S-1-5-32-545' '*S-1-5-32-546' /grant:r "${me}:(OI)(CI)F" '*S-1-5-18:(OI)(CI)F' '*S-1-5-32-544:(OI)(CI)F'
   if ($LASTEXITCODE -ne 0) { throw "icacls failed ($LASTEXITCODE): STOP" }
   icacls.exe "<checkpoint dir>" /T                                            # no Everyone / Authenticated Users / Users, no unresolved identity
   ```
   Key FILES and key directories: for a key DIRECTORY use the same command but grant read only where the key is not being generated; for each key FILE grant WITHOUT `(OI)(CI)` (inheritance flags are for directories only), e.g. `icacls.exe "<key file>" /inheritance:r /remove:g '*S-1-1-0' '*S-1-5-11' '*S-1-5-32-545' '*S-1-5-32-546' /grant:r "${me}:R" '*S-1-5-18:F' '*S-1-5-32-544:F'` (check `$LASTEXITCODE`). Repeat for `<audit key dir>` and each file in it (`icacls "<audit key dir>\*"` to list), and for the encryption key directory. Undo (restores the saved descriptors, run on the PARENT directory): `icacls.exe "<parent of dir>" /restore "<BK>\acl-checkpoint.txt"`. Re-run the audit check afterwards. NOT VERIFIED on Windows. Never delete checkpoint files and never run `--establish-baseline` to "fix" a permission error.
5. `Hasm.Admin init-system-db` (expect "System database already exists (left unchanged)" and "Applied migration(s): ..." or "Schema up to date").
6. `Hasm.Admin migrate-companies` (expect `Migrated` or `UpToDate` for the Al Noor company; `Failed` / `Busy` / `NotReady`, exit 8 or 4: do not start the API, section 6).
7. `Hasm.Admin grant-system-runtime`, then `Hasm.Admin grant-company-runtime <company-id>` (no `--rotate-credential`).
8. `Hasm.Admin audit-readiness` with the NEW binary: must report "COMPLETE", exit 0. Otherwise do not start the API.
9. Start the new API from a clean shell with the runtime-only environment. Checks: `Invoke-RestMethod https://localhost:7241/api/v1/health` (liveness) and `.../health/ready` (`ready`; `database_unavailable` = 503). A company refused with `company_schema_unmigrated` means step 6 did not complete.
10. Install the new desktop installer (section 5), start the app, sign in (password and TOTP; the desktop session is not persisted).
11. Verify the preserved scenario (`docs/MANUAL-QA-2026-11-29.md`, compared with the pre-upgrade exports): JV-2026-000001 (Dr 1101 Cash 10,000,000 / Cr 3101 Capital 10,000,000), JV-2026-000002 (Dr 5202 Rent 500,000 / Cr 1101 500,000), cash 9,500,000, total assets 9,500,000, fiscal years, chart of accounts, classification version 1, users and company membership unchanged. Then run `audit-readiness` again. Do NOT create test records in the real company: **any write is permanent and audited**; a sign-in already produces an audited event and is enough to prove the checkpoint path (the checkpoint file grows). If the owner wants a write test, do it only in a copy restored on the throwaway instance.

## 5. Desktop installer over the old installation

* The package is an NSIS installer for "HASM Preview" (unsigned; SmartScreen warns). The CI smoke test (hosted `windows-latest`, NOT a clean VM and NOT the owner's machine) covers silent install, launch, uninstall and that sibling/foreign files and `%APPDATA%`/`%LOCALAPPDATA%` canaries survive; it states that silent uninstall keeps app data. **Installing a newer version over an existing one was NOT tested** (no upgrade smoke step). Conservative path: use Apps > uninstall of the old HASM Preview (it removes only app-owned files and does not touch PostgreSQL, keys or checkpoints per the design and CI canaries), then run the new setup. The desktop app holds no business data and no token on disk, so nothing in it needs to be migrated.
* If the new installer's version string changes the product identity or install folder, two entries may appear in Apps: remove the old one only after the new one starts.
* The default build talks to `https://localhost:7241`; a package built for another address needs the matching exact origin in the CORS list.

## 6. Rollback

The loader refuses a database newer than the binary, so rolling back binaries alone does NOT work once step 5/6 of section 4 succeeded: the old API is refused by its schema gate. Rollback is a full restore, performed by an operator, NOT automated. If the failure occurred in sections 2-3 nothing was changed and no rollback is needed.

1. Stop API and app (clean shell, `PG*` removed afterwards).
2. Keep the failed state for analysis: terminate connections, then `ALTER DATABASE <db> RENAME TO <db>_failed_<date>` (do not drop without owner acceptance).
3. Restore every dump **as `<ADMIN_PG_USER>` (the migration/owner account, not a superuser and not the runtime role)** so the SECURITY DEFINER functions and objects keep that account as owner (`--no-owner` gives ownership to the connecting user): `createdb ... <db>`; `pg_restore --no-owner --no-privileges --exit-on-error --single-transaction -d <db> "<BK>\<db>.dump"`; require exit 0 (a failure inside the single transaction leaves the new database empty: STOP). Without `--no-privileges` the missing roles produce GRANT errors; with it, privileges are not restored, so afterwards run the OLD package's `grant-system-runtime` and `grant-company-runtime <company-id>` to converge them. Roles lost (`pg_roles` lacks them): replay `globals.sql` as the superuser, or, for a company role only, `grant-company-runtime <company-id> --rotate-credential` (writes a new credential file). `grant-system-runtime` never creates a role: the system runtime login must already exist (recreate it with `CREATE ROLE ... LOGIN NOSUPERUSER ...` as in `docs/WINDOWS-PREVIEW.md` section 2 step 2, or restore `globals.sql`) before it can converge privileges.
4. Restore the key, credential, checkpoint and attachment directories from `<BK>\files` with ACLs. `/DCOPY:DAT` does not carry folder ACLs, so FIRST protect each (empty or recreated) target folder with the one-command `icacls` pattern of section 4 step 4 (or restore the saved descriptors with `icacls <parent> /restore`), THEN copy: `robocopy "<BK>\files\audit-checkpoints" "<checkpoint dir>" /E /COPY:DATS /DCOPY:DAT` (same for the others; elevated; exit code below 8). Checkpoints MUST match the database state: a database restored without its checkpoints, or checkpoints newer than the database, fails verification as truncated or forked. Then check `icacls` on the restored directories (no broad groups).
5. Put the old `backend` / `admin` folders back, start the old API from a clean shell, check `/health` and `/health/ready`, sign in.
6. Verification: the old tool has no `audit-readiness`; run its `audit-verify system`, `audit-verify <company-id>`, `audit-verify business:<company-id>` (all exit 0), or the new tool's `audit-readiness` only if the restored database is at the migration level the new tool expects. A restore on the real databases has NOT been tested: do the throwaway restore test first.

## 7. Gaps (honest list)

* No installer-integrated upgrade, no compatibility pre-check inside any tool (this document composes `audit-readiness`, the journal query and `init-system-db`/`migrate-companies`), no automatic backup before migrating, no automated rollback.
* No Windows service management for the API; no managed certificate, secrets or configuration wizard; no signed packages; no signed update packages.
* PostgreSQL 18: only manually confirmed by the owner; the preview documentation and CI target PostgreSQL 16. NOT VERIFIED with our tests.
* The older package's revision is not established; the migration range of the owner's installation is unknown until step 3.3.
* The upgrade has never been run by us on a real existing installation. Clean install and upgrade are separate validations: (a) clean install = `docs/WINDOWS-PREVIEW.md` section 2 on an empty instance with the new package; (b) upgrade = this document on a COPY (restore the owner's backup into a second instance/folder set) before the real one.
* Hasm.Admin has no read-only "pending migrations" listing; the journal query is the check.

## 8. Checks the owner must run (record each result; any failure in 1-2 is a STOP, nothing changed)

1. Before: scenario numbers (cash 9,500,000, journals 1 and 2, classification v1) exported; old-tool `audit-verify` for system, company and business streams exit 0; new-tool `audit-readiness` output recorded; journal versions (`migration_journal`) noted; trigger queries return no rows.
2. Backup: `<BK>` locked down (no broad groups); each `pg_dump` exit 0; `pg_restore --list` exit 0; `SHA256.csv` exists; throwaway restore with `--no-owner --no-privileges --exit-on-error` exit 0 and same journal versions and journal counts; keys stored separately and protected.
3. After `init-system-db` and `migrate-companies`: outcomes as expected; journal system max 42 and company max 45; trigger queries return no rows.
4. New `audit-readiness`: exit 0, "COMPLETE", every stream VERIFIED (system, company, business) with the same record counts or more.
5. CORS list shows only `Cors__AllowedOrigins__0=http://tauri.localhost`; API starts; `/health` healthy; `/health/ready` ready.
6. Login (password + TOTP), company opens, fiscal years, chart, journals JV-2026-000001/2 identical, balance sheet 9,500,000, classification version 1, users and audit history visible.
7. `audit-readiness` still exit 0 after the sign-in (checkpoint file grew). No test writes in the real company.
8. Desktop: installer SHA-256 matches its `.sha256`; app starts and connects without a certificate warning.
9. Rollback rehearsal on the throwaway copy (restore dumps + old binaries + old keys/checkpoints with `/COPY:DATS`) shows the old state.
