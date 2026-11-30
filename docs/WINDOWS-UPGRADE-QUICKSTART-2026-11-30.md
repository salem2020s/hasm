# HASM Windows test upgrade: shortest safe procedure for the existing `vm-test` installation (2026-11-30)

**Status: INTERNAL, UNSIGNED. MANUAL procedure.** It is the existing, reviewed procedure of `docs/WINDOWS-UPGRADE-PREVIEW.md` (sections 2 to 5) reduced to the commands your installation needs. It has **not** been executed by us on a real Windows 11 + PostgreSQL 18.6 installation. The guided PowerShell helper (`scripts/windows-preview/upgrade-hasm.ps1`, PR 329) is **not verified and must not be used for your data** until its hosted rehearsal has passed and you are told so.

Nothing here regenerates keys, creates audit baselines, recreates users, creates a company, drops a database or touches the PostgreSQL instance on port 5432. Everything stays on the HASM instance on port **55432**.

**STOP RULE.** Any non-zero exit code, any error line, or any result that differs from "expected" in sections 0 to 2 means: stop, change nothing more, and report the output. Sections 0 to 2 do not change your installation (they only create the backup and read). From section 3 on the installation IS changed: a failure there means Rollback.

**PORT SAFETY (read first).** PostgreSQL tools (`psql`, `pg_dump`, `pg_restore`, `createdb`, `pg_ctl`) default to port **5432**, the unrelated instance. Every command below therefore carries an explicit `-h localhost -p <port>`: **55432** for your live HASM instance, **55433** for the throwaway test instance. Before you start, run `Get-ChildItem Env:PG*` and remove `PGPORT`, `PGHOST`, `PGPASSWORD`, `PGSERVICE` from this shell if present (`Remove-Item Env:PGPORT`), and never type a command from this page without its `-p`. Never run anything against 5432.

Your environment (as you described it): Windows 11 `vm-test`, `C:\HASM-Preview`, PostgreSQL 18.6 HASM instance on 55432, API `https://localhost:7241`, company Al Noor Trading Company (base currency SYP).

Placeholders you fill from your own installation (found as described): `<PGBIN>` PostgreSQL 18 `bin` folder; `<ADMIN_PG_USER>` the non-superuser CREATEDB account used at setup; `<BK>` a NEW backup folder on an NTFS drive other than the database drive; `<NEW>` the folder where you extract the new package; key/credential/checkpoint folders = the values of `Hasm__Audit__KeyDirectory`, `Hasm__Encryption__KeyDirectory`, the company credential folder, the checkpoint folder and the attachment folder in your launch script.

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
   & "<PGBIN>\initdb.exe" -D "<TEST>\data" -U testadmin --auth=scram-sha-256 --pwfile="<TEST>\pw.txt"      # pw.txt: a throwaway password, delete it afterwards
   & "<PGBIN>\pg_ctl.exe" -D "<TEST>\data" -o "-p 55433 -c listen_addresses=localhost" -l "<TEST>\pg.log" -w start
   & "<PGBIN>\createdb.exe" -h localhost -p 55433 -U testadmin <db>                                          # once per dump
   & "<PGBIN>\pg_restore.exe" -h localhost -p 55433 -U testadmin --no-owner --no-privileges --exit-on-error -d <db> "<BK>\<db>.dump"    # must exit 0
   & "<PGBIN>\psql.exe" -h localhost -p 55433 -U testadmin -d <db> -At -c "SELECT version FROM migration_journal ORDER BY version"       # same list as the live database (step 2.3, on -p 55432)
   & "<PGBIN>\pg_ctl.exe" -D "<TEST>\data" -m fast -w stop
   Remove-Item -Recurse -Force "<TEST>"                                                                      # only after the stop succeeded; the throwaway holds a copy of your data
   ```
   **If any command fails or the journal lists differ, STOP.** Note: a restore into a fresh instance will not recreate the HASM runtime roles; that is expected for this test (`--no-privileges`).

## 2. Read-only compatibility check (still nothing changed)

1. Old tool (your current `admin\Hasm.Admin.exe`, with the same admin environment you used at setup): `audit-verify system`, `audit-verify <company-id>`, `audit-verify business:<company-id>`. **All must exit 0.**
2. New tool (copy `<NEW>\admin` to a NEW folder, e.g. `C:\HASM-Preview\admin-new`; keep the old one): `audit-readiness`. Record the output. The result is a STOP if it reports a problem other than an old-installation permission issue you then fix as described; otherwise it is recorded for comparison with step 4.4. It must not report a permission problem (`audit_checkpoint_permissions` / `audit_key_permissions`). If it does, apply section 4 step 4 of `docs/WINDOWS-UPGRADE-PREVIEW.md` (the ACL correction) and re-check. Never delete checkpoint files and never use `--establish-baseline` to "fix" it.
3. Journal versions (read-only), per HASM database, on the LIVE instance: `& "<PGBIN>\psql.exe" -h localhost -p 55432 -U <ADMIN_PG_USER> -d <db> -At -c "SELECT max(version) FROM migration_journal"`. Expected before: your current versions (note them). Expected after the upgrade for a package built from commit `3199916800dcd4ac0930d08814ab5abb3b105959` (`0043_user_preference`, `0047_company_min_stock`): system **43**, company **47** (a different package commit may differ; compare with the manifest).
4. Switched-off triggers must be none, on the live instance (`psql -h localhost -p 55432 ... -d <db>`, per database): `SELECT tgrelid::regclass, tgname, tgenabled FROM pg_trigger WHERE NOT tgisinternal AND tgenabled NOT IN ('O','A');` and `SELECT evtname, evtenabled FROM pg_event_trigger;` (both must return no rows).

## 3. Replace the binaries

1. Rename, do not overwrite: `backend` to `backend.old-20261130`, `admin` to `admin.old-20261130`; put the new `backend` and `admin` from `<NEW>` in their place (the package `appsettings.json` has no secrets and an empty CORS list: keep **your** environment/launch settings; do not copy new files over old ones).
2. **CORS (the API's startup validator refuses a single-value, comma-separated or `tauri://localhost` entry; an empty list also leaves the desktop app blocked). Check: `Get-ChildItem Env: | Where-Object Name -like 'Cors*' | Format-Table Name, Value`.** In the launch environment: remove any single-value or comma-separated `Cors__AllowedOrigins`; set exactly `Cors__AllowedOrigins__0=http://tauri.localhost`. Keep all `Hasm__Audit__*`, `Hasm__Encryption__*`, `Hasm__Attachments__*`, `Hasm__Database__*` unchanged. The API shell must not contain `Hasm__Database__Admin*`, `Hasm__Database__RoleAdmin*` or `PG*` variables.

