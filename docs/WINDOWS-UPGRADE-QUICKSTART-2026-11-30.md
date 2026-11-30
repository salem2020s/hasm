# HASM Windows test upgrade: shortest safe procedure for the existing `vm-test` installation (2026-11-30)

**Status: INTERNAL, UNSIGNED.** Two paths: the **guided helper** (section A, rehearsed on a hosted Windows runner, see below for exactly what that proves) and the **manual procedure** (sections 0 to 5 and Rollback), which is the reviewed procedure of `docs/WINDOWS-UPGRADE-PREVIEW.md` reduced to the commands your installation needs and remains the fallback. Neither has been executed by us on a real Windows 11 + PostgreSQL 18.6 installation.

Nothing here regenerates keys, creates audit baselines, recreates users, creates a company, drops a database or touches the PostgreSQL instance on port 5432. Everything stays on the HASM instance on port **55432**.

**STOP RULE.** Any non-zero exit code, any error line, or any result that differs from "expected" in sections 0 to 2 means: stop, change nothing more, and report the output. Sections 0 to 2 do not change your installation (they create the backup and read; the only exception is the ACL correction of step 2.2, which you apply only if it is reported as needed). From section 3 on the installation IS changed: a failure there means Rollback.

**PORT SAFETY (read first).** PostgreSQL tools (`psql`, `pg_dump`, `pg_restore`, `createdb`, `pg_ctl`) default to port **5432**, the unrelated instance. Every command below therefore carries an explicit `-h localhost -p <port>`: **55432** for your live HASM instance, **55433** for the throwaway test instance. Before you start, run `Get-ChildItem Env:PG*` and remove `PGPORT`, `PGHOST`, `PGPASSWORD`, `PGSERVICE` from this shell if present (`Remove-Item Env:PGPORT`), and never type a command from this page without its `-p`. Never run anything against 5432.

**`Hasm.Admin` and the API do not take a port argument.** They read the PostgreSQL host, port and system-database name from the environment variables `Hasm__Database__Host`, `Hasm__Database__Port`, `Hasm__Database__SystemDatabaseName` and **default to port 5432 when `Hasm__Database__Port` is not set**. So in EVERY shell in which you run `Hasm.Admin` (sections 2, 4) or start the API (section 5) run this guard first, with the same environment you used at setup (your launch script sets these variables); it prints no password:
```
'{0} | {1} | {2}' -f $env:Hasm__Database__Host, $env:Hasm__Database__Port, $env:Hasm__Database__SystemDatabaseName
if ($env:Hasm__Database__Port -ne '55432' -or $env:Hasm__Database__Host -notin @('localhost','127.0.0.1')) { throw 'STOP: this shell does not point at the HASM instance on 55432' }
```
If it throws, do not run any `Hasm.Admin` command: fix the environment (copy the values from your launch script) and run the guard again.

Your environment (as you described it): Windows 11 `vm-test`, `C:\HASM-Preview`, PostgreSQL 18.6 HASM instance on 55432, API `https://localhost:7241`, company Al Noor Trading Company (base currency SYP).

Placeholders you fill from your own installation (found as described): `<PGBIN>` PostgreSQL 18 `bin` folder; `<ADMIN_PG_USER>` the non-superuser CREATEDB account used at setup; `<BK>` a NEW backup folder on an NTFS drive other than the database drive; `<NEW>` the folder where you extract the new package; key/credential/checkpoint folders = the values of `Hasm__Audit__KeyDirectory`, `Hasm__Encryption__KeyDirectory`, the company credential folder, the checkpoint folder and the attachment folder in your launch script.

## A. Guided helper (`upgrade-hasm.ps1`), the rehearsed path

