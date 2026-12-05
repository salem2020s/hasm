# HASM Windows internal PREVIEW, 2026-12-05 (owner testing)

**INTERNAL, UNSIGNED PREVIEW for owner testing. NOT the official 1.0 release, NOT Phase 4.5, not for production data.** Prepared under the owner directive of 2026-12-05. It reuses the existing packaging infrastructure; nothing in the workflows was changed.

**A successful build is not evidence of a successful installation.** The build, the checksum and the hosted-runner smoke test run on GitHub-hosted `windows-latest` machines, not on a clean Windows 11 machine, and native installation, upgrade and rollback cannot be verified in the cloud environment that prepared this document. Every install, upgrade and rollback step below is NOT VERIFIED on your machine until you record it in the acceptance checklist (section 10).

## 1. Build identity (filled in by the lead after the build)

| Item | Value |
|---|---|
| Source commit (full SHA) | `<SOURCE-COMMIT-SHA: fill in>` (a reviewed, CI-green commit of `main`) |
| Workflow run URL | `<RUN-URL: fill in>` |
| Build date (UTC) | `<BUILD-DATE: fill in>` |
| Internal preview version | `0.0.0-internal.<RUN-NUMBER>` (rule of `scripts/windows-preview/prepare-build.ps1`: base version of `tauri.conf.json` (`0.0.0`) + `-internal.` + workflow run number; the previous preview run was number 13, so expect 14 or higher) |
| Installer SHA-256 | `<INSTALLER-SHA256: fill in>` |
| Backend zip SHA-256 | `<BACKEND-ZIP-SHA256: fill in>` |
| Artifact retention | 7 days from the run; download and keep your own copy |
| Signed | No (Authenticode `NotSigned`; SmartScreen will warn) |

## 2. What the package contains

Workflow `.github/workflows/windows-test-package.yml` (manual, `workflow_dispatch`, one commit for every part) produces ONE artifact `HASM-WindowsTestPackage-UNSIGNED-INTERNAL_<sha>`:

* `desktop\` : the Tauri 2 NSIS installer `...-setup.exe` (EXE, not MSI), its `.sha256`, `manifest.json`, `smoke-result.json`.
* `backend\HASM-Backend-win-x64.zip` : self-contained win-x64 `Hasm.Api` and `Hasm.Admin` (no .NET install needed) plus checksum and manifest.
* `scripts\` : `setup-test-environment.ps1` (clean install), `upgrade-hasm.ps1` (guided upgrade/rollback) and their helpers.
* `WINDOWS-TEST-GUIDE.md`, `package-manifest.json`, `SHA256SUMS.txt`.

The desktop app is only the client; the backend is started separately by the setup script. The installer does not install PostgreSQL.

## 3. Verify the files first

```powershell
cd <extracted package folder>
Get-Content .\SHA256SUMS.txt | ForEach-Object { $h,$f = $_ -split '  ',2; if ((Get-FileHash -Algorithm SHA256 $f).Hash.ToLower() -ne $h) { "MISMATCH $f" } }   # no output = all match
Get-Content .\package-manifest.json   # commit must equal the commit in section 1
```
Also compare the installer hash with the value in section 1 (obtained from the lead through a second channel). Do not run anything whose hash differs.

## 4. Prerequisites

* Windows 11 (a VM with a snapshot is strongly recommended for the first run). Administrator rights for the installer and scripts.
* PostgreSQL 16 or newer (the previous upgrade test used 18.6 on port 55432; the hosted rehearsal used 17) with two NON-superuser accounts (one `LOGIN CREATEDB`, one `CREATEROLE`). For a clean test use a disposable server, preferably port 5433; scripts refuse 5432 unless forced. Never point a preview at a cluster that holds data you cannot lose.
* `psql.exe`, `pg_dump.exe`, `pg_restore.exe` (PostgreSQL client tools) and `openssl.exe` (Git for Windows ships one) on `PATH` or passed as parameters.
* WebView2 runtime (present on Windows 11), PowerShell 5.1 or 7, an NTFS drive for backups other than the database drive.
* Default address `https://localhost:7241`; the test CA created by the setup script is trusted only on the test machine (current user) and may be removed afterwards.
* Not needed: .NET, Node, Rust, Visual Studio on the test machine.

## 5. Clean install

Follow `WINDOWS-TEST-GUIDE.md` sections 2 to 6 (shipped in the package): extract the backend zip, run `scripts\setup-test-environment.ps1 -PackageRoot <dir> -PgPort 5433 -PgAdminUser <createdb> -PgRoleAdminUser <createrole> -ConfirmDisposable -PgLoopbackNoTls -TrustCa`, answer the hidden password prompts (passwords are never printed or stored; choose an administrator password of 14+ characters), then run the desktop `...-setup.exe` (SmartScreen: "More info > Run anyway" on the test machine only; do not disable any OS protection), start the app, sign in as the bootstrap administrator and complete authenticator (TOTP) enrolment. A fresh install applies all migrations in order, including the ones added since the previous preview (section 7).

## 6. Upgrade from an existing preview installation and rollback

Applies to your existing installation (for example `C:\HASM-Preview`, PostgreSQL on 55432). Full procedures: `docs/WINDOWS-UPGRADE-QUICKSTART-2026-11-30.md` (guided helper in section A, manual fallback, Rollback section) and `docs/WINDOWS-UPGRADE-PREVIEW.md`. Principles that must hold, and the order:

1. **Backup first, nothing is changed before it.** The helper (`upgrade-hasm.ps1 -Preflight`, then `-Upgrade`) dumps every HASM database (port from your launch script, never 5432), copies the key, credential, checkpoint and attachment folders into a locked-down backup folder, and proves the dumps restore on an isolated throwaway instance before migrating. Keep the backup until the new version has been accepted.
2. **Existing company databases and credentials are not recreated or dropped.** No key regeneration, no new audit baseline, no user recreation, no `DROP`; the new `Hasm.Admin` migrates the existing databases in place (forward-only migrations).
3. **Use only a package whose commit contains the upgrade helper with its first-execution fixes** (merged 2026-11-30, PR 333 and the later fix). This preview is built from a later commit, so this holds.
4. **Rollback**: `upgrade-hasm.ps1 -Rollback -BackupDir <backup> [-RestoreDatabases]` or the manual Rollback section. The new schema is NOT readable by the old API, so after migration, rolling back binaries alone does not work: rollback restores the databases from the backup and the old binaries. The failed state is renamed (`<db>_failed_<date>`), never dropped.
5. If a step reports an error, stop, change nothing further and send the output to the lead.

Not proven even by the hosted rehearsal: your VM, your real data, PostgreSQL 18.6, the elevated-shell path without `-AllowElevatedApi`, interactive prompts, installing the desktop installer over an old installation. Treat the first real upgrade as a rehearsal on a copy (restore your backup onto a second machine or instance first if the data matters).

## 7. What changed since the previous preview (run 13, 2026-11-30)

Computed from `git` between the previous preview commit `0a5ddfc7` and `origin/main` at preparation time (467 commits); recheck against the chosen source commit.

* **New migrations**: company database 0048 to 0053 (company flow mode, commercial accounting, commercial issue counter, issue line record, accounting event record, revenue recognition record) and system database 0044 (personal note), all additive and applied by `Hasm.Admin` during the upgrade. A database upgraded to this preview cannot be used by the previous preview's API.
* **No change** to the packaging scripts, the Tauri shell, the package workflow (only a two-line text change in `WINDOWS-TEST-GUIDE.md`), so prerequisites are unchanged.
* **UI/feature changes in merged main** (see `docs/INTEGRATION-STATUS.md` and `docs/AUTONOMOUS-PROGRESS.md` for the authoritative list): command palette, cash comboboxes, cash report screen, import filters, invoice link localization and other slices listed there.

## 8. Features activated and not activated

* **Activated in this build:** everything merged to `main` at the source commit that is reachable from the shipped UI; the authoritative list is `docs/INTEGRATION-STATUS.md` and `docs/AUTONOMOUS-PROGRESS.md` at that commit. `<LEAD: confirm the feature list for the source commit>`.
* **Not activated, not verified or not delivered:** items recorded as blocked, disabled or fail-closed (open owner decisions `OD-n`, `T-n` of `docs/ROADMAP.md`); anything marked NOT VERIFIED in `docs/VERIFICATION-BACKLOG.md`; the final Phase 4.5 installer features of `docs/WINDOWS-PREVIEW.md` section 5 (signing, signed updates, all-in-one/server installers, service configuration, first-run wizard, in-installer PostgreSQL setup). `<LEAD: list any disabled flags at the source commit>`.

## 9. Known limitations

* Unsigned; SmartScreen warning is expected. Not an official release; version `0.0.0-internal.N` is not a product version.
* No installer-integrated backend, PostgreSQL or upgrade; backend, database setup and upgrade run through the PowerShell scripts. No Windows service.
* The backend address is fixed at build time (default `https://localhost:7241`); the app is served from `http://tauri.localhost`.
* The desktop session is not kept across restarts. Backend processes stop on VM restart and are restarted with the setup script `-Start...` option (guide section 3).
* Windows 11 clean-VM install, uninstall, upgrade and rollback are NOT VERIFIED by us. Hosted-runner results (installer build, silent install in a temp directory, process liveness, upgrade rehearsal on PostgreSQL 17) do not substitute for them.
* Artifacts expire after 7 days. Arabic and English visual QA of the new screens follows `docs/VISUAL-LOCALIZATION-QA.md` and is not a result of this installer.

## 10. Owner acceptance checklist (record Pass/Fail and date; stop at the first failure in A or B)

**A. Before anything changes**
1. [ ] Installer and backend zip hashes match section 1; `package-manifest.json` commit matches.
2. [ ] VM snapshot or full backup exists; backup folder is on another NTFS drive.
3. [ ] `upgrade-hasm.ps1 -Preflight` (upgrade case) exits 0 and changed nothing.

**B. Install or upgrade**
4. [ ] Clean install: setup script ends without error, health `https://localhost:7241/api/v1/health` = healthy.
5. [ ] Upgrade: `-Upgrade` exits 0; existing company (for example Al Noor Trading Company) is still listed; previously posted data and balances are unchanged.
6. [ ] Desktop installer installs, a Start-menu entry and an Apps uninstall entry exist, app launches with no Node/Vite process.

**C. Use**
7. [ ] Sign in, TOTP works, session ends on restart as documented.
8. [ ] Switch language Arabic and English; layout flips, no clipped controls at 1366x768.
9. [ ] Create and save one record in a module you care about; reopen it; restart API and app; it persists.
10. [ ] Open the new screens listed in section 8 that matter to you; note anything wrong or unclear.
11. [ ] Audit verification (`Hasm.Admin audit-verify`) per the upgrade guide passes after upgrade.

**D. Rollback and uninstall (on a copy or VM only)**
12. [ ] Rollback with the backup restores the old binaries and databases; old version signs in and shows old data; the `_failed_<date>` databases are kept.
13. [ ] Uninstall from Apps removes the app folder and leaves PostgreSQL databases, keys, credentials and attachments untouched.

Report to the lead: version string, commit, each item Pass/Fail/Not run, and for failures the exact message (no passwords or keys).