## 4. Migrate (new `Hasm.Admin`, admin environment of your original setup)

1. `Hasm.Admin init-system-db` expected: "System database already exists (left unchanged)" and "Applied migration(s): ..." (or "Schema up to date").
2. `Hasm.Admin migrate-companies --company <company-id>` (the id of the Al Noor company; the same id you pass to `grant-company-runtime`). Expected: the outcome line says `Migrated` or `UpToDate` **and the exit code is 0**. Anything else (`Failed`, `Busy`, `NotReady`, or a non-zero exit code; without `--company` a company that is `NotReady` can still exit 0, so do not rely on the exit code alone): **do not start the API**, go to Rollback.
3. `Hasm.Admin grant-system-runtime`, then `Hasm.Admin grant-company-runtime <company-id>` (never `--rotate-credential`).
4. `Hasm.Admin audit-readiness`: must print COMPLETE and exit 0.

## 5. Start, install the desktop app, verify

1. Start the new API from a clean shell as before. Check `Invoke-RestMethod https://localhost:7241/api/v1/health` and `.../health/ready` (`ready`).
2. Uninstall the old "HASM Preview" from Apps (it keeps PostgreSQL, keys and checkpoints), run the new installer (SmartScreen warns: unsigned, test VM only), start the app, sign in with password and TOTP. Installing over an old version was **not** tested.
3. Check, comparing with your pre-upgrade view: company opens; fiscal years 2026 and 2027; chart of accounts incl. your manual accounts; classification version 1; JV-2026-000001 (Dr 1101 Cash 10,000,000 / Cr 3101 Capital 10,000,000) and JV-2026-000002 (Dr 5202 Rent 500,000 / Cr 1101 500,000); cash 9,500,000; users and permissions; audit history. Then `audit-readiness` again (exit 0).
4. Do **not** create test records in the real company beyond what you intend to test (every write is permanent and audited). The next planned test, reversal of JV-2026-000002, is yours to run; nothing here runs it.

## Rollback (operator-run, only if a step failed)

The new schema is not readable by the old API, so rolling back binaries alone does not work after step 4. Full procedure: section 6 of `docs/WINDOWS-UPGRADE-PREVIEW.md` (stop the API and desktop app, terminate remaining connections to each database, then rename the failed databases to `<db>_failed_<date>`, never drop; restore the dumps with `pg_restore --no-owner --no-privileges --exit-on-error --single-transaction` as `<ADMIN_PG_USER>`; run the OLD package's `grant-system-runtime` and `grant-company-runtime <company-id>`; protect each target folder with the `icacls` pattern BEFORE copying, then restore the key/credential/checkpoint folders from `<BK>\files` with `/COPY:DATS`; every `pg_restore`/`psql`/`createdb` there also needs `-h localhost -p 55432`; put `backend.old-20261130` and `admin.old-20261130` back). If you stop before step 3 nothing was changed and no rollback is needed.

## Known limitations

* Not executed by us on Windows 11 / PostgreSQL 18.6 and not on your data. The hosted smoke test of the package ran on a hosted runner with PostgreSQL 17, not on your VM.
* The older package's revision and your current migration range are unknown until section 2 step 3.
* Unsigned packages; no service management; no installer-integrated upgrade; desktop installer over an old install untested.