**What is proven (hosted rehearsal, workflow `windows-upgrade-rehearsal`, run 46497670314 on branch head 8ac693b7, all steps green):** on a hosted `windows-latest` runner with **PostgreSQL 17 on a throwaway port (not 18.6, not your VM, not your data)**, an installation created by an OLD package (commit 0e0943d9) with a company, base currency SYP, chart, fiscal year and one posted journal (seeded through the old API, administrator with TOTP) was upgraded to a newer package with `-Preflight`, `-Upgrade`, then rolled back with `-Rollback` (binaries only; correctly refuses to start the old API on migrated databases, exit 6) and `-Rollback -RestoreDatabases` (typed confirmation; a wrong confirmation is refused). Verified: same company/journal/accounts/fiscal years readable after upgrade AND after rollback, audit keys, encryption keys, company credentials and audit checkpoint files byte-identical, old-tool `audit-verify` exit 0, sign-in with password + the SAME TOTP secret works on the upgraded API, CORS single-value form converted to the list form (all origins kept), no secret in the transcript or console, port-5432 refusal and missing-administrator refusal exit 2.

**What is NOT proven:** PostgreSQL 18.6, your VM, your real data; **an elevated shell without `-AllowElevatedApi`** (the rehearsal passes it; from your elevated shell the helper finishes files and databases, exits **5** with `api-start-deferred` and prints a `-StartApi` command to run from a NON-elevated shell: that deferred path and `-StartApi` were NOT run); interactive password prompts (the rehearsal supplied passwords through `HASM_UPGRADE_*` variables, `-NonInteractive`); Windows PowerShell 5.1 for the full flow (unit tests ran under 5.1 and 7, the rehearsal under PowerShell 7); the desktop installer over an old install on your VM.

**Conditions for using the helper on your real installation (from the independent review of PR 333):** (1) use ONLY a package built from a `main` commit that includes the merge of PR 333 (the delivery message names the package run and commit); a package built from `a5c0204a` or earlier does NOT contain the helper, and one built before PR 333 contains the helper WITHOUT its first-execution fixes (do not use it). (2) Run from an elevated shell of the SAME Windows account that ran the original setup: `-WorkDir` is the setup work folder (default `%LOCALAPPDATA%\HasmTest`; the DPAPI-protected runtime credential, the `tls` and `secrets` folders live there), and `-CaCertPath` is the setup CA (`<work>\tls\ca.pem`); without them the helper cannot read the runtime credential, does not back up `tls` and `secrets`, and its health checks may fail only AFTER the migration (exit 5). (3) `-BackupRoot` on a DIFFERENT NTFS drive than the databases (the default `C:\HASM-Backup` may be the database drive). (4) Take your own independent backup first (the manual section 1) and stop on any Preflight exit other than 0. (5) Not proven by any test: PostgreSQL 18.6, your VM, your launch-script layout (if it differs from the original setup layout the helper stops instead of guessing: pass `-ConfigFile`), the elevated exit-5 deferral followed by `-StartApi`, interactive password prompts, the full flow under Windows PowerShell 5.1, the desktop installer over an old install. If `-Upgrade` ends with exit 5 (`api-start-deferred`: files and databases are upgraded and verified, only the API start was deferred), start the NEW API the manual way (section 5) or run the printed `-StartApi` command from a NON-elevated shell, and continue. Exit 6 is produced only by `-Rollback`: the binaries are the OLD ones while the databases are still migrated, so the old API is deliberately NOT started; follow the Rollback paragraph below (add `-RestoreDatabases`) or the manual Rollback section. Rollback stays available.

Steps (elevated PowerShell, from the extracted new package `<NEW>`; the same `<PGBIN>`, `<ADMIN_PG_USER>` as above; `<ROLE_PG_USER>` is the non-superuser CREATEROLE account of your setup; the helper reads port 55432 and every path from your launch script and never uses 5432):
```
cd <NEW>\scripts      # the helper is in the package: scripts\upgrade-hasm.ps1 and scripts\upgrade-helpers.ps1 (same folder)
.\upgrade-hasm.ps1 -Preflight -PackageRoot <NEW> -InstallDir C:\HASM-Preview -PgBinDir "<PGBIN>" -PgAdminUser <ADMIN_PG_USER> -PgRoleAdminUser <ROLE_PG_USER> -WorkDir "<setup work folder>" -CaCertPath "<setup work folder>\tls\ca.pem" -BackupRoot "<folder on another NTFS drive>"
```
It must exit **0** and change nothing (STOP RULE: any other exit code, stop and report the output; exit 2 means nothing was modified). Then, with the same arguments plus `-Upgrade` instead of `-Preflight`, it takes the backup (to `<BackupRoot>\upgrade-<stamp>`), proves the dumps restore on an isolated throwaway instance, migrates, switches the binaries, installs the desktop app and verifies. Exit **0** means done and verified. Exit **5** with the step `api-start-deferred` in `<backup>\upgrade-state.json` is the expected result from an elevated shell: run the printed `-StartApi` command from a NON-elevated PowerShell (not rehearsed), or start the API the manual way (section 5 step 1) and continue with section 5 steps 2 and 3. Passwords: supply them at the prompts (or `HASM_UPGRADE_PG_ADMIN_PASSWORD` / `HASM_UPGRADE_PG_ROLEADMIN_PASSWORD`); they are never arguments.

