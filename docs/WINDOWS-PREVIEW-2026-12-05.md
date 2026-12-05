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
* **No new runtime prerequisite since run 13** (audited 2026-12-05 against `origin/main` 23361ad3): between `0a5ddfc7` and `main`, the only changes under `src/backend/Hasm.Api/Program.cs` and `Hasm.Admin/Program.cs` are the registrations of flow-mode policy, commercial accounting and personal notes, and the new read-only admin command `postgres-preflight` (`Hasm.Admin/Program.cs` lines 18, 116, 164-186; not called by any packaged script, optional). The environment the setup script gives the API (`setup-test-environment.ps1` lines 171-182: `Hasm__Database__*`, `Hasm__Audit__*`, `Hasm__Encryption__*`, `Hasm__Attachments__StorageDirectory`, `Hasm__Imports__StorageDirectory`, plus Kestrel and CORS at lines 273-278) is still sufficient. **Update after PR 488 (merged `73de0e25`, quota and malware scanning):** `Hasm:Attachments:Quota:*` (default 10 GiB per company, warning 80%, critical 95%) and `Hasm:Attachments:Scanner:*` now exist (`Hasm.Infrastructure/Attachments/AttachmentService.cs` lines 48-80, `AttachmentGuard.cs` lines 12-22). They need no setup: the scanner mode defaults to Off (files are stored unscanned and the audit record says so), so this preview performs NO malware scanning; a ClamAV daemon is optional and not installed by the package; an invalid quota value stops the API at start, and the setup script sets none. Attachment limits (`MaxFileBytes` 25 MB default, `Hasm.Infrastructure/Attachments/AttachmentService.cs` lines 34-53) and the personal-note limits (`Hasm:Notes:*`, `Hasm.Api/Notes/PersonalNoteEndpoints.cs` lines 26-27) have built-in defaults and need no setup.
* **New permissions are in no preset role** (`Hasm.Infrastructure/Access/PermissionCatalog.cs`: `company.flowmode.*`, `company.commercialaccounting.*`, `company.reconciliation.view`, `company.stockbalance.export`). The bootstrap administrator and the preset company roles therefore cannot use those features in this preview until a company administrator assigns the codes (or a reviewed preset migration exists); this is fail-closed by design, not a setup fault. Expect the flow-mode, commercial-accounting and reconciliation screens to be unavailable or empty for the test administrator.

## 5. Clean install

Follow `WINDOWS-TEST-GUIDE.md` sections 2 to 6 (shipped in the package): extract the backend zip, run `scripts\setup-test-environment.ps1 -PackageRoot <dir> -PgPort 5433 -PgAdminUser <createdb> -PgRoleAdminUser <createrole> -ConfirmDisposable -PgLoopbackNoTls -TrustCa`, answer the hidden password prompts (passwords are never printed or stored; choose an administrator password of 14+ characters), then run the desktop `...-setup.exe` (SmartScreen: "More info > Run anyway" on the test machine only; do not disable any OS protection), start the app, sign in as the bootstrap administrator and complete authenticator (TOTP) enrolment. A fresh install applies all migrations in order, including the ones added since the previous preview (section 7).

## 6. Upgrade from an existing preview installation and rollback

Applies to your existing installation (for example `C:\HASM-Preview`, PostgreSQL on 55432). Full procedures: `docs/WINDOWS-UPGRADE-QUICKSTART-2026-11-30.md` (guided helper in section A, manual fallback, Rollback section) and `docs/WINDOWS-UPGRADE-PREVIEW.md`. Principles that must hold, and the order:

1. **Backup first, nothing is changed before it.** The helper (`upgrade-hasm.ps1 -Preflight`, then `-Upgrade`) dumps every HASM database (port from your launch script, never 5432), copies the key, credential, checkpoint and attachment folders into a locked-down backup folder, and proves the dumps restore on an isolated throwaway instance before migrating. Keep the backup until the new version has been accepted.
2. **Existing company databases and credentials are not recreated or dropped.** No key regeneration, no new audit baseline, no user recreation, no `DROP`; the new `Hasm.Admin` migrates the existing databases in place (forward-only migrations).
3. **Use only a package whose commit contains the upgrade helper with its first-execution fixes** (merged 2026-11-30, PR 333 and the later fix). This preview is built from a later commit, so this holds.
4. **Rollback**: `upgrade-hasm.ps1 -Rollback -BackupDir <backup> [-RestoreDatabases]` or the manual Rollback section. The new schema is NOT readable by the old API, so after migration, rolling back binaries alone does not work: rollback restores the databases from the backup and the old binaries. The failed state is renamed (`<db>_failed_<date>`), never dropped.
5. If a step reports an error, stop, change nothing further and send the output to the lead.