Rollback: `.\upgrade-hasm.ps1 -Rollback -BackupDir <BackupRoot>\upgrade-<stamp> [-RestoreDatabases]` with the same `-InstallDir/-PgBinDir/-PgAdminUser/-PgRoleAdminUser/-WorkDir/-CaCertPath` (from an elevated shell `-RestoreDatabases` also ends with exit 6 and `rollback:api-start-deferred`; then run the printed `-StartApi` command from a NON-elevated shell or start the old API the manual way). Without `-RestoreDatabases` only binaries and launch configuration are restored (exit 6: the old API is not started, because the databases are migrated). With `-RestoreDatabases` you must type the printed, sorted database names; the current databases are renamed `<name>_failed_<stamp>` (never dropped), the dumps and the checkpoint/key files are restored. If the helper stops with anything unexpected after `-Upgrade` started changing things, do not improvise: report the output and use Rollback (helper or manual).

## Manual procedure (fallback)

## 0. Get and verify the new package

1. Download the artifact `HASM-WindowsTestPackage-UNSIGNED-INTERNAL_<sha>` of the "Windows test package" run given in the delivery message, extract it into `<NEW>`.
2. Verify: in `<NEW>` run the one-liner of `docs/WINDOWS-TEST-GUIDE.md` (`SHA256SUMS.txt`): **no MISMATCH output** is expected. Also compare `HASM-Backend-win-x64.zip.sha256` and the installer `.sha256`. All components must show the same commit (manifest). Verify and extract `HASM-Backend-win-x64.zip` into `<NEW>` first (its `.sha256`), so `<NEW>\backend` and `<NEW>\admin` exist before the next sections.

## 1. Stop and back up (nothing is changed yet)

1. Close the HASM desktop app and stop `Hasm.Api.exe`. Leave PostgreSQL 55432 running.
2. Create and lock down `<BK>` first (it will hold keys and credentials):
   ```
   New-Item -ItemType Directory -Force -Path "<BK>" | Out-Null
   $me = [System.Security.Principal.WindowsIdentity]::GetCurrent().Name
   icacls.exe "<BK>" /inheritance:r /remove:g '*S-1-1-0' '*S-1-5-11' '*S-1-5-32-545' '*S-1-5-32-546' /grant:r "${me}:(OI)(CI)F" '*S-1-5-18:(OI)(CI)F' '*S-1-5-32-544:(OI)(CI)F'
   if ($LASTEXITCODE -ne 0) { throw "icacls failed: STOP" }
   ```
   Expected: `icacls "<BK>"` shows no Everyone / Authenticated Users / Users.
3. Check nobody else is connected (`psql -h localhost -p 55432 ... -d postgres -At -c "SELECT datname, count(*) FROM pg_stat_activity GROUP BY 1"`), then dump every HASM database from **port 55432 only** (password prompt in this shell, or `pgpass.conf`; never put a password in a file you keep):
   ```
   & "<PGBIN>\psql.exe" -h localhost -p 55432 -U <ADMIN_PG_USER> -d postgres -At -c "SELECT datname FROM pg_database WHERE NOT datistemplate AND datname <> 'postgres' ORDER BY 1"
   & "<PGBIN>\pg_dump.exe" -h localhost -p 55432 -U <ADMIN_PG_USER> -Fc -f "<BK>\<db>.dump" <db>     # once per database listed; $LASTEXITCODE must be 0
   ```