Evidence from the scripts at `origin/main` 23361ad3 (`scripts/windows-preview/upgrade-hasm.ps1`, read, not executed):

* **Backup precedes every change**: `Invoke-Backup` (lines 699-749) runs `pg_dump -Fc` per HASM database (line 704, each checked with `pg_restore --list`, lines 706-708), `pg_dumpall --globals-only --no-role-passwords` (711), copies the launch configuration (721), keys, credentials and checkpoints, writes and re-verifies `SHA256SUMS.txt` (748-749). The backup is declared verified (line 1001) only after the mandatory throwaway-instance restore check (lines 762-807, journals compared at 796-798). Any failure before migration exits 3 with "nothing was modified" (lines 998, 1004). The CORS/ACL edits come after the backup (824-840) and the first migration call is at line 1017. The backup lives under `-BackupRoot` (default `C:\HASM-Backup`, line 60) as `upgrade-<yyyyMMdd-HHmmss>`, which must be on NTFS and not a protected folder (lines 624-632); each run prints its folder and ends with "Backup and state: <folder>" (line 1054).
* **Migration step is forward-only and non-destructive**: `Invoke-Migrations` (lines 844-871) runs only `init-system-db`, `migrate-companies`, `grant-system-runtime`, `grant-company-runtime <id>` for companies reported Migrated/UpToDate, then `audit-readiness` (must be COMPLETE). There is no DROP, key or credential regeneration, user creation or baseline step. Migrations 0048-0053 and 0044 contain no DROP, DELETE or data UPDATE (only CREATE and `BEFORE TRUNCATE` guard triggers on the new tables; checked with `grep` of `CompanyDatabase/Migrations/0048..0053*.sql`, `SystemDatabase/Migrations/0044*.sql`). Table grants for the runtime account are applied by the `grant-*` steps above, not by the migrations.
* **Rollback is accurate**: `-Rollback` refuses unless `backup-verified` is recorded (line 1068); without `-RestoreDatabases` it restores only binaries and configuration and deliberately does NOT start the old API when the databases were migrated, exit 6 (lines 1147-1148); with `-RestoreDatabases` it needs the typed database names (1094), renames the current databases to `<db>_failed_<stamp>` (never dropped, line 1131-1132), restores with `pg_restore --single-transaction` (1130), restores checkpoints and key files (1134) and runs old-tool `audit-verify` (1160-1161). Restoring from the backup is therefore the only rollback once the upgrade has migrated; the instructions in this section and in `docs/WINDOWS-UPGRADE-QUICKSTART-2026-11-30.md` (line 37, line 120) match the script.
* **Recommended extra arguments for this preview**: pass `-ExpectedSystemMax 44 -ExpectedCompanyMax 53` to `-Preflight` and `-Upgrade`. The defaults are 0 = not checked (lines 74-75, used at 559-560), and the comment on line 73 still says "system 42, company 45" (stale; documentation only). With the values set, Preflight fails if a database is already NEWER than the package. The packaged highest versions are system 0044 and company 0053 (`ls` of the two `Migrations` folders).

Not proven even by the hosted rehearsal: your VM, your real data, PostgreSQL 18.6, the elevated-shell path without `-AllowElevatedApi`, interactive prompts, installing the desktop installer over an old installation. Treat the first real upgrade as a rehearsal on a copy (restore your backup onto a second machine or instance first if the data matters).

## 6a. Hosted upgrade rehearsal evidence (NOT a real Windows 11 installation)

Workflow `windows-upgrade-rehearsal.yml`, run **47493562794** (success; workflow commit `95dbd317`), job log read through the REST API (the artifact `UPGRADE-REHEARSAL-RESULT.txt` could not be downloaded through the proxy; the lines below are the `[PASS]` lines of the job log). OLD = package run 13, commit `0a5ddfc739d5006fed81b95792113f605126787a`; NEW = PRELIMINARY run 14, commit `23361ad32c045b797e2dc1d4bc4984c0ff1daa2e`. **This is a hosted rehearsal on a GitHub `windows-latest` runner. It is not an installation on a clean Windows 11 machine and it was run on the preliminary commit, not on the final build `<SOURCE-COMMIT-SHA: fill in>`; repeat it for the final build if the lead dispatches it (`<REHEARSAL-RUN-URL-FINAL: fill in or state NOT RUN>`).**

PASS lines (all 17 results of the run, in order):
1. package SHA256SUMS (old) 13 files; 2. package SHA256SUMS (new) 13 files (preliminary backend zip `8773aaee...b907e` and installer `0b8992c7...d8ba` appear in the log: format example only, NOT the final hashes);
3. setup helpers unit tests, all verdicts as expected; 4. upgrade helpers: 318 assertions, pwsh 7 and Windows PowerShell 5.1;
5. OLD backend extracted, isolated PostgreSQL 17.12 on port 5433 with two non-superuser accounts; 6. OLD installation by the old `setup-test-environment.ps1` (API health = healthy);
7. representative data through the API: company "Al Noor Trading Company", 38 accounts, fiscal year, journal JV-2026-000001 posted (10,000,000.0000);
8. `-Preflight` exit 0, installation file hashes unchanged, no backup folder created (journals before: company v47, system v43); 9. `-Preflight -PgPort 5432` refused, exit 2; 10. `-Preflight` without an administrator account exit 2;
11. `-Upgrade` exit 0: backup, throwaway restore verification (journals and row counts of 135 and 23 tables identical), migrations applied (system 0044; company 0048, 0049, 0050, 0051, 0052, 0053), grants, audit-readiness COMPLETE, `audit-verify` system, company and business exit 0; journals after: company v53, system v44; backup folder `...\HASM-Backup\upgrade-20261205-072219`; state file records every step; transcript contains none of the four secrets;
12. audit keys, encryption keys, company credentials and audit checkpoint files unchanged (hashes); old binaries kept (`backend.old-*`, `admin.old-*`); CORS converted to list form, both origins kept, original saved in the backup, preflight answered for the added origin;
13. same company, posted journal, 38 accounts and fiscal years unchanged after upgrade; sign-in with the SAME TOTP secret works on the upgraded API;
14. `-Rollback` (binaries) restores the old `Hasm.Api.exe` and refuses to start the old API on migrated databases (exit 6); 15. `-Rollback -RestoreDatabases` with a wrong typed confirmation refused (exit 7), nothing restored; 16. with the right confirmation: databases and checkpoints restored, OLD API started, old-tool `audit-verify` exit 0; 17. after rollback the OLD API serves the same company and journal.

NOT RUN or NOT COVERED: the owner's elevated flow (exit 5/6 `api-start-deferred`, then `-StartApi` from a non-elevated shell; the rehearsal passes `-AllowElevatedApi` because the runner account is an Administrator); a clean Windows 11 machine; PostgreSQL 18.6 on port 55432 with TLS (runner: 17.12, port 5433, no TLS); installing the desktop installer over a real old installation in `Program Files`; interactive password prompts; your real data (the seed has no stock, party, cash or commercial rows, so migrations 0048-0053 ran on empty new tables); the new endpoints and screens after upgrade.

## 6b. Hosted smoke test evidence including the installer (NOT a real Windows 11 installation)

Workflow `windows-test-smoke.yml`, run **47499447427** (success; workflow commit `a9337a7f`), dispatched on the PRELIMINARY package run 14 (commit `23361ad32c045b797e2dc1d4bc4984c0ff1daa2e`, installer version `0.0.0-internal.14`), job log read through the REST API (artifact download is proxy-blocked). It proves steps on a GitHub `windows-latest` runner for the preliminary commit; it says nothing about the final build `<SOURCE-COMMIT-SHA: fill in>` unless repeated for it (`<SMOKE-RUN-URL-FINAL: fill in or state NOT RUN>`).

PASS lines:
* Package: SHA256SUMS of 13 files and manifest commit match; the packaged setup scripts equal the workflow-commit copies; setup helper unit tests on pwsh 7 and Windows PowerShell 5.1.
* Environment: backend extracted; isolated PostgreSQL 17.12 on port 5433, loopback, no TLS, two non-superuser accounts.
* Clean install: `setup-test-environment.ps1` full run, API healthy over HTTPS against the test CA; QA-01 hostile parent ACL case (Authenticated Users modify before setup) ended with no broad-group allow rule on work, checkpoint, key, credential and secret directories; `audit-readiness` exit 0 with system, company and business streams VERIFIED and 2 checkpoint files; TLS negative control refused (curl exit 60).
* Sign-in through the public API: wrong password 401; password step 200; TOTP enrolment 200/200; wrong TOTP refused (stale and current-window) with no session; password plus TOTP 200; company selection and `GET /api/v1/company/accounts` 200; unauthenticated read 401; CORS preflight allowed for `http://tauri.localhost` and refused for foreign, `https://tauri.localhost` and look-alike origins.
* Installer (`smoke-test.ps1`): silent NSIS install to a runner temp directory exit 0; `hasm-desktop.exe` and `uninstall.exe` present; uninstall entry "HASM Preview" version `0.0.0-internal.14`; process alive after 20 s with no dev server, main window title "HASM - حسم", 6 WebView2 processes on the app profile; silent uninstall exit 0, installed files and registry entry removed, 5 canary files and folders (sibling file, sibling directory, foreign file in the install directory, APPDATA and LOCALAPPDATA app-folder files) intact; the WebView2 profile folder is kept by a silent uninstall (information).