4. Copy files with their security descriptors (elevated; robocopy exit codes 0 to 7 are success):
   ```
   robocopy "<audit key dir>"      "<BK>\files\audit-keys"        /E /COPY:DATS /DCOPY:DAT
   robocopy "<encryption key dir>" "<BK>\files\encryption-keys"   /E /COPY:DATS /DCOPY:DAT
   robocopy "<company credential dir>" "<BK>\files\company-credentials" /E /COPY:DATS /DCOPY:DAT
   robocopy "<checkpoint dir>"     "<BK>\files\audit-checkpoints" /E /COPY:DATS /DCOPY:DAT
   robocopy "<attachment dir>"     "<BK>\files\attachments"       /E /COPY:DATS /DCOPY:DAT
   robocopy "C:\HASM-Preview\backend" "<BK>\old-binaries\backend" /E /COPY:DATS
   robocopy "C:\HASM-Preview\admin"   "<BK>\old-binaries\admin"   /E /COPY:DATS
   ```
5. Checksums and readability: `Get-ChildItem "<BK>" -Recurse -File | Get-FileHash -Algorithm SHA256 | Export-Csv "<BK>-SHA256.csv" -NoTypeInformation` (the CSV goes NEXT to the backup folder, not into it, so it is not hashing itself; protect it the same way), then `& "<PGBIN>\pg_restore.exe" --list "<BK>\<db>.dump" > $null` must exit 0 for every dump.
6. **Restore test on a THROWAWAY instance** (new data folder, port **55433**, loopback only; never your 55432 databases, never 5432). Use a new empty folder `<TEST>` outside `C:\HASM-Preview` and protect it like `<BK>`:
   ```
   New-Item -ItemType Directory -Force -Path "<TEST>" | Out-Null        # then protect it with the same icacls command as for <BK>
   Set-Content -Path "<TEST>\pw.txt" -Value '<a throwaway ASCII password without $ or quotes>' -Encoding ascii -NoNewline     # NOT "pw" > pw.txt (Windows PowerShell 5.1 would write UTF-16)
   & "<PGBIN>\initdb.exe" -D "<TEST>\data" -U testadmin --auth=scram-sha-256 --pwfile="<TEST>\pw.txt"      # pw.txt: a throwaway password, delete it afterwards
   & "<PGBIN>\pg_ctl.exe" -D "<TEST>\data" -o "-p 55433 -c listen_addresses=localhost" -l "<TEST>\pg.log" -w start
   & "<PGBIN>\createdb.exe" -h localhost -p 55433 -U testadmin <db>                                          # once per dump
   & "<PGBIN>\pg_restore.exe" -h localhost -p 55433 -U testadmin --no-owner --no-privileges --exit-on-error -d <db> "<BK>\<db>.dump"    # must exit 0
   & "<PGBIN>\psql.exe" -h localhost -p 55433 -U testadmin -d <db> -At -c "SELECT version FROM migration_journal ORDER BY version"       # same list as the live database (query `SELECT version FROM migration_journal ORDER BY version` on `-p 55432`, section 2 step 3 gives the maximum)
   & "<PGBIN>\pg_ctl.exe" -D "<TEST>\data" -m fast -w stop
   Remove-Item -Recurse -Force "<TEST>"                                                                      # only after the stop succeeded; the throwaway holds a copy of your data
   ```
   **If any command fails or the journal lists differ, STOP.** Note: a restore into a fresh instance will not recreate the HASM runtime roles; that is expected for this test (`--no-privileges`).

## 2. Read-only compatibility check (nothing is changed, except the ACL correction below if it is needed)