NOT VERIFIED or NOT RUN in that run, and honest limits:
* NOT VERIFIED: the app page content (the DevTools endpoint was not reachable on the runner), so the log does not show the UI rendering, Arabic or English layout, or sign-in through the desktop app.
* NOT VERIFIED: preservation of server data by the installer or uninstaller (the smoke test touches no database; WIN-008 stays NOT VERIFIED).
* NOT RUN: install over an existing installation, a clean Windows 11 machine, SmartScreen behaviour (the build is unsigned), upgrade and rollback (see 6a for the hosted rehearsal), interactive prompts, PostgreSQL 18.6 with TLS, the desktop client talking to the API from a second user session.
* The runner is an Administrator account on a Windows Server image, not Windows 11.

## 7. What changed since the previous preview (run 13, 2026-11-30)

Computed from `git` between the previous preview commit `0a5ddfc7` and `origin/main` at preparation time (467 commits); recheck against the chosen source commit.

* **New migrations**: company database 0048 to 0053 (company flow mode, commercial accounting, commercial issue counter, issue line record, accounting event record, revenue recognition record) and system database 0044 (personal note), all additive and applied by `Hasm.Admin` during the upgrade. A database upgraded to this preview cannot be used by the previous preview's API.
* **Migrations are fully additive** (see section 6 evidence); the upgrade applies them in order from whatever version each database has, so a database at the run 13 level moves 0048 to 0053 / 0044 in one run.
* **No change** to the packaging scripts, the Tauri shell, the package workflow (only a two-line text change in `WINDOWS-TEST-GUIDE.md`), so prerequisites are unchanged.
* **UI/feature changes in merged main** (see `docs/INTEGRATION-STATUS.md` and `docs/AUTONOMOUS-PROGRESS.md` for the authoritative list): command palette, cash comboboxes, cash report screen, import filters, invoice link localization and other slices listed there.

## 8. Implemented and activated, and not activated or not independently verified