0. Run the PORT SAFETY guard above in this shell.
1. Old tool (your current `admin\Hasm.Admin.exe`, with the same admin environment you used at setup): `audit-verify system`, `audit-verify <company-id>`, `audit-verify business:<company-id>`. **All must exit 0.**
2. New tool (copy `<NEW>\admin` to a NEW folder, e.g. `C:\HASM-Preview\admin-new`; keep the old one): `audit-readiness`. Record the output. The result is a STOP if it reports a problem other than an old-installation permission issue you then fix as described; otherwise it is recorded for comparison with step 4.4. It must not report a permission problem (`audit_checkpoint_permissions` / `audit_key_permissions`). If it does, apply section 4 step 4 of `docs/WINDOWS-UPGRADE-PREVIEW.md` (the ACL correction) and re-check. Never delete checkpoint files and never use `--establish-baseline` to "fix" it.
3. Journal versions (read-only), per HASM database, on the LIVE instance: `& "<PGBIN>\psql.exe" -h localhost -p 55432 -U <ADMIN_PG_USER> -d <db> -At -c "SELECT max(version) FROM migration_journal"`. Expected before: your current versions (note them). Expected after the upgrade for a package built from commit `3199916800dcd4ac0930d08814ab5abb3b105959` (`0043_user_preference`, `0047_company_min_stock`): system **43**, company **47** (a different package commit may differ; compare with the manifest).
4. Switched-off triggers must be none, on the live instance (`psql -h localhost -p 55432 ... -d <db>`, per database): `SELECT tgrelid::regclass, tgname, tgenabled FROM pg_trigger WHERE NOT tgisinternal AND tgenabled NOT IN ('O','A');` and `SELECT evtname, evtenabled FROM pg_event_trigger;` (both must return no rows).

## 3. Replace the binaries