Basis: the pull requests merged to `main` after run 13 (2026-11-30, `0a5ddfc7`), read from the GitHub merged-PR list (#288 to #504), and the code of `origin/main` as read on 2026-12-05 (the commit on which the code evidence below was read is recorded in the git history of this file; code evidence lines name file and registration). **The preview is built from the frozen final commit `<SOURCE-COMMIT-SHA: fill in>`; preliminary runs 14 and the hosted runs of sections 6a and 6b are evidence about earlier commits only, never the baseline of the delivered build. If `main` moves after this text was written, the lead re-checks sections 8.1 and 8.2 against the final commit before delivery.** German is not included. Preliminary run 14 is `23361ad3`; merges after it up to the review of 2026-12-05 (`git log 23361ad3..origin/main`: #475 test-only guard, #501 shared Combobox on cash accounts, cost centers and cost center policies, #504 docs, #500 S3e inbound (inert), #508 AR/EN text of the receipt error codes, #488 attachment quota and scanning) are not in it; #505, #506, #507, #503, 5h and 5j are re-checked when they merge, and nothing is final before the freeze.

**8.1 Implemented and reachable in the shipped UI (merged, no flag or missing permission blocks the use)**

* Audit and installation hardening: QA-01 fresh-install audit checkpoint lifecycle, `audit-readiness` and ACL hardening (#291); QA-05 readiness endpoint and localized 503 login message (#299); QA-06 CORS allow-list validated at startup (#300); MFA/TOTP sign-in smoke in the Windows smoke workflow (#288).
* Correctness fixes: base-currency lock against in-flight posting (#293); locale-aware exact-decimal amount input (#294); report exports with Arabic glyphs, minus sign, period and company header (#296); language switch updates errors and history (#298).
* Accounting screens and reports: journal grid and editor, chart-of-accounts tree and dedicated account editor, classification screen, fiscal years and periods, shared report components for trial balance, general ledger, balance sheet and profit and loss (#304 to #307, #408, #425); inventory movement report with unit-aware subtotals (#356, #368; the export button needs the separate `company.stockbalance.export`, in no preset). The cash account movement report is listed in 8.2.
* Workspace and assistance: sidebar accordion, Compact Hybrid shell, application menu bar (Go, View, Help), View menu, Focus Mode, optional status bar, bottom panel with widgets and low-stock widget, Information Panel, favorites and recents, personal notes (system migration 0044), exact-decimal calculator, text size and density preferences, per-user preferences and language (system 0043), offline contextual Learning panel and content, two walkthroughs (journal entry, add an account), local Command Palette, File menu with Import data, shared Combobox, DataTable and Pagination on the pilot lists (Parties, stock documents, journal list), Arabic terminology updates and number-formatting policy (#310 to #339, #361, #365, #383, #385, #388 to #389, #402, #420, #425, #431, #437, #442, #461 to #469, #486, #498, #501).
* Stock foundation: minimum-stock thresholds per item and warehouse with a low-stock list (company 0047, #327), usable with the stock permissions the Company Administrator preset holds. (Purchase orders, #314, are in 8.2: registered but unusable without permissions in no preset.)
* Attachments: per-company quota (default 10 GiB, usage level warning 80% and critical 95%) is enforced; the scanner is Off by default, so no malware scan happens in this preview (PR 488, D-412). Cost centers and cost center policies use the shared Combobox (#501). AR/EN text exists for the S3e receipt error codes (#508; the receipt itself is inert, 8.2).
* Tools: `Hasm.Admin postgres-preflight` (read-only, optional; #372).

**8.2 Merged but NOT activated, not usable, or inert (do not expect these to work in the preview)**

* Commercial accounting mapping and recognition policies (company 0049, #362), flow-mode policy and its screen (company 0048, #350, #357), commercial reconciliation report (#353): the permissions `company.flowmode.*`, `company.commercialaccounting.*`, `company.reconciliation.view` are in NO preset role (`PermissionCatalog.cs`; the Company Administrator is not widened), so nobody can reach them until a company administrator assigns them or a reviewed preset migration exists. Known permissions gap, not a defect of the installer. `company.stockbalance.export` is likewise in no preset role (the export button of the stock reports needs it assigned).
* COGS clearing and the issue counter: `ClearingEnabled` is registered once as `false` (`Hasm.Api/Company/InventoryAccountingEndpoints.cs` line 16, `CommercialClearingOptions.cs` line 7); the planner, selector, judges, issue-line record (company 0051), accounting event record (0052) and revenue recognition record (0053) are merged but dormant ("inert", "unwired", "flag off" in #386 to #396, #401, #406, #414, #417, #421, #426, #430, #439, #440, #454, #456, #458, #471, #494, #497). The new tables stay empty in normal use.
* Sales revenue effect (S4d-4, #396) and the unbilled reconciliation effect (S4d-6d, #471, "Draft, nothing activated"): present behind the accounting seam; they only run for a company with an approved commercial-accounting policy, which needs the permission above.
* S4d-6c zero-value reconciliation: blocked on an owner decision (#441, #451, #452: Option 2 recorded; design addendum only).
* Commercial document engine (S1 to S3h, S3e; #332, #336, #340, #342, #343, #500): INERT in production, code evidence: `Hasm.Api/Company/CommercialEndpoints.cs` lines 17-24 register ONLY the type `purchase_order` with physical role 0, an EMPTY physical-effect registry, an EMPTY accounting-effect registry and the no-op counter; `Hasm.Api.Tests/PhysicalTrackProductionGateTests.cs` pins that production has no physical effect, no `ICommercialPhysicalEffect`, no `IReceiptValuationSource`, no `CommercialInboundEffect`, so a goods receipt, delivery execution, delivered-quantity update or accounting effect cannot happen; the start-up check `CommercialCompositionCheck` (registered at line 26 of the same file) refuses to start the API if that is inconsistent. The document, link, line-quantity and short-close routes exist (`CommercialEndpoints.cs` lines 55-71) but work only for `purchase_order`, which needs the purchasing permissions that no preset holds.
* Purchase orders (#314): registered (`CommercialEndpoints.cs` line 20) with no stock or ledger effect, but every action needs `company.purchasing.*`, which are in no preset role (`PermissionCatalog.cs` lines 429-432; Company Administrator excludes them, line 449). Not usable by the bootstrap administrator.
* Cash module (cash accounts, vouchers, transfers, cash account movement report and screen, #487, #495, #498): the cash permissions (`CashAccountCodes`, `CashVoucherCodes`, `CashTransferCodes`) are also excluded from the Company Administrator preset (`PermissionCatalog.cs` lines 414-426, 449), and the movement report requires `CashAccountsView` (`Hasm.Infrastructure/Cash/CashMovementReport.cs` lines 33-35). Correction (PR 509 review): the cash ACCOUNTS family IS obtainable offline: system migration 0036 added the Cash Account Manager and Cash Account Sensitive Viewer presets, granted by `Hasm.Admin grant-cash-account-manager <login> <company-id>` / `grant-cash-account-sensitive-viewer` (`Hasm.Admin/Program.cs` lines 25-26; `PermissionCatalog.cs` lines 464-466), which also makes the cash account movement report reachable (`CashAccountsView`). Cash vouchers and transfers have no preset and no grant command. The bootstrap administrator alone cannot use any of it; an operator may grant the cash-account preset for testing (`admin\Hasm.Admin.exe` ships in the backend zip: `scripts/windows-preview/publish-backend.sh` publishes `Hasm.Api` to `backend\` and `Hasm.Admin` to `admin\`, and the package workflow zips that layout; invocation in the optional check 15a).
* Purchase documents beyond purchase orders (Phase 3.15 S3 onward) and the data-migration wizard (#477, design and isolated pilot only; R5-3a not startable); interactive assistant and walkthrough content: the journal pilot content is marked UNREVIEWED (#429) and no human editorial sign-off is claimed.
**Can a Company Administrator grant the preset-excluded codes? No (code evidence, read-only).** Creating or changing a custom role goes through `POST /api/v1/access/roles` and `PUT /api/v1/access/roles/{id}/permissions` (`Hasm.Api/Access/AccessEndpoints.cs` lines 74-75). Both call `AccessService`, which refuses with `cannot_grant_permission` unless the acting user already holds every permission of the role company-wide (`AccessService.cs` lines 386-387 for create and 436-437 for update; `PermissionCatalog.cs` lines 514-522, `CanGrant` requires `Has(code, scope)` for each code). The Company Administrator preset does not hold the purchasing, cash, flowmode, commercialaccounting, reconciliation and stockbalance.export codes (`PermissionCatalog.cs` line 449, `.Except(...)`), and the preset roles are immutable (`preset_role_immutable`, `AccessService.cs` lines 433 and 473). So no user can create or obtain those codes through the roles API, and (except the cash accounts family, see the cash correction above, and the offline Commercial Document Closer preset) none of those modules is testable by the bootstrap administrator in this preview; it takes a reviewed preset migration (D-254) or another owner-approved path (owner decision package item "preset roles"). No frontend roles-editor screen exists in `src/frontend/apps` (only the API client), so there is no UI path either. Note: the comment at `PermissionCatalog.cs` for `company.stockbalance.export` says a company administrator "may assign it explicitly through the ordinary role model"; the code above does not allow that, so the stock report export button is also unavailable. Recorded as a finding for the owner decision package.

* Not delivered at all: German; the final Phase 4.5 installer features (signing, signed updates, in-installer PostgreSQL, service, first-run wizard); the Windows service; production backup deletion and restore cutover (gates closed in `docs/INTEGRATION-STATUS.md`).

**8.3 Not independently verified**

* Everything about native Windows 11 behaviour (section 6a "NOT RUN"). Hosted CI proves builds and rehearsal steps only.
* Arabic and English visual and language QA of each screen follows `docs/VISUAL-LOCALIZATION-QA.md` and `docs/VERIFICATION-BACKLOG.md`; those items stay NOT VERIFIED where recorded there.
* Per-PR independent review records exist in `docs/review-records/` for the PRs that required them; this document does not restate them.

## 9. Known limitations

* Unsigned; SmartScreen warning is expected. Not an official release; version `0.0.0-internal.N` is not a product version.
* No installer-integrated backend, PostgreSQL or upgrade; backend, database setup and upgrade run through the PowerShell scripts. No Windows service.
* The backend address is fixed at build time (default `https://localhost:7241`); the app is served from `http://tauri.localhost`.
* The desktop session is not kept across restarts. Backend processes stop on VM restart and are restarted with the setup script `-Start...` option (guide section 3).
* Windows 11 clean-VM install, uninstall, upgrade and rollback are NOT VERIFIED by us. Hosted-runner results (installer build, silent install in a temp directory, process liveness, upgrade rehearsal on PostgreSQL 17) do not substitute for them.
* CI coverage gaps (audit of `windows-upgrade-rehearsal.yml` and `windows-test-smoke.yml`, 2026-12-05; nothing edited): (a) the rehearsal takes any two package run ids, so it exercises migrations 0048-0053/0044 only if the OLD run predates them (for example run 13) and the NEW run is the preview build; it is manual and its result is not tied to this build unless dispatched for it; (b) neither workflow passes `-ExpectedSystemMax`/`-ExpectedCompanyMax` or asserts the final `migration_journal` versions (the rehearsal asserts company, accounts, fiscal years and one journal, rehearsal lines 215, 316, 354); (c) the seeded data contains no stock, party, cash or commercial-accounting rows, so the new tables are migrated empty and no upgrade of populated tables with the new triggers is exercised; (d) the smoke workflow signs in and reads (`smoke-login.mjs`) but never calls the new endpoints; (e) PostgreSQL 17 on a no-TLS loopback port, not 18.6 or TLS; (f) the elevated-shell deferred path (`-StartApi`) and interactive prompts are not run. The unit tests of the helpers (`test-upgrade-helpers.ps1`) are not extended for the new numbers.
* Artifacts expire after 7 days. Arabic and English visual QA of the new screens follows `docs/VISUAL-LOCALIZATION-QA.md` and is not a result of this installer.

## 10. Owner acceptance test checklist (record Pass/Fail/Not run, date and who; stop at the first failure in A to C)

Use a VM with a snapshot or a disposable PostgreSQL server. Do not type passwords on a command line and do not paste them into messages.

**A. Before anything changes**
1. [ ] Installer and backend zip SHA-256 match section 1 (`<INSTALLER-SHA256: fill in>`, `<BACKEND-ZIP-SHA256: fill in>`); `package-manifest.json` commit equals `<SOURCE-COMMIT-SHA: fill in>`; version shown is `<VERSION: fill in>`; `SHA256SUMS.txt` check of section 3 prints nothing.
2. [ ] Snapshot or full backup exists. For an upgrade: your own `pg_dump` of every HASM database taken independently of the helper.

**B. Clean install (disposable PostgreSQL, port 5433)**
3. [ ] `setup-test-environment.ps1` finishes without error (all migrations, audit-readiness VERIFIED, health healthy at `https://localhost:7241/api/v1/health`).
4. [ ] Desktop installer runs (SmartScreen: More info, Run anyway); Start-menu and Apps entries exist; the app starts.
5. [ ] Sign in as the bootstrap administrator, enrol the authenticator (TOTP), sign out and sign in again with password plus code; a wrong code is refused.
6. [ ] Company: the registered company appears in the list and opens.
7. [ ] Switch Arabic and English: layout flips RTL/LTR, no clipped controls at 1366x768, dates and numbers follow the language.
8. [ ] Create a chart of accounts (or review the seeded one), a fiscal year, then enter and post one journal; it appears in the trial balance and general ledger; export a report (PDF or spreadsheet) and open it.
9. [ ] Restart the API (`-StartBackendOnly`) and the app; data persists (the session ending on restart is expected).
10. [ ] `Hasm.Admin audit-verify system`, the company id and `business:<company id>` exit 0.

**C. Backup**
11. [ ] Take a backup with the upgrade helper's `-Preflight` followed by `-Upgrade` (clean install: at least `pg_dump -Fc` of each database) and check where it landed: `<BackupRoot>\upgrade-<yyyyMMdd-HHmmss>` (default `C:\HASM-Backup`, NTFS, a different drive than the databases); it contains one `.dump` per database, key, credential and checkpoint folders, `SHA256SUMS.txt` and `upgrade-state.json`. Note the folder name.

**D. Upgrade from an earlier internal installation (on a copy first if the data matters)**
12. [ ] `upgrade-hasm.ps1 -Preflight -ExpectedSystemMax 44 -ExpectedCompanyMax 53` (plus your usual `-InstallDir -WorkDir -PgBinDir -PgAdminUser -PgRoleAdminUser -CaCertPath`) exits 0 and changes nothing.
13. [ ] `-Upgrade` exits 0 (or 5 `api-start-deferred`: then run the printed `-StartApi` from a NON-elevated shell). The backup folder of this run is printed (note it); the journal highest versions are company 53 and system 44.
14. [ ] Existing company is listed, previously posted data and balances are unchanged, `audit-verify` still exits 0, sign-in with your existing authenticator works.
15. [ ] Known permissions gap: the flow-mode, commercial-accounting, reconciliation, purchasing, cash and stock-export features cannot be used by the bootstrap administrator and cannot be granted through the roles API (section 8.2, "Can a Company Administrator grant..."). The only grant path is the offline `Hasm.Admin grant-cash-account-manager <login> <company-id>` (cash accounts and the cash movement report); every other family has no grant path and is not testable in this preview. This is expected and is not a failure.
15a. [ ] OPTIONAL extra check, cash module (NOT rehearsed anywhere, NOT VERIFIED; skip it if any step is unclear). The command `Hasm.Admin grant-cash-account-manager <login> <company-id>` writes to the system database with the administrative database account and the audit/encryption key settings, so it needs the same environment the setup script gives `Hasm.Admin` (`setup-test-environment.ps1` lines 171-182 and 209-213); the setup script does not keep that environment for you, and the upgrade helper's launch script `start-hasm-env.ps1` holds only the runtime (non-administrative) values. Steps, in a new PowerShell window as the SAME Windows user that ran the setup, never pasting a password into a command line or a message:
   1. Set the non-secret values (defaults of the setup script; use your own if you passed other parameters): `$w="$env:LOCALAPPDATA\HasmTest"; $env:Hasm__Database__Host='localhost'; $env:Hasm__Database__Port='5433'; $env:Hasm__Database__SystemDatabaseName='hasm_test_system'; $env:Hasm__Database__Username='hasm_test_runtime'; $env:Hasm__Database__CompanyCredentialDirectory="$w\credentials"; $env:Hasm__Audit__KeyDirectory="$w\audit-keys"; $env:Hasm__Audit__ActiveKeyId='test-1'; $env:Hasm__Audit__CheckpointDirectory="$w\audit-checkpoints"; $env:Hasm__Encryption__KeyDirectory="$w\enc-keys"; $env:Hasm__Encryption__ActiveKeyId='test-1'`; for a loopback server without TLS also `$env:Hasm__Database__SslMode='Disable'; $env:Hasm__Database__AllowInsecureTransport='true'`.
   2. Read the secrets without echo: runtime password from the protected file, `$s=Get-Content "$w\secrets\runtime-db.cred" -Raw | ConvertTo-SecureString; $env:Hasm__Database__Password=[System.Net.NetworkCredential]::new('',$s).Password`; administrative database account: `$env:Hasm__Database__AdminUsername='<your CREATEDB account>'; $env:Hasm__Database__AdminPassword=[System.Net.NetworkCredential]::new('',(Read-Host 'PostgreSQL admin password' -AsSecureString)).Password`.
   3. Run: `<package>\admin\Hasm.Admin.exe grant-cash-account-manager <admin login> <company-id>` (company id: the file name of the company credential in `$w\credentials`, with hyphens as in the app's company list; the login must exist). Expect an exit code 0 and a message that the role was granted; then sign in again and open the cash accounts screen and the cash account movement report. Undo with `revoke-cash-account-manager` using the same environment.
   4. Close the window (or `Remove-Item Env:Hasm__*`) so no secret stays in the session. For an upgraded installation (for example `C:\HASM-Preview` with PostgreSQL on 55432) use that installation's work folder, port and key ids instead of the defaults; if they are unknown, skip this check.
   Stop at the first error and report the exit code and message only. This grants a PRIVILEGED preset: do it on a test installation only.

**E. Rollback and uninstall (copy or VM only)**
16. [ ] `-Rollback -BackupDir <folder> -RestoreDatabases`, type the printed database names exactly: old binaries return, the databases are restored, the `_failed_<date>` databases remain, the old version signs in and shows the old data. (`-Rollback` without `-RestoreDatabases` deliberately does not start the old API on migrated databases.)
17. [ ] Uninstall from Apps removes the app folder and leaves PostgreSQL databases, keys, credentials and attachments untouched.

Report to the lead: version, commit, each item Pass/Fail/Not run, and for failures the exact message (no passwords, keys or TOTP seeds).

## 11. If something fails

1. Stop at the first failure. Change nothing further; do not delete anything, and do not rerun setup on the same databases (it is not repeatable; the role and system database already exist).
2. Keep the evidence: the console output, `<BackupDir>\upgrade.log` and `upgrade-state.json` (masked of secrets), `api.err.log` and `api.out.log` in the work folder (`%LOCALAPPDATA%\HasmTest` by default), the exit code. Send them to the lead; never send passwords, keys, credential files or TOTP seeds.
3. Failure before `-Upgrade` modified anything (exit 2 or 3): nothing was changed; fix the stated cause and rerun `-Preflight`.
4. Failure after modification (exit 4 or 5): the databases may be partly migrated and the old API cannot read them; do not start the old API. Use `-Rollback -BackupDir <folder> -RestoreDatabases`, or restore your own independent dump with the manual Rollback section of `docs/WINDOWS-UPGRADE-QUICKSTART-2026-11-30.md`. Keep the backup folder, the old binary folders and the `_failed_<date>` databases until the lead confirms.
5. VM snapshot restore is always a valid fallback for a test VM.
6. A hash mismatch, a SmartScreen or antivirus block of a file whose hash matches, a PostgreSQL version below 16, or a refusal on port 5432: report, do not bypass the check.