1. Rename, do not overwrite: `backend` to `backend.old-20261130`, `admin` to `admin.old-20261130`; put the new `backend` and `admin` from `<NEW>` in their place (the package `appsettings.json` has no secrets and an empty CORS list: keep **your** environment/launch settings; do not copy new files over old ones).
2. **CORS (the API's startup validator refuses a single-value, comma-separated or `tauri://localhost` entry; an empty list also leaves the desktop app blocked). Check: `Get-ChildItem Env: | Where-Object Name -like 'Cors*' | Format-Table Name, Value`.** In the launch environment: remove any single-value or comma-separated `Cors__AllowedOrigins`; set exactly `Cors__AllowedOrigins__0=http://tauri.localhost`. Keep all `Hasm__Audit__*`, `Hasm__Encryption__*`, `Hasm__Attachments__*`, `Hasm__Database__*` unchanged. The API shell must not contain `Hasm__Database__Admin*`, `Hasm__Database__RoleAdmin*` or `PG*` variables.

## 4. Migrate (new `Hasm.Admin`, admin environment of your original setup)

**Run the PORT SAFETY guard in this shell first.** Without `Hasm__Database__Port=55432`, `init-system-db` would connect to the unrelated instance on 5432.

1. `Hasm.Admin init-system-db` expected: "System database already exists (left unchanged)" and "Applied migration(s): ..." (or "Schema up to date").
2. `Hasm.Admin migrate-companies --company <company-id>` (the id of the Al Noor company; the same id you pass to `grant-company-runtime`). Expected: the outcome line says `Migrated` or `UpToDate` **and the exit code is 0**. Anything else (`Failed`, `Busy`, `NotReady`, or a non-zero exit code; without `--company` a company that is `NotReady` can still exit 0, so do not rely on the exit code alone): **do not start the API**, go to Rollback.
3. `Hasm.Admin grant-system-runtime`, then `Hasm.Admin grant-company-runtime <company-id>` (never `--rotate-credential`).
4. `Hasm.Admin audit-readiness`: must print COMPLETE and exit 0.

## 5. Start, install the desktop app, verify

Run the PORT SAFETY guard in the shell that starts the API (if your launch script both sets the variables and starts the API, put the guard inside that script right before the start line) (a clean shell with the runtime-only environment: the guard's three variables plus your usual runtime settings).

1. Start the new API from a clean shell as before. Check `Invoke-RestMethod https://localhost:7241/api/v1/health` and `.../health/ready` (`ready`).
2. Uninstall the old "HASM Preview" from Apps (it keeps PostgreSQL, keys and checkpoints), run the new installer (SmartScreen warns: unsigned, test VM only), start the app, sign in with password and TOTP. Installing over an old version was **not** tested.
3. Check, comparing with your pre-upgrade view: company opens; fiscal years 2026 and 2027; chart of accounts incl. your manual accounts; classification version 1; JV-2026-000001 (Dr 1101 Cash 10,000,000 / Cr 3101 Capital 10,000,000) and JV-2026-000002 (Dr 5202 Rent 500,000 / Cr 1101 500,000); cash 9,500,000; users and permissions; audit history. Then `audit-readiness` again (exit 0).
4. Do **not** create test records in the real company beyond what you intend to test (every write is permanent and audited). The next planned test, reversal of JV-2026-000002, is yours to run; nothing here runs it.

## Rollback (operator-run, only if a step failed in section 3 or later)

The new schema is not readable by the old API, so rolling back binaries alone does not work after section 4 step 1. If you stop before section 3 nothing was changed and no rollback is needed. Rollback restores the databases from `<BK>`; **every command carries `-h localhost -p 55432`; never 5432**. Replace `<db>` per database and `<DATE>` with today's date written as `YYYYMMDD` (no hyphens: it becomes part of a database name).

1. Stop the API and close the desktop app. Remove `PG*` variables from the shell. Run the PORT SAFETY guard.
2. Keep the failed state (never drop), per database:
   ```
   & "<PGBIN>\psql.exe" -h localhost -p 55432 -U <ADMIN_PG_USER> -d postgres -At -c "SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname='<db>' AND pid <> pg_backend_pid()"
   & "<PGBIN>\psql.exe" -h localhost -p 55432 -U <ADMIN_PG_USER> -d postgres -c 'ALTER DATABASE <db> RENAME TO <db>_failed_<DATE>'
   ```
   (Database names are expected to be plain lowercase letters, digits and underscores; if one is not, STOP and ask: quoting of identifiers through a native command line is unreliable in Windows PowerShell 5.1.)
   If the terminate or the rename fails because sessions remain (a non-superuser cannot end other accounts' sessions), restart only the 55432 instance (`& "<PGBIN>\pg_ctl.exe" -D "<your 55432 data folder>" -m fast -w restart`, or restart its Windows service if it runs as one) and repeat; do not continue with a half-renamed set.
3. Restore as `<ADMIN_PG_USER>` (the migration/owner account, not a superuser, not the runtime role):
   ```
   & "<PGBIN>\createdb.exe" -h localhost -p 55432 -U <ADMIN_PG_USER> <db>
   & "<PGBIN>\pg_restore.exe" -h localhost -p 55432 -U <ADMIN_PG_USER> --no-owner --no-privileges --exit-on-error --single-transaction -d <db> "<BK>\<db>.dump"     # must exit 0
   ```
   Then, with the OLD `admin` folder and the same environment (run the PORT SAFETY guard): `Hasm.Admin grant-system-runtime`, then `Hasm.Admin grant-company-runtime <company-id>` (no `--rotate-credential`) to converge the runtime privileges. A missing role is a STOP: ask before using `--rotate-credential` or a globals restore.
4. Restore the key, credential, checkpoint and attachment folders from `<BK>\files`: first protect each target folder with the `icacls` pattern of section 4 step 4 of `docs/WINDOWS-UPGRADE-PREVIEW.md`, THEN `robocopy "<BK>\files\audit-checkpoints" "<checkpoint dir>" /E /COPY:DATS /DCOPY:DAT` (same for the others; elevated; exit code below 8). Checkpoints MUST match the restored database state.
5. Put `backend.old-20261130` and `admin.old-20261130` back in place of the new folders, start the OLD API from a clean shell (PORT SAFETY guard first), check `/health` and `/health/ready`, sign in; run the old tool's `audit-verify system`, `audit-verify <company-id>`, `audit-verify business:<company-id>` (all exit 0).

## Known limitations

* Not executed by us on Windows 11 / PostgreSQL 18.6 and not on your data. The hosted smoke test of the package ran on a hosted runner with PostgreSQL 17, not on your VM.
* The older package's revision and your current migration range are unknown until section 2 step 3.
* Unsigned packages; no service management; no installer-integrated upgrade; desktop installer over an old install untested.
