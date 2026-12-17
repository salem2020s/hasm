# Windows preview onboarding: remediation plan and unified-launcher design

- **Scope:** F-410, F-411, F-412, F-413, F-414, F-415, F-416, F-201, F-202 and the service-account part of F-200.
- **Status:** DOCUMENTATION ONLY. No code, script, workflow, test, migration, handover or `CLAUDE.md` change was made. Nothing here is approved: owner decisions are listed as OWNER DECISION REQUIRED, routine technical choices cite the standing authorization (`CLAUDE.md`, D-048) and must be recorded in `docs/DECISIONS.md` when implemented.
- **Evidence level:** the findings are auditor reading-only and unvalidated (no `V-F-41x` file exists); no test, script or Windows run was executed for this plan. Every claim below was re-read in the repository on branch `audit/weekly-budget-2026-12-05` (source of the cited code unchanged since commit `3dfb0f15`). Platform behaviour (execution policy, Mark-of-the-Web, WebView2, SmartScreen, Git for Windows layout) is stated from general Windows knowledge and is marked UNVERIFIED where the repository cannot prove it. `pwsh` is not available in the authoring environment.
- **Duplicates / planned items:** checked `docs/ROADMAP.md`, `docs/PHASE-4.5-EARLY-PREVIEW-PLAN.md`, `docs/INTEGRATION-STATUS.md`, `docs/DECISIONS.md`. Nothing plans the execution-policy note, preflight, state file, renewal or cleanup. Phase 4.5 (installer and deployment models, roadmap row 4.5, "In progress", early-preview items E1/E3 merged) owns the long-term answers: Windows Service hosting (E2, "Bring forward", not started), installer layout and service account (E4, provisional), signing (4.5 / 4.4-Q1 D-231). This plan is the INTERNAL PREVIEW tooling stopgap only and must not pre-empt those decisions.

## 0. Result of re-verification (read first)

| Finding | Verdict after re-reading the code | Notes |
|---|---|---|
| F-410 | CONFIRMED | No `ExecutionPolicy`/`Unblock-File`/`Zone.Identifier` text in docs, scripts or the package; CI uses `-ExecutionPolicy Bypass` only (`windows-test-smoke.yml:125`, `windows-upgrade-rehearsal.yml:119`). `docs/review-records/pr-280-windows-test-package.md:51` (L-8) flagged it and it was never fixed. |
| F-411 | CONFIRMED, one correction | No elevation test in `setup-test-environment.ps1`; quick start step 4b says "as administrator". CORRECTION to the finding's recommendation 3: `Test-Elevated` is NOT in `upgrade-helpers.ps1`; it is defined inside `upgrade-hasm.ps1:352`. To share it, move it into `setup-helpers.ps1` (dot-sourced by both scripts). |
| F-412 | CONFIRMED | Preflight (`:71-90`) checks only switches, names and two exe files; first irreversible effect (`CREATE ROLE`, `:203`) precedes openssl (`:248-252`), so a missing `openssl.exe` strands a role, system DB, company DBs, keys and credential. |
| F-413 | CONFIRMED | API is a child of `cmd.exe` of the session (`:287-290`); nothing persisted except `runtime-db.cred` and `api.pid`; `-StartBackendOnly` still needs `-PackageRoot` and `-ConfirmDisposable` and rebuilds the environment from the current command line (`:171-182`). |
| F-414 | CONFIRMED | `-days 7` for CA (`:249`) and server cert (`:252`); CA key deleted (`:253-254`); start-only checks existence only (`:269`). |
| F-415 | CONFIRMED | `upgrade-hasm.ps1:16-17` documents exit 5/6 as the normal elevated result; owner document section 11 item 4 (`WINDOWS-PREVIEW-2026-12-05.md:233`) classifies exit 5 as failure. The owner document also says (`:230`) not to rerun setup, which contradicts any cleanup procedure. |
| F-416 | VALID IMPROVEMENT | Building blocks verified: validators in `setup-helpers.ps1`, state-file pattern (`upgrade-state.json`), `Test-Elevated`, `Assert-DirectoryHardened`. Design in section B. |
| F-200 (service account part) | CONFIRMED by reading | `setup-test-environment.ps1:109` gives the account `(OI)(CI)M` on every directory including `tls` and `secrets`; files created by `Hasm.Admin` get a protected creator-only DACL (`AuditKeys.cs:212-215`), so a different account cannot read them. Functionality is therefore broken, not just over-broad. Windows-only, not executed. |
| F-201 | CONFIRMED | `dtolnay/rust-toolchain@master` at `desktop-package.yml:43` and `windows-test-package.yml:73`. Extension: `@stable` (also a moving branch) is used in `desktop.yml:30` and `picomatch-validation.yml:71`; these are not packaging jobs and are outside the finding. All other actions use major tags. |
| F-202 | CONFIRMED | Only `SameName` (`ChartOfAccountsImportAdapter.cs:184`, used at `:128`) uses `CurrentCultureIgnoreCase`. No `UseRequestLocalization`/`DefaultThreadCurrentCulture` exists in `src/backend` (grep), so the process culture is the Windows user culture. `ToLower()/ToUpper()` without invariant: 0 non-test hits. Other files already use `OrdinalIgnoreCase` (`CashAccountService.cs`, `CashAccountModel.cs`, `CompanySchema.Accounts.cs`, pricing). |

Additional observations made while re-verifying (not separate findings, but relevant to the plan):

1. **No PR-triggered CI runs the Windows script unit tests.** All three Windows workflows (`windows-test-package.yml`, `windows-test-smoke.yml`, `windows-upgrade-rehearsal.yml`) are `workflow_dispatch` only and none is in `.github/required-checks.json` (grep: no `windows`/`ps1` entry). `test-setup-helpers.ps1` and `test-upgrade-helpers.ps1` therefore run only when someone dispatches a package build. Any new script logic added by this plan is untested on PRs unless an owner-approved workflow is added (OWNER-WIN-CI below).
2. **Setup and upgrade layouts are not the same install story.** `setup-test-environment.ps1` keeps binaries in `-PackageRoot` (`<PackageRoot>\backend`, `\admin`) and has no launch-config script; `upgrade-hasm.ps1` expects `-InstallDir` (default `C:\HASM-Preview`) plus a launch/config file (auto-detected) or the `-WorkDir` layout. The hosted rehearsal bridges this with `-InstallDir <old PackageRoot> -WorkDir <WorkDir>` (`windows-upgrade-rehearsal.yml:226`); the owner document never says so. The launcher must pass exactly that pair, derived from `hasm-env.json`.
3. **Elevated stage executes user-writable content.** The quick start extracts to `C:\HasmTest` (user-writable) and then runs the elevated upgrade from there. Any process running as the same user could replace a script between the hash check and the elevated run. Inside a single-user test VM this is accepted preview risk, but the launcher design (section B.9) narrows the window and the plan lists it as a residual risk.

## OWNER DECISIONS and consolidated owner requests

Raised ONCE; none is approved by this document.

| ID | Question | Options | Recommendation |
|---|---|---|---|
| OWNER-WIN-1 | API lifecycle on the owner's machine | (A) manual: launcher `start`/`stop`/`status`, nothing persists across sign-out; (B) opt-in per-user, unelevated Scheduled Task "at logon" that runs `hasm-preview start`; (C) Windows service (roadmap Phase 4.5 slice E2; needs service account, ACL model of F-200, elevation to install) | A now (no persistence mechanism added to the owner's machine), B only if the owner asks after trying A, C only through Phase 4.5 E2/E4. PostgreSQL auto-start is the owner's PostgreSQL service setting, documented not scripted (B.5). |
| OWNER-WIN-2 | Test CA / server certificate validity (currently 7 days) | keep 7; 30 days; match package expiry | keep 7 days and ship `renew-cert` (renewal keeps databases, so the short life costs one command a week). Lengthening is a security-relevant default (CA is name-constrained, key deleted, so exposure is bounded) and stays the owner's call (F-414). |
| OWNER-WIN-3 | Code signing of scripts and installer (Authenticode) | (a) none for preview, rely on hash check + per-process bypass; (b) self-created signing certificate trusted by the owner (TrustedPublisher), no cost, trust only on machines where installed, does not help third-party testers; (c) commercial OV/EV code-signing certificate (recurring annual cost, identity validation of the legal entity, private key on a hardware token or cloud HSM as required by current CA rules, so CI signing needs a cloud-signing service or a self-hosted runner holding the token); (d) Microsoft managed signing service (recurring monthly fee, organisation eligibility and region restrictions apply; check current terms). All prices and eligibility are INDICATIVE and must be re-checked with vendors at decision time. | (a) for the internal preview; decide (c) or (d) inside Phase 4.5 together with the publisher update-signing custody already decided in 4.4-Q1 (D-231, offline custody) and the installer decision E4. Signing removes the execution-policy and SmartScreen friction at its root (an `AllSigned` machine accepts scripts signed by a trusted publisher; SmartScreen reputation still builds over time even for signed binaries), but it adds owner cost, key-custody duties and a CI secret in a protected workflow. Never commit any certificate or key. |
| OWNER-WIN-CI | Workflow-file changes (`.github/workflows/*`), which the lead's brief treats as owner-instruction items | One consolidated instruction covering: `windows-test-package.yml` (package copy list for new files, run new unit tests, F-201 pin), `desktop-package.yml` (F-201 pin), `windows-test-smoke.yml` (Restricted-policy + Zone.Identifier launcher step), `windows-upgrade-rehearsal.yml` (non-`-AllowElevatedApi` variant), and optionally a NEW path-filtered, PR-triggered, non-required workflow that runs the platform-independent `test-*.ps1` on `ubuntu-latest` (`pwsh`). Not touching `verification.yml`, `required-checks.json`, `tools/verify/**`. | Grant once, per package, so PKG-WIN-02..07 are not blocked. Without it the docs-only and script-only parts (PKG-WIN-01, parts of 02, 07) still proceed; the new files cannot be added to the package and nothing new runs on PRs. |
| OWNER-WIN-4 | Static rule check in `tools/verify/check-qa.js` style ("no `Set-ExecutionPolicy` without `-Scope Process`", "section 11 must not call exit 5 failure") | protected directory; or an equivalent self-test inside `scripts/windows-preview/test-launcher.ps1` | Use the self-test (no protected file touched); ask for `tools/verify/**` only if the owner wants it enforced repository-wide. |

Routine technical decisions made in this plan (D-048; record in `docs/DECISIONS.md` when implemented): hasm-env.json location and field list; step order of the resumable setup; threshold defaults (free disk fail below 2 GB / warn below 10 GB on the WorkDir and backup drives; renewal warning 24 h before expiry); launcher verb names and exit codes; which docs are rewritten.

---

# A. Per-finding remediation packages

Common notes for every package: independent full-diff review per PR (`docs/review-records/`), no migration (no database change in any package here; the migration-number question does not arise: main is company 0053 / system 0044 and `feature/phase-3-8c-s1b` may claim 0054, none of this touches it), `scripts/windows-preview/` and `docs/` are not protected files, no production-data or schema change. The preview stays "NOT VERIFIED on a real Windows machine" until the owner records results; hosted `windows-latest` runs are not evidence of the owner's first step.

## F-410 Execution policy and Mark-of-the-Web: PKG-WIN-01 (docs, immediate) and PKG-WIN-05 (launcher)

- **Root cause + evidence:** the unsigned `.ps1` files carry MOTW when the zip came from a browser and Explorer extraction propagates it; a default Windows 11 client policy refuses scripts; the quick start types `.\setup-test-environment.ps1` directly (`WINDOWS-PREVIEW-2026-12-05.md:20`); no document or script header mentions it (grep). Re-verified: `setup-test-environment.ps1:64` and `upgrade-hasm.ps1` dot-source `setup-helpers.ps1`/`upgrade-helpers.ps1`, each file is judged separately, so unblocking one file is not enough. Platform claim (UNVERIFIED here): Windows PowerShell 5.1 client default is `Restricted`; PowerShell 7 and Windows Server default `RemoteSigned`.
- **Impact:** the very first owner command fails (happened on Preview 16); the common internet advice (`Set-ExecutionPolicy Unrestricted`, machine-wide) would permanently weaken a protection. No data/security exposure from the defect itself.
- **Approach:**
  1. PKG-WIN-01 (now, docs only): add a "Run the scripts safely" section before step 4 of the owner quick start and a "READ THIS FIRST" block at the top of `docs/WINDOWS-TEST-GUIDE.md` (the only guide shipped in the package root, so it works without a workflow edit). Text in Appendix B and section D. Add a header note to each packaged script. Add "execution policy / MOTW / SmartScreen on extracted executables" to the NOT VERIFIED lists (`:110`, `:126`, Run 16 page).
  2. PKG-WIN-05: the launcher (section B) removes the typing of the policy switch.
  3. Tests: section E.
- **Components:** `docs/WINDOWS-PREVIEW-2026-12-05.md` (lines 20, 63, 74, 228-235), `docs/WINDOWS-PREVIEW-RUN-16.md` (branch `origin/docs/windows-preview-16`; merge state must be checked at implementation time), `docs/WINDOWS-TEST-GUIDE.md`, headers of `scripts/windows-preview/*.ps1`; launcher files under `scripts/windows-preview/`.
- **Regression tests:** documentation checks inside `test-launcher.ps1` (E.2): guide contains the exact `-ExecutionPolicy Bypass -File` and `Unblock-File` lines; no script/doc contains `Set-ExecutionPolicy` without `-Scope Process`, `Unrestricted`, or `LocalMachine`. Hosted: Zone.Identifier + Restricted step (needs OWNER-WIN-CI). Manual (owner/clean VM): browser download, Explorer extract, documented commands, `Get-ExecutionPolicy -List` identical before/after.
- **Migration/compat:** none. **Owner approval:** none for docs/scripts; OWNER-WIN-CI for the CI step; OWNER-WIN-3 for signing (long term).
- **Dependencies/order:** PKG-WIN-01 first (no dependency). **Effort:** XS (docs) + part of PKG-WIN-05. **Class:** immediate defect correction (docs); launcher = needs-owner-instruction for the workflow part.

## F-411 Setup run elevated: PKG-WIN-01 (docs) and PKG-WIN-02 (guard)

- **Root cause + evidence:** quick start says "open PowerShell as administrator" (`:20`, prerequisites `:63`); `setup-test-environment.ps1` has no `Test-Elevated`; it starts `Hasm.Api.exe` via `cmd.exe` from the current token (`:287-290`); `upgrade-hasm.ps1:949,1038,1173` refuses exactly that. Re-verified nothing in setup needs elevation: `icacls` on the user's own `%LOCALAPPDATA%` directory, `Import-Certificate ... Cert:\CurrentUser\Root` (user store, Windows asks for confirmation), DPAPI current-user (`:207`). The NSIS installer's elevation need is separate and unverified (UNVERIFIED: whether the Tauri NSIS bundle is per-user or per-machine; check `src/desktop/src-tauri/tauri.conf.json` `installMode` at implementation time).
- **Impact:** network-facing API runs with an Administrator token; with a different admin account's credentials the DPAPI credential, `CurrentUser\Root` CA and `%LOCALAPPDATA%` belong to the wrong account, producing certificate errors and undecryptable `runtime-db.cred`.
- **Approach:** (1) docs: "normal (non-elevated) PowerShell as the Windows user who will use the app" for setup; "Run as administrator" only for `-Upgrade/-Rollback` and, if per-machine, the installer. (2) Script: move `Test-Elevated` from `upgrade-hasm.ps1:352` into `setup-helpers.ps1` (single implementation, then delete the copy in the upgrade script); in `setup-test-environment.ps1` refuse when elevated unless a new explicit `-AllowElevatedApi` (same name and semantics as the upgrade script; used only by hosted CI where the runner is an Administrator). Refuse when the current token user differs from the interactive session user (compare `[Security.Principal.WindowsIdentity]::GetCurrent().User` with the owner of `explorer.exe` via `Get-CimInstance Win32_Process -Filter "Name='explorer.exe'"` + `GetOwnerSid`; if unavailable, WARN not FAIL). Hosted smoke and rehearsal (runner is Administrator) must then pass `-AllowElevatedApi` - this is a CI workflow edit (OWNER-WIN-CI) and must land in the SAME PR as the script guard, or the smoke job breaks.
- **Components:** `scripts/windows-preview/setup-test-environment.ps1`, `setup-helpers.ps1`, `upgrade-hasm.ps1` (remove duplicate definition), `test-setup-helpers.ps1`, docs above, `windows-test-smoke.yml` and `windows-upgrade-rehearsal.yml` (add switch).
- **Tests:** `test-setup-helpers.ps1`: guard function with an injected elevation provider (true => refusal text, false => proceed, true + switch => proceed with WARN); `Test-Elevated` returns a boolean on non-Windows (existing try/catch). Hosted smoke: assert default refusal when elevated and `-AllowElevatedApi` path still starts the API.
- **Compat/migration:** none; existing installations unaffected (restart verbs also refuse elevated start, consistent with upgrade script). **Owner approval:** none for scripts; OWNER-WIN-CI for the two workflow edits.
- **Dependencies:** PKG-WIN-02; the workflow edit must be coordinated (see above). **Effort:** S. **Class:** immediate defect correction (script guard fail-closed), after the docs fix.

## F-412 Preflight and half-install: PKG-WIN-02 (preflight, reorder) and PKG-WIN-04 (state, cleanup)

- **Root cause + evidence:** re-read `setup-test-environment.ps1` order: dirs/ACLs (`:186-188`) -> three password prompts -> `CREATE ROLE` (`:203`) -> DPAPI file (`:207`) -> Hasm.Admin steps (`:214-230`) -> certificates (`:248-252`) -> start. `Invoke-Tool` suppresses output (`:157`), `[Process]::Start` throws raw when the exe is missing (`:149`). Not repeatable (`:326`), and owner document `:230` forbids rerun. No script drops databases (grep `DROP DATABASE`: none) and `Hasm.Admin` has no list/drop-company command (case list inspected); company database names are derived from the company id by `CompanyRegistry` (not read in detail; UNVERIFIED how).
- **Impact:** one missing PATH entry or password typo wastes the attempt and leaves server-side state needing manual SQL; largest single contributor to "many attempts".
- **Approach (PKG-WIN-02, S-M):**
  1. New read-only function `Test-HasmPrerequisites` in `setup-helpers.ps1` (pure functions with injectable providers so they are unit-testable on Linux CI), run BEFORE any prompt or side effect, and also exposed as the `check` verb. Checks and messages: section B.2 and Section D.
  2. Tool resolution helper `Resolve-HasmTool -Name psql -Explicit <path> -SearchPaths ...` (explicit parameter first, then `Get-Command`, then `C:\Program Files\PostgreSQL\*\bin` newest first, then for openssl `C:\Program Files\Git\usr\bin`, `C:\Program Files\Git\mingw64\bin`); returns path + version; setup then uses the resolved absolute paths.
  3. Credential validation before side effects: `SELECT 1` and `select rolcreatedb, rolcreaterole, rolsuper from pg_roles where rolname = current_user` for each admin account using `PGCONNECT_TIMEOUT`; message names WHICH account failed.
  4. Reorder: certificate generation into `tls.staging` BEFORE the first database mutation, moved to `tls` only after all checks; openssl failure can no longer strand a database.
  5. Wrap `Invoke-Tool` start failures to report "<tool> could not be started: <path>" (still never printing tool output).
- **Approach (PKG-WIN-04, M):** `setup-state.json` (section B.4) with steps and results; resume skips completed steps; `-Cleanup` (verb `cleanup`) lists then, after a typed confirmation, undoes only what the state file proves this setup created (section B.6). Reconcile `WINDOWS-PREVIEW-2026-12-05.md:230` with it.
- **Components:** `setup-test-environment.ps1`, `setup-helpers.ps1`, new `cleanup` logic (inside the setup script or a new file; a new file needs the package copy list edit, so prefer the existing files unless OWNER-WIN-CI is granted), `test-setup-helpers.ps1`, docs.
- **Tests:** unit: tool resolution (found/not found/explicit), port check, PG version parse (`psql (PostgreSQL) 16.4` forms, `--version` of pg_dump older than server), role-attribute parse, state-file round trip, no-secret guard, step skip logic with fake step providers. Hosted (OWNER-WIN-CI): setup with `-OpenSslPath nonexistent.exe` exits before `CREATE ROLE` (assert role absent); wrong password creates nothing; setup, `cleanup`, setup again succeeds on the same cluster; interrupted-step simulation (kill after `CREATE ROLE`) then resume.
- **Compat:** existing finished installs have no `setup-state.json`; `cleanup` must refuse (or require explicit `-Adopt` with typed names) for installs it did not create. Never drop on port 5432 without the existing override; never drop a database whose name is not in the state file and matching `Test-SafeIdentifier`.
- **Verification needed before coding (independent verification first):** idempotency of `Hasm.Admin audit-keygen/encryption-keygen/init-system-db/grant-*` on rerun and how company DB names are derived; if a read-only listing is impossible without a new command, a tiny read-only `Hasm.Admin` command would be production code (separate PR, independent review). Prefer recording the company id from `register-company` and deriving the database name through the same naming function documented in `CompanyRegistry`; do not guess names by pattern.
- **Owner approval:** none for scripts/docs; the `cleanup` drops databases, so it needs the existing `-ConfirmDisposable` gate and an independent review. **Effort:** M + M. **Class:** immediate defect correction (preflight) + improvement (cleanup/resume).

## F-413 Restart and persisted parameters: PKG-WIN-03

- **Root cause + evidence:** re-read: `-StartBackendOnly` rebuilds the API environment from the current parameters (`Get-RuntimeEnv`, `:171-182`); only `runtime-db.cred`, TLS files and `api.pid` persist; forgetting `-PgLoopbackNoTls` gives a 90 s timeout with curl errors discarded (`:311`, `:315`); `api.pid` is overwritten without checking an existing process (`:300`); `upgrade-hasm.ps1 -StartApi` only works right after a deferral (`:1178`). Quick start never says how to restart.
- **Impact:** every reboot or closed shell costs a hand-assembled command and an opaque wait; wrong defaults silently point at the wrong server/keys.
- **Approach:** `hasm-env.json` (section B.3), `start`/`stop`/`status` verbs (B.5), `-WorkDir`-only start. Concretely: split the API start (setup `:284-315`) into a function `Start-HasmApi` in `setup-helpers.ps1`-style shared code used by setup and `start`; add already-running detection (read pid file, `Get-Process -Id`, verify `ProcessName -eq 'Hasm.Api'` and start time from the state to defeat PID reuse, check port 7241 owner via `Get-NetTCPConnection -LocalPort`); health loop prints the LAST curl error text (`--show-error`, capture stderr, classify certificate-expired vs connection refused vs 503 `database_unavailable`) instead of `2>$null`; PostgreSQL reachability check (TCP connect then `select 1`) before API start with the precise message "PostgreSQL not reachable on <host>:<port>".
- **Components:** `setup-test-environment.ps1` (`:264-326`), `setup-helpers.ps1`, new `hasm-preview.ps1` verbs, `WINDOWS-TEST-GUIDE.md:32`, quick start (new step "Next day / after a reboot").
- **Tests:** unit: env-file read/validate/reject-secret, precedence (explicit parameter that conflicts with the file is refused, not silently preferred), PID/process-name/start-time check with injected process table; hosted: kill API then `start -WorkDir` only; double start reports "already running" and leaves the pid file intact; stop PostgreSQL, assert the precise message.
- **Compat:** installs from earlier builds have no `hasm-env.json`; `start` must refuse with "run `hasm-preview adopt`" or accept `-FromParameters` once and then write the file (B.3 migration note).
- **Owner approval:** none for state file/helpers; OWNER-WIN-1 for autostart/service. **Effort:** M. **Class:** immediate defect correction (state file/start) + owner decision (autostart).

## F-414 Certificate renewal: PKG-WIN-03 (expiry check, `renew-cert`)

- **Root cause + evidence:** re-read `:249,:252,:253-254,:269,:311,:315`. Additional point verified: renewal does not need the old CA key: a new CA and server certificate are generated and the old CA entry removed from `CurrentUser\Root`; the audit/encryption keys, credentials and databases are independent of TLS (they are separate directories `audit-keys`, `enc-keys`, `credentials`), so renewal cannot affect data. The desktop app trusts through the Windows store, so a new CA must be re-imported (the `-TrustCa` prompt appears again).
- **Impact:** silent day-8 outage with a misleading error; the documented remedy ("new WorkDir") cannot work with existing data.
- **Approach:** `Get-CertificateExpiry` helper (X509Certificate2 `NotAfter`); `start`, `status`, `check` fail/warn with "test certificate expires on <date> / expired on <date>: run `hasm-preview renew-cert`"; `renew-cert` (B.7): stop API, generate into `tls.new`, validate the new chain with openssl `verify`, atomically swap directories keeping `tls.old` until the health check passes, remove the old `HASM test CA` entries by SUBJECT AND THUMBPRINT recorded in hasm-env.json (never every `CN=HASM test CA` blindly unless the owner confirms), import the new CA when `trustCa` is true, start, health-check against the new CA, verify the old CA no longer validates. Print expiry at the end of setup. Fix the wording in `WINDOWS-TEST-GUIDE.md:32` and `WINDOWS-PREVIEW-2026-12-05.md:67`.
- **Components:** `setup-test-environment.ps1` (certificate block `:236-262` extracted into a shared function `New-HasmTestCertificates`), `setup-helpers.ps1`, launcher, docs.
- **Tests:** unit: expiry helper with a fixture expired cert generated at test time (`openssl req -x509 -days 1 -not_after`/`-startdate`/`-enddate` exact flags depend on the openssl version; if unsupported, ship a base64 fixture generated once, clearly labelled test-only with no private key use); name-constraint and SAN assertions on a freshly generated pair (parse with `openssl x509 -text` or .NET); hosted: setup, `renew-cert`, health over the new CA, same journal readable, old CA refused.
- **Compat:** none for data. **Owner approval:** keep 7 days unless OWNER-WIN-2. **Effort:** M. **Class:** immediate defect correction.

## F-415 Exit 5 and the two-shell flow: PKG-WIN-01 (docs) and PKG-WIN-06 (script + rehearsal)

- **Root cause + evidence:** re-read `upgrade-hasm.ps1:14-20, :949, :1038-1040, :1066, :1173-1190`: `-Upgrade/-Rollback` need elevation (`:656` FAIL when not elevated, `:1066` for rollback), the API start is refused from an elevated shell, so a correct elevated `-Upgrade` ends with exit 5 and `api-start-deferred`; `-StartApi` additionally asks for the PostgreSQL admin password again (`:1190`) and re-passes the printed parameters. Owner document step 7 (`:23`) names neither; section 11 item 4 (`:233`) says exit 4 or 5 means roll back.
- **Impact:** a successful upgrade can be rolled back (rollback restores databases, so not data-destroying but wasteful and confusing); the real elevated path is the least rehearsed (`:94`, `:110` NOT RUN).
- **Approach:** (1) docs (PKG-WIN-01): rewrite section 11 item 4 and step 7 with the decision rule: "exit 5 is a failure ONLY IF `upgrade-state.json` does not list `api-start-deferred`" and the one-liner `Select-String -Path <BackupDir>\upgrade-state.json -Pattern api-start-deferred`; two-window recipe. (2) script (PKG-WIN-06): on exit 5/6 with the deferral recorded, print "THIS IS NOT A FAILURE: files and databases are upgraded. Open a NORMAL PowerShell (same Windows user) and run: ..." (the `Stop-Run` text at `:1040`). (3) launcher `upgrade` verb performs the whole flow from an UNELEVATED parent (B.8), so the owner never switches windows; the fallback two-window text stays. (4) rehearsal variant without `-AllowElevatedApi`.
- **Components:** `docs/WINDOWS-PREVIEW-2026-12-05.md` (`:23, :80-85, :212, :233`), Run 16 page, `upgrade-hasm.ps1` (message only), launcher, `windows-upgrade-rehearsal.yml`.
- **Tests:** unit: classification helper `Get-UpgradeExitMeaning -Exit 5 -State <obj>` (deferred vs failure) in `test-upgrade-helpers.ps1` style; doc self-test: section 11 item 4 must contain "api-start-deferred"; hosted: rehearsal without `-AllowElevatedApi` expects exit 5, then de-elevated `-StartApi` exit 0 and post-upgrade verification passes. If the hosted runner cannot de-elevate reliably, keep the item in NOT VERIFIED and record the owner as first tester (as the finding says).
- **Compat:** none; removing or weakening `Test-MayStartApi` is explicitly out of scope (security change, owner). **Owner approval:** none for docs/message; OWNER-WIN-CI for the rehearsal variant. **Effort:** XS (docs) + S (message) + M (rehearsal). **Class:** immediate defect correction (docs), needs independent verification first for the elevated path (a Windows clean-VM run by the owner or a hosted job).

## F-416 Unified launcher: PKG-WIN-05

Full design in section B. Package-sized: `scripts/windows-preview/hasm-preview.cmd`, `hasm-preview.ps1` (+ `README-FIRST.txt`), tests, package copy-list edit. **Effort:** L. **Class:** improvement; the docs, guards and helpers (PKG-WIN-01..04, 06) deliver value without it and it must not be started before the verbs it wraps exist (it calls the EXISTING scripts and duplicates no business or security logic).

## F-200 (service-account part): PKG-WIN-07

- **Root cause + evidence:** re-read `setup-test-environment.ps1:59-60,109,187-188` and `AuditKeys.cs:199-217` (also used for encryption keys and company credentials per the finding; re-verify the two call sites `Security/FileEncryption.cs:170` and `CompanyDatabase/CompanyCredentials.cs:62` at implementation time, not re-read here). `Protect-Directory` is generic, so the `M` grant lands on `tls`, `secrets`, `credentials`, `audit-keys`, `enc-keys` too, while newly created key/credential files are creator-only and unreadable to the service account. The option is half-built (no test passes `-ServiceAccount`; `docs/WINDOWS-UPGRADE-PREVIEW.md` mentions it only in passing).
- **Impact:** if used, the API cannot read its keys; an operator would widen ACLs by hand; the documented least-privilege statement is untrue.
- **Approach:** OPTION 1 (recommended now, XS, routine D-048): make `-ServiceAccount` fail closed: refuse with "not supported in this preview; service hosting is Phase 4.5 slice E2" and remove the grant line. Nothing working is removed (the option cannot currently work). OPTION 2 (with Phase 4.5 E2/E4, M): role-based grants (`Protect-Directory -Role Read|Modify`): Modify only on `audit-checkpoints`, `attachments`, `imports`; ReadAndExecute on `credentials`, `audit-keys`, `enc-keys`, `tls`, `secrets`; after each `Hasm.Admin` key/credential step, add an explicit read grant for the service account on the files created (or have the creating code take the service account as an input; that would be production code, defer to E2). The choice of service account type (virtual `NT SERVICE\<name>` vs dedicated local user) is the Phase 4.5 E4 architecture decision and is NOT made here.
- **Components:** `setup-test-environment.ps1`, `setup-helpers.ps1` (`Test-AccountName` stays), `test-setup-helpers.ps1`, `docs/WINDOWS-UPGRADE-PREVIEW.md:127` wording.
- **Tests:** Option 1: unit test that a non-empty `-ServiceAccount` is refused before any side effect. Option 2: Windows CI step with a local test user (`net user` on the runner; workflow edit, OWNER-WIN-CI), start API as that user, assert health and `audit-readiness`, assert it cannot write `tls\`, `enc-keys\`, `audit-keys\`.
- **Compat:** none. **Owner approval:** none for Option 1; Option 2 depends on E4. **Effort:** XS / M. **Class:** immediate defect correction (Option 1); Option 2 belongs to roadmap Phase 4.5.

## F-201 Floating `dtolnay/rust-toolchain@master`: PKG-WIN-08

- **Root cause + evidence:** re-read both lines; verified `@master` appears only in those two files (`grep -rn "rust-toolchain@" .github/workflows`). The `toolchain: 1.90.0` input pins the compiler, not the action code.
- **Approach:** replace `@master` by a full 40-hex commit SHA with a version comment, at least for these two packaging workflows. The SHA must be resolved at implementation time from the upstream repository (for example `gh api repos/dtolnay/rust-toolchain/commits/<tag-or-branch> --jq .sha`) and verified against the tag; do NOT copy a SHA from memory. Record SHA, date and refresh procedure in `docs/DECISIONS.md`. Optional follow-up: the same for `@stable` in `desktop.yml` and `picomatch-validation.yml` and for the `actions/*` refs (major tags) of the packaging workflows; a static "no `@master`/`@main`" check belongs to `tools/verify/**` (protected: OWNER-WIN-4).
- **Components:** `.github/workflows/desktop-package.yml:43`, `.github/workflows/windows-test-package.yml:73`.
- **Tests:** no code test; verification is a dispatch run of both workflows (manual-only) proving the toolchain still installs, plus `grep` assertion in review. A same-PR grep self-test cannot be added without touching protected files.
- **Compat:** none. **Owner approval:** workflow files => OWNER-WIN-CI (per lead brief; `CLAUDE.md` protected list names `verification.yml`/`tools/verify/**` etc. only, but the lead's rule is followed). **Effort:** XS. **Class:** nonessential improvement (Low); do together with other workflow edits in one owner instruction.

## F-202 Culture-dependent duplicate check: PKG-WIN-09

- **Root cause + evidence:** re-read lines `:128` and `:184`; no request-localization setup, so culture follows the Windows user locale of the process; no `InvariantGlobalization` setting found in csproj/props/appsettings by the finding's grep (not re-run in full).
- **Impact:** import advisory classification (Valid vs Conflict) depends on host locale (Turkish/Azeri dotted/dotless I); no posting or balance effect. Low.
- **Approach:** replace `StringComparison.CurrentCultureIgnoreCase` by `StringComparison.OrdinalIgnoreCase` on the trimmed strings (consistent with the other adapters/services listed above). Before changing, read how the account-name uniqueness rule is enforced elsewhere (for example `CompanySchema.Accounts.cs`, any SQL `lower(name)` index) and align, so the advisory check cannot disagree with the hard rule; if the hard rule normalises Arabic forms (alef variants, diacritics) and this check should too, that is a business-rule question and is NOT decided here (flag it, keep the change to culture independence only).
- **Components:** `src/backend/Hasm.Infrastructure/Imports/ChartOfAccountsImportAdapter.cs`; test in the existing imports test project (locate with `grep -rl ChartOfAccountsImportAdapter src/backend/*Tests*`).
- **Tests:** unit test running the analysis with `CultureInfo.CurrentCulture` set to `tr-TR` and `en-US` (restore in `finally`) over siblings `Income`/`INCOME` and `Işık`/`IŞIK`/`ışık`, asserting identical `Conflict` outcomes; the test must first assert globalization is not in invariant mode (`CultureInfo.CurrentCulture.CompareInfo`/`DOTNET_SYSTEM_GLOBALIZATION_INVARIANT` unset) and report inconclusive otherwise, so it cannot pass vacuously. Run under `dotnet test` on Linux (ICU) and not only on Windows. Optionally set `DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=false`/fixed culture in launch scripts: NOT recommended (hides the defect class); the code fix is the remedy.
- **Compat/migration:** none; already-imported data unaffected (advisory only). The change can newly flag or unflag rows only on exotic locales. **Owner approval:** none (routine, D-048; no accounting rule change). **Effort:** XS. **Class:** nonessential improvement (Low), can run in parallel with everything.

---

# Package overview (PR-sized)

| Package | Fixes | Files (indicative) | Size | Parallel with | Needs |
|---|---|---|---|---|---|
| PKG-WIN-01 Onboarding docs correction | F-410 (docs), F-411 (docs), F-415 (docs), F-414 wording, NOT VERIFIED list | `docs/WINDOWS-PREVIEW-2026-12-05.md`, `docs/WINDOWS-TEST-GUIDE.md`, Run 16 page, script header comments; draft in Appendix B | XS, ~150 lines of docs | everything | nothing; first |
| PKG-WIN-02 Setup guards and preflight | F-411 (guard), F-412 (preflight, cert-first reorder, tool resolution, credential check) | `setup-test-environment.ps1`, `setup-helpers.ps1`, `upgrade-hasm.ps1` (remove duplicate `Test-Elevated`), `test-setup-helpers.ps1` | M, ~350 lines | PKG-WIN-07, 08, 09 | `-AllowElevatedApi` change in smoke/rehearsal workflows lands in the same PR (OWNER-WIN-CI) |
| PKG-WIN-03 State file, start/stop/status, cert renewal | F-413, F-414 | `setup-test-environment.ps1`, `setup-helpers.ps1`, new functions, `test-setup-helpers.ps1`, docs | M-L, ~450 lines | PKG-WIN-07, 08, 09 | after 02 (shares helpers) |
| PKG-WIN-04 Resumable setup and cleanup | F-412 (state, cleanup, undo) | same scripts, tests, docs `:230` | M, ~350 lines | PKG-WIN-06..09 | after 02 and 03; independent verification of `Hasm.Admin` idempotency and company DB naming first |
| PKG-WIN-05 Unified launcher | F-416, F-410 (launcher part) | `hasm-preview.cmd`, `hasm-preview.ps1`, `README-FIRST.txt`, `test-launcher.ps1`, `windows-test-package.yml` copy list | L, ~600 lines | PKG-WIN-07..09 | after 02-04 and 06; OWNER-WIN-CI |
| PKG-WIN-06 Upgrade exit-5 clarity and rehearsal | F-415 (script message, rehearsal) | `upgrade-hasm.ps1` (message), `test-upgrade-helpers.ps1`, `windows-upgrade-rehearsal.yml` | S-M | PKG-WIN-02..04 | OWNER-WIN-CI for the rehearsal part |
| PKG-WIN-07 Service-account fail-closed | F-200 (service-account part) | `setup-test-environment.ps1`, `test-setup-helpers.ps1`, `docs/WINDOWS-UPGRADE-PREVIEW.md` | XS | all | nothing (Option 1); Option 2 belongs to roadmap Phase 4.5 E2/E4 |
| PKG-WIN-08 Pin rust-toolchain action | F-201 | `desktop-package.yml`, `windows-test-package.yml` | XS | all | OWNER-WIN-CI; resolve the SHA at implementation time |
| PKG-WIN-09 Culture-independent name check | F-202 | `ChartOfAccountsImportAdapter.cs` + one test | XS | all | nothing |

Recommended order: 01 -> (02, 07, 09 in parallel) -> 03 -> (04, 06 in parallel) -> 05 -> 08 with the next workflow instruction. 01, 07 and 09 can start today. No package touches a migration, so no coordination with the migration queue is needed.

---

# B. Design: unified Windows preview launcher (documentation only, nothing implemented)

Goal: one entry point, `hasm-preview`, that an owner can run on a stock Windows 11 machine without knowing PowerShell, that validates the machine first, remembers the non-secret installation parameters, can be restarted, renewed, cleaned up and upgraded, and never weakens a security control. It WRAPS the existing scripts (`setup-test-environment.ps1`, `upgrade-hasm.ps1`) and shares their helpers; it duplicates no accounting, database or security logic. Routine technical design under D-048; record in `docs/DECISIONS.md` when built. Everything marked UNVERIFIED must be proven on a clean Windows 11 VM before it is claimed.

## B.1 Files and verbs

Package root after PKG-WIN-05 (new files marked +; the package copy list in `windows-test-package.yml` must name them, OWNER-WIN-CI):

```
README-FIRST.txt            +  (Appendix A; covered by SHA256SUMS.txt)
hasm-preview.cmd            +  3-line starter, per-process bypass, no policy change
scripts\hasm-preview.ps1    +  verbs and shared orchestration
scripts\setup-test-environment.ps1, setup-helpers.ps1, upgrade-hasm.ps1, upgrade-helpers.ps1   (existing)
WINDOWS-TEST-GUIDE.md, package-manifest.json, SHA256SUMS.txt, backend\, desktop\            (existing)
```

`hasm-preview.cmd` (design, not final code):

```
@echo off
rem Starts the HASM preview launcher for THIS process only. It changes no execution policy, no registry, no machine setting.
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\hasm-preview.ps1" %*
exit /b %ERRORLEVEL%
```

Optional hardening in the `.cmd` before the call: hash the launcher script with `certutil -hashfile "%~dp0scripts\hasm-preview.ps1" SHA256` and look the value up in `SHA256SUMS.txt` with `findstr`; abort when absent (UNVERIFIED: certutil output format differs between Windows builds, compare case-insensitively with spaces removed). If the PowerShell start fails with a policy error (Group Policy overrides the per-process switch), the `.cmd` runs a probe once (`hasm-preview.ps1 --probe`); on failure it prints the diagnostic `Get-ExecutionPolicy -List` plus message HP-002 (catalogue D). Honest limit: a hash list that ships inside the package proves integrity (partial download, accidental change), NOT authenticity; authenticity needs the SHA-256 of `SHA256SUMS.txt` (or of the installer) obtained through a second channel (the lead, as the owner document already says for the installer) or a signature (OWNER-WIN-3). The launcher therefore prints the SHA-256 of `SHA256SUMS.txt` and asks the owner to compare it with the value in the build page.

Verbs (all accept `-WorkDir`, default `%LOCALAPPDATA%\HasmTest`; none accepts a password argument):

| Verb | Purpose | Elevation | Writes |
|---|---|---|---|
| `check` | read-only prerequisite validation (B.2) and hash verification | no (warns if elevated) | nothing |
| `unblock` | remove Mark-of-the-Web, only from files listed in `SHA256SUMS.txt` AFTER their hash matched; prints count | no | Zone.Identifier streams of verified files |
| `setup` | resumable install (B.4) with preflight, writes `hasm-env.json` | refused if elevated | WorkDir, DB objects, user store CA (with `-TrustCa`) |
| `start` / `stop` / `status` | API lifecycle (B.5) | refused if elevated (`status` allowed) | `runtime.json`, logs |
| `renew-cert` | replace test CA + server certificate, keep data (B.7) | no | `tls\`, user store |
| `cleanup` | list then undo a (half-)install (B.6) | no | drops DBs/role created by this setup, WorkDir |
| `upgrade` / `rollback` | wraps `upgrade-hasm.ps1` (B.8) | parent unelevated, one elevated child | per upgrade script |
| `repair-credential` | re-create the runtime login password when the DPAPI file is unreadable (B.10) | no | role password, `runtime-db.cred` |

Exit codes: 0 success; 1 usage/internal; 2 refused or prerequisites failed (nothing modified); 3/4/5/6/7 pass through the `upgrade-hasm.ps1` meaning (B.8, with exit 5 translated to a plain-language result when `api-start-deferred` is recorded); 20 hash verification failed; 21 policy/Group Policy blocks scripts (set by the `.cmd`); 22 wrong account or elevation state; 23 state or env file invalid/tampered; 24 certificate expired. Every non-zero exit prints a catalogue ID (section D).

## B.2 `check`: prerequisite validation

Read-only, runs before any prompt or side effect, also called by `setup`, `start` and `upgrade`. Output: one line per check `[PASS|WARN|FAIL] HP-nnn message -> fix`, then a one-line verdict and exit 0 or 2. Pure decision functions take injected "providers" (scriptblocks returning facts), so they are unit-testable on Linux.

| ID | Check | How (design) | Level |
|---|---|---|---|
| P01 | PowerShell version and language mode | `$PSVersionTable.PSVersion` >= 5.1; `$ExecutionContext.SessionState.LanguageMode` equals `FullLanguage` (scripts use .NET calls; Constrained Language, e.g. WDAC, cannot run them) | FAIL |
| P02 | Execution policy diagnostics | print `Get-ExecutionPolicy -List`; if `MachinePolicy` or `UserPolicy` is set (Group Policy), say the per-process switch is ignored and an administrator must act (HP-002) | INFO / WARN |
| P03 | Elevation state | `Test-Elevated` (moved into `setup-helpers.ps1`); FAIL for setup/start/stop when elevated unless `-AllowElevatedApi`; WARN for the account mismatch case in B.8 | FAIL |
| P04 | Interactive account | current token SID equals the owner SID of `explorer.exe` (UNVERIFIED mechanism; WARN when it cannot be determined) | FAIL / WARN |
| P05 | openssl | `Resolve-HasmTool openssl` (explicit parameter, `Get-Command`, `C:\Program Files\Git\usr\bin`, `...\mingw64\bin`); `openssl version`, needs OpenSSL >= 1.1.1 because the setup uses `req -x509 -addext` | FAIL |
| P06 | psql, pg_dump, pg_restore (and optional pg_ctl) | resolve + `--version`; `pg_dump` major must be >= the server major or dumps are refused by PostgreSQL | FAIL (upgrade) / WARN (setup) |
| P07 | PostgreSQL server | TCP connect `host:port` (HP-020 "not reachable"); port 5432 refusal as today (`Test-PgPortAllowed`); `select current_setting('server_version_num')::int` >= 160000; both admin accounts authenticate (`SELECT 1`) and `rolcreatedb`/`rolcreaterole` are true and `rolsuper` is false; `-PgLoopbackNoTls` only for loopback (`Test-LoopbackHost`); message names which account failed | FAIL |
| P08 | WebView2 runtime | registry `HKLM:\SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}` value `pv`, else `HKCU:\Software\Microsoft\EdgeUpdate\Clients\{...}`; needed for the desktop app only | WARN (FAIL on Windows 10 if the installer is to be run) |
| P09 | VC++ runtime | `HKLM:\SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\X64` value `Installed` = 1 or `System32\vcruntime140.dll`; UNVERIFIED whether any HASM binary needs it (the .NET backend is self-contained; the Tauri executable's linkage must be checked on a clean VM before this check is promoted above WARN) | WARN |
| P10 | Ports | `https://localhost:7241` (from `-ApiUrl`) not in use by a foreign process (`Get-NetTCPConnection -State Listen -LocalPort`, fallback `[IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners()`); if held by our own `Hasm.Api` (runtime.json) it is "already running", not a conflict | FAIL / INFO |
| P11 | Disk | free space on the WorkDir drive (fail < 2 GB, warn < 10 GB) and, for upgrade, on the backup drive (the upgrade script has `Test-DiskSpace`; reuse); WorkDir on NTFS (icacls/ACL model requires it) | FAIL / WARN |
| P12 | Path hygiene | no `%` in WorkDir (existing rule), warn for a OneDrive-redirected path or a path longer than 150 characters | FAIL / WARN |
| P13 | Mark-of-the-Web census | count package files with a `Zone.Identifier` stream (`Get-Item -Stream Zone.Identifier -ErrorAction SilentlyContinue`, NTFS only); report count and the `unblock` verb; executables with MOTW can trigger SmartScreen/Smart App Control | INFO / WARN |
| P14 | Package integrity | every line of `SHA256SUMS.txt` (format `hash  ./relative/path`, written by `find . -type f ! -name SHA256SUMS.txt`) matches; missing file = FAIL; an executable or script present but unlisted = WARN; prints SHA-256 of `SHA256SUMS.txt`; `package-manifest.json` commit printed | FAIL |
| P15 | Existing install | `hasm-env.json` / `setup-state.json` present: tell the owner whether this is fresh, resumable, or installed (prevents the "rerun on existing databases" trap) | INFO |
| P16 | Certificates | existing test CA / server cert `NotAfter` (B.7); existing `CN=HASM test CA` entries in `Cert:\CurrentUser\Root` (more than one = WARN) | WARN / FAIL (expired, start only) |

Do NOT check or require: .NET, Node, Rust, Visual Studio (not needed on the test machine per the owner document).

## B.3 `hasm-env.json` (non-secret installation parameters)

- **Location:** `<WorkDir>\hasm-env.json`; default WorkDir `%LOCALAPPDATA%\HasmTest`. A non-default WorkDir is remembered by a one-field pointer `%LOCALAPPDATA%\HasmPreview\workdir.json` (`{"workDir":"..."}`, validated like any other path) so verbs work without parameters; the pointer is optional and deleted by `cleanup`.
- **ACL:** it lives inside a directory already protected by `Protect-Directory` (only the current user, SYSTEM, Administrators; inherited grants removed; `Assert-DirectoryHardened` is run on the directory before the file is read; any broad-group allow rule means refuse, exit 23). The file itself carries no secret, so the ACL protects INTEGRITY (nobody else may redirect paths), not secrecy.
- **Write discipline:** UTF-8 without BOM, written to `hasm-env.json.tmp` then `Move-Item -Force` (atomic on NTFS); size cap 64 KB on read; schema version checked; unknown keys REFUSED (not ignored); reparse points (symlinks/junctions) in the path refused.
- **Fields (all scalars, arrays of validated scalars):**

| Field | Example | Validation on load |
|---|---|---|
| `schemaVersion` | 1 | integer, known |
| `createdUtc`, `updatedUtc` | ISO 8601 | parse |
| `hasmCommit`, `packageVersion` | 40-hex, `0.0.0-internal.17` | regex |
| `packageRoot` (inner folder holding `backend\` and `admin\`) | `C:\HasmTest\package` | exists, contains both exes |
| `workDir` | `C:\Users\<u>\AppData\Local\HasmTest` | equals actual location, no `%` |
| `apiUrl` | `https://localhost:7241` | `Test-HttpsOrigin` |
| `pgHost`, `pgPort`, `pgLoopbackNoTls`, `pgRootCertPath` | `localhost`, 5433, true, `` | `Test-LoopbackHost`/`Test-PgPortAllowed`; no-TLS only for loopback |
| `pgAdminUser`, `pgRoleAdminUser` (names only) | `hasm_createdb` | plain role-name regex used by the setup script |
| `systemDatabaseName`, `runtimeRole`, `adminLogin`, `keyId` | `hasm_test_system`, ... | `Test-SafeIdentifier`, `Test-LoginName`, `Test-KeyId` |
| `companyIds` (GUIDs), `companyDatabases` (names, filled once derivation is verified, B.6) | | GUID regex / `Test-SafeIdentifier` |
| `pgBinDir`, `psqlPath`, `opensslPath` | absolute paths | informational for non-elevated verbs; IGNORED by the elevated stage (B.9) |
| `pgData`, `pgServiceName` (optional) | `C:\pgdata5433`, `postgresql-x64-16` | path / `[A-Za-z0-9_.-]+`; used only to print or run the start hint (B.5) |
| `trustCa`, `caSubject`, `caThumbprint`, `previousCaThumbprints[]`, `certNotAfterUtc` | | 40/64-hex thumbprint; subject must equal `CN=HASM test CA` |
| `expectedSystemMax`, `expectedCompanyMax` | 44, 53 | integers, copied from `package-manifest.json` (see B.8) |
| `setupComplete` | true | boolean |

- **Volatile state is NOT in this file:** `<WorkDir>\runtime.json` (`pid`, `processStartUtc`, `startedUtc`, `apiUrl`) replaces the bare `api.pid` (which stays for compatibility); upgrade progress stays in `upgrade-state.json`; setup progress in `setup-state.json` (B.4).
- **Never stored (testable denylist):** any password (PostgreSQL admin, runtime role, first administrator, TOTP), the DPAPI blob or any copy of `runtime-db.cred`, connection strings with credentials, audit/encryption key material, company credential file contents, TOTP seeds, recovery codes, tokens, private keys (the CA key is deleted by design), `HASM_*_PASSWORD` values, free-form command lines or environment blocks (no "command" fields: configuration is data, never code). A write guard rejects any key or value matching `password|passwd|secret|token|private|cred|connectionstring|seed` (case-insensitive) except an allow-listed field name such as `runtimeRole`; a unit test enforces the guard in both directions.
- **Trust model:** the file is a convenience cache, not an authority. Every value is re-validated with the existing helpers before use, and explicit command-line values that conflict with the file are refused (never silently preferred), so a stale or edited file cannot redirect the launcher to another server or key directory unnoticed.
- **Legacy installs** (set up before the launcher): `start` finds no file and refuses with HP-023 and the one-time adoption command `hasm-preview adopt -PackageRoot ... -PgPort ... [same options as the original setup]`, which validates the parameters against the live installation (role exists, system DB reachable, cred decrypts, certs present) and only then writes the file.

## B.4 Safe, resumable `setup`

Principles: read-only checks first; no server-side effect before all local prerequisites and both database logins are proven; every effect recorded in `<WorkDir>\setup-state.json` (steps with `started`/`done`, non-secret results such as company ids, the DB names created, the role name, the CA thumbprint; same atomic-write rules and denylist as B.3); resume skips `done` steps; a step found `started` but not `done` is handled by its class, never blindly repeated.

| # | Step | Class on resume |
|---|---|---|
| 0 | `check` (B.2) | always re-run |
| 1 | generate CA + server certificate into `tls.staging` (openssl; moved here from after the databases) | safe to redo (staging overwritten) |
| 2 | create directories with `Protect-Directory` | idempotent |
| 3 | collect secrets (three passwords) and validate both PG logins (`SELECT 1`, role attributes) | not persisted; re-prompted |
| 4 | generate runtime password, write DPAPI `runtime-db.cred`, record `cred-staged` | safe to redo only before step 5 |
| 5 | `CREATE ROLE` (record `role-create-started` BEFORE, `role-created` after) | if `started` and the role exists and `cred-staged` matches: `ALTER ROLE ... PASSWORD` from the stored credential, ONLY because the state proves this setup began creating it; a pre-existing foreign role of that name is refused |
| 6-12 | `Hasm.Admin`: audit-keygen, encryption-keygen, init-system-db, grant-system-runtime, bootstrap-admin, audit-readiness, then per company register/provision/grant-runtime/grant-admin | each recorded `done` with its result (company id after `register-company`). A `started`-not-`done` step whose idempotency is NOT proven (register-company creates a new company; bootstrap-admin; key generation that refuses overwrite) means STOP and offer `cleanup`, never a retry. Idempotency of each command must be verified in `src/backend/Hasm.Admin/Program.cs` and the called services before implementation (UNVERIFIED) |
| 13 | swap `tls.staging` to `tls`, import CA (`-TrustCa`, Windows confirmation), record thumbprint | safe to redo |
| 14 | start API, health check against the new CA | safe to redo |
| 15 | write `hasm-env.json` with `setupComplete: true`; print the three next-day commands and the certificate expiry date | |

Resume rules: parameters are read from the state file; a conflicting command-line value is refused; the first administrator's password is never stored, so a resume after step 11 never calls `bootstrap-admin` again.

## B.5 `start`, `stop`, `status` and PostgreSQL after reboot

- **`start`:** refuse if elevated; load and validate `hasm-env.json`; `check` subset (tools not needed): certificate expiry (expired => exit 24 with HP-040; under 24 h => WARN), PostgreSQL TCP reachability with the precise message "PostgreSQL is not reachable on <host>:<port>" (HP-020) plus the start hint below, DPAPI credential decrypt (failure => HP-041, `repair-credential`), port and already-running detection (`runtime.json` pid + process name `Hasm.Api` + process start time compared with the recorded one to defeat PID reuse; an existing healthy API => "already running", pid file untouched). Then the existing detached start (`cmd.exe /d /c` with stdout/stderr to files, no console handle held), environment rebuilt from the file by one shared `Get-RuntimeEnv`, forbidden-variable check (`Test-ForbiddenApiEnvName`) unchanged. The health loop shows the LAST curl error classified by curl exit code (60 certificate, 7 connection, 28 timeout, 22 with HTTP 503 `database_unavailable`) and tails of `api.err.log` (never printed by default if they could carry connection details; printed only with `-Logs`), instead of today's discarded `2>$null`.
- **`stop`:** read `runtime.json`; verify process name and start time; `Stop-Process -Id` on `Hasm.Api.exe` and its `cmd.exe` parent, wait up to 10 s, report; never kills by image name alone.
- **`status`:** API process and uptime, health and readiness result (readiness path to be confirmed from the guide, `WINDOWS-TEST-GUIDE.md:28`), PostgreSQL reachable, `Get-Service` state and start type for `pgServiceName` if set (read-only, no elevation), certificate expiry and CA trust state (thumbprint present in `Cert:\CurrentUser\Root`), package version/commit, WorkDir, log locations, next suggested action.
- **PostgreSQL recovery after a reboot (documentation, no new privileges):** an installer-created Windows service (EDB installer, `postgresql-x64-<n>`) normally has start type Automatic and returns by itself (UNVERIFIED for the owner's server; `status` prints the start type so it is checked, not assumed). A cluster started by `pg_ctl` does not return: the hint printed is `& "<pgBinDir>\pg_ctl.exe" start -D "<pgData>" -l "<pgData>\startup.log"` (from `hasm-env.json`, only when `pgData` is recorded); starting a stopped Windows service needs an elevated window, so the launcher prints `Start-Service <name>` for an Administrator PowerShell rather than elevating itself. Order after a reboot is always PostgreSQL first, then `hasm-preview start`; if PostgreSQL is late, `start -WaitForPostgres <seconds>` (default 0) polls instead of failing.
- **Autostart (OWNER-WIN-1 option B, NOT part of the first launcher):** an opt-in `autostart enable|disable` verb would create/remove ONE per-user, unelevated, "run only when user is logged on" Scheduled Task (`schtasks /Create /SC ONLOGON /RL LIMITED`, task name `HASM Preview API`, action `hasm-preview.cmd start -WaitForPostgres 120`), no stored password, removed by `cleanup`. A Windows service (option C) is Phase 4.5 slice E2 and also needs the F-200 ACL model and a service-account decision (E4).

## B.6 `cleanup` (undo of a half-install)

- Default is a dry run that LISTS exactly what it would remove and why, each item tied to the state file: databases `systemDatabaseName` and recorded company databases (dropped with the CREATEDB account), role `runtimeRole` (CREATEROLE account), the `HASM test CA` entries by recorded thumbprint(s) from `Cert:\CurrentUser\Root`, `<WorkDir>` (including keys and credentials: the listing says plainly that audit and encryption keys are destroyed and any data in those databases becomes unreadable), the pointer file and the optional Scheduled Task.
- Execution requires `-Execute` plus a typed confirmation of each database name (the same pattern as `-Rollback -RestoreDatabases`), `-ConfirmDisposable`, refuses port 5432 without the existing override, refuses any name not recorded in the state AND not matching `Test-SafeIdentifier`, refuses when an API process is running (`stop` first), uses parameterised `DROP DATABASE IF EXISTS "<name>"` composed only from validated identifiers, stops at the first error and keeps the state file so the next run can continue.
- Company database names: the setup records the company id only (`register-company` output). How the name derives from the id (`CompanyRegistry`) must be read and verified before implementation; if it cannot be derived deterministically from the id, a read-only listing from the system database through the CREATEDB account is the fallback; adding a read-only `Hasm.Admin` command would be production code and needs its own PR and independent review. Names are NEVER guessed by pattern.
- For an install without `setup-state.json` (legacy) `cleanup` refuses, prints the manual SQL from the guide, and offers `-Adopt` only with typed names. The VM snapshot remains the first recommendation for the owner (`WINDOWS-PREVIEW-2026-12-05.md:234`); the owner document `:230` is reconciled to "if setup stops, run `hasm-preview setup` again to resume, or `hasm-preview cleanup` to undo; do not delete anything by hand".

## B.7 `renew-cert` (7-day test CA, no data loss)

1. Refuse if elevated; load env; `stop` the API.
2. Generate a new CA and server certificate into `tls.new` with the SAME code path as setup (`New-HasmTestCertificates`: ECDSA P-256, name constraints for `localhost`, `127.0.0.1` and the `-ApiUrl` host, server SAN, CA key deleted after signing, validity per OWNER-WIN-2, default 7 days); `openssl verify -CAfile` the new chain; check `NotAfter` of both.
3. Rename `tls` to `tls.old`, `tls.new` to `tls`; keep `tls.old` until step 6.
4. Trust store: remove ONLY thumbprints recorded in `caThumbprint`/`previousCaThumbprints` (after showing them), import the new CA when `trustCa` is true (Windows confirmation), record the new thumbprint and move the old into `previousCaThumbprints`.
5. `start`; health check against the NEW `ca.pem`; negative check that the OLD `ca.pem` no longer validates the new server certificate.
6. Success: delete `tls.old` (contains the old server key), update `certNotAfterUtc`; failure: swap back, restore trust, report HP-042. Databases, keys, credentials, DPAPI file are never touched, so the audit chain and company data are unaffected.
7. `status`/`start` print the expiry date and warn 24 h ahead; setup prints "works until <date>".

## B.8 Upgrade integration (two shells, exit 5)

The existing `upgrade-hasm.ps1` stays the engine and keeps every safeguard (backup first, restore verification, `Test-MayStartApi`, exit codes). Facts re-verified: `-Upgrade`/`-Rollback` FAIL when not elevated (`:656`, `:1066`); the API start is refused from an elevated shell unless `-AllowElevatedApi` (`:949`); an elevated `-Upgrade` therefore ends with exit 5 and the state step `api-start-deferred`; `-StartApi` only works after such a deferral (`:1178`), asks for the PostgreSQL administrator password again (`:1190`); the process check refuses/handles a running `Hasm.Api` (`Test-ProcessState`).

`hasm-preview upgrade` (and `rollback` with exit 6 and `rollback:api-start-deferred`) flow, executed by an UNELEVATED parent:

1. `check` plus package hash verification of the NEW package (the launcher's own package root, the "outer folder" of the owner document); load `hasm-env.json` of the installed system (or adopt, B.3).
2. Map parameters (the pair the hosted rehearsal already proves, `windows-upgrade-rehearsal.yml:226`): `-PackageRoot` = new outer folder; `-InstallDir` = recorded inner `packageRoot`; `-WorkDir`; `-PgBinDir`; `-PgAdminUser`/`-PgRoleAdminUser`; `-CaCertPath` = `<WorkDir>\tls\ca.pem`; `-ApiUrl`; `-ExpectedSystemMax/-ExpectedCompanyMax` read from the NEW `package-manifest.json`. Today these maxima are typed by hand (Run 16: 44 and 53) and drift with every merged migration; PKG-WIN-05 adds `expectedSystemMax`/`expectedCompanyMax` to the manifest, derived at build time from the migration files (workflow edit, OWNER-WIN-CI). Until then the launcher passes nothing and prints a WARN that the maxima are unchecked (0 = not checked, `upgrade-hasm.ps1:84`).
3. Show the Preflight (`-Preflight`, unelevated is allowed, it only WARNs about elevation, `:656`). Owner confirms.
4. `stop` the API (confirmation).
5. Elevated step: `Start-Process powershell.exe -Verb RunAs -Wait -PassThru -ArgumentList '-NoProfile','-ExecutionPolicy','Bypass','-File',<hasm-preview.ps1>,'_elevated-upgrade', <validated non-secret parameters>`. Parameters travel on the command line (never via a user-writable temp file read by an elevated process), the PostgreSQL password is prompted INSIDE the elevated window (`Read-Host -AsSecureString`, as the upgrade script already does), the window stays open until Enter so output is not lost, the log is written to `<BackupDir>\upgrade.log` as today. The elevated stage re-validates every parameter, re-verifies `SHA256SUMS.txt` of the package immediately before calling the upgrade script, ignores `psqlPath`/`opensslPath`/`pgBinDir` from the file unless they are under `%ProgramFiles%`/`%ProgramFiles(x86)%`, and compares its own account SID with the parent's SID passed in; a mismatch (UAC asked for a DIFFERENT administrator account) aborts with exit 22 before any change: HP-032.
6. Interpret the exit code in plain language in the parent: 0 = done; 2 or 3 = nothing was modified, fix and rerun; 4 = failed after modification started, databases may be partly migrated, print the exact `rollback` command with the BackupDir; 5 = read `<BackupDir>\upgrade-state.json`: if it lists `api-start-deferred` then print "THIS IS NOT A FAILURE" and continue to step 7, otherwise "upgrade verification failed; do not start the old API; roll back"; 6 analogous for rollback; 7 = declined.
7. Unelevated parent runs `upgrade-hasm.ps1 -StartApi -BackupDir <dir> ...` itself (prompts for the PostgreSQL password once more, documented), which also runs the post-upgrade verification. BackupDir discovery: the newest `<BackupRoot>\upgrade-*` folder created after the elevated step began, confirmed with the owner (UNVERIFIED mechanism; fallback: ask for the path printed by the elevated window).
8. Update `hasm-env.json` (new commit/version; previous values kept as `previous`), run `status`. If any step is skipped the launcher prints the manual two-window recipe of Appendix B unchanged, so the launcher is a convenience, not the only path.

## B.9 Security guardrails of the elevated stage (residual risk R-1)

The package folder (`C:\HasmTest\...`) is user-writable, so any same-user process could alter a script between the hash check and an elevated run. A UAC consent prompt with a split token does not change that. Mitigations in the design: elevation only for the narrow upgrade/rollback step; hash verification inside the elevated process immediately before execution; no executable paths or file-sourced parameters accepted by the elevated stage beyond the allow-list above; parameters validated by the existing `Test-*` helpers; nothing downloaded; the user is told. Not mitigated in preview: a malicious same-user process winning the race. Acceptable for a disposable test VM (the owner document already says VM with snapshot); a proper answer is signed scripts or an installer in an admin-only location (Phase 4.5, OWNER-WIN-3). Severity of the residual risk: Medium, scoped to the internal preview; record it in the review record of PKG-WIN-05.

## B.10 Recovery matrix

| Situation | Action |
|---|---|
| Reboot or closed shell | start PostgreSQL (if not automatic), then `hasm-preview start` |
| Day 8, certificate expired (HP-040) | `hasm-preview renew-cert` |
| Setup stopped half way | `hasm-preview setup` again (resumes) or `hasm-preview cleanup` |
| Upgrade exit 5 | read the state; deferred => second step is automatic or printed; otherwise rollback |
| Upgrade exit 4 | `rollback` as printed; keep backup folder and `_failed_<date>` databases |
| `hasm-env.json` missing/corrupt (HP-023) | `adopt` with the original parameters; the file is a cache, never the only record |
| DPAPI credential unreadable (new Windows profile, reset user, other account) HP-041 | `repair-credential`: prompts for the CREATEROLE account, runs `ALTER ROLE <runtimeRole> PASSWORD '<new random>'` and rewrites the DPAPI file; whether other per-company credential files depend on the same role password must be verified in `grant-company-runtime` before implementing (UNVERIFIED) |
| API exits at once | `status -Logs` shows the tail of `api.err.log`; typical causes in the catalogue |
| Wrong account (CA trusted in the admin account, DPAPI of another user) | `cleanup` is NOT needed: run `renew-cert` as the correct user (re-imports the CA there); credential issue => `repair-credential` |
| Anything unclear | VM snapshot restore (unchanged recommendation) |

---

# C. Execution policy and signing: what the owner is told and why

**What to tell the owner (exact, safe):**

1. Before extracting the downloaded zip: right-click the zip, Properties, tick Unblock, OK; or in a normal PowerShell `Unblock-File -LiteralPath "$env:USERPROFILE\Downloads\<the zip name>.zip"`. (Explorer's Extract All copies the downloaded-from-Internet mark onto every extracted file, including the nested `HASM-Backend-win-x64.zip`; unblocking BEFORE extraction avoids that. UNVERIFIED on the owner's machine; the platform behaviour is documented by Microsoft.)
2. Verify the hashes (section 3 of the owner document). Then, if the folder was extracted before unblocking: `Get-ChildItem -LiteralPath C:\HasmTest -Recurse -File | Unblock-File`. This removes only the download mark, per file, and is reversible by downloading again.
3. Run scripts only through a per-process bypass, never by changing a setting: `powershell.exe -NoProfile -ExecutionPolicy Bypass -File <script> <parameters>` (or double-click `hasm-preview.cmd`). In an already open window the equivalent is `Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass` (affects only that window and ends with it).
4. If it still fails and `Get-ExecutionPolicy -List` shows a value for `MachinePolicy` or `UserPolicy`, Group Policy manages the machine and the switch is ignored: ask the machine's administrator; do not look for a workaround.
5. NEVER: `Set-ExecutionPolicy -Scope LocalMachine` or `-Scope CurrentUser`, `Unrestricted`, registry edits under `Policies\Microsoft\Windows\PowerShell`, turning off SmartScreen or Defender, or running the setup as Administrator to avoid the error (that makes the API run elevated, F-411).

**Why the per-process bypass is acceptable:** it is scoped to one process and its children and ends with the window; it changes no persistent configuration; execution policy is a guard against accidental execution, not a security boundary (Microsoft's own description), so the real control before running unsigned scripts is the hash comparison against a value from a second channel, which the launcher enforces. The requirement that a security feature stays on (policy, SmartScreen, Defender) is a guardrail of this plan, not an owner option.

**Why signing is the long-term fix and what it costs the owner:** Authenticode-signed scripts and installers let `AllSigned`/`RemoteSigned` machines run them once the publisher is trusted, show a publisher name instead of "Unknown publisher" in SmartScreen (reputation still accumulates over time, signed or not; do not promise "no warning"), and are the only workable path on managed machines where Group Policy, AppLocker or WDAC forbids unsigned scripts and the per-process bypass cannot work. The product installer decided in Phase 4.5 should not depend on PowerShell scripts for end users at all. Costs and obligations for the owner (OWNER-WIN-3): a recurring certificate or managed-signing fee (indicative, re-check), legal-entity identity validation, private-key custody (hardware token or cloud HSM; align with the publisher key custody already decided in 4.4-Q1 / D-231; never in the repository), a signing step in the build pipeline (the package workflow is a protected-change item; sign BEFORE computing `SHA256SUMS.txt`, with trusted timestamping so signatures outlive the certificate), a revocation/rotation procedure, and renewal reminders. Recommendation: no purchase for the internal preview; decide inside Phase 4.5.

---

# D. Actionable error-message catalogue (draft)

Rule for the implementation: every message the launcher or the scripts print on a refusal has an ID `HP-nnn`, states WHAT happened, WHY in one clause, and the EXACT next command; no message prints secrets, connection strings or tool output (existing rule). The ID list below is the single source for the README/guide; `test-launcher.ps1` asserts that every ID used in the scripts appears here and in `docs/WINDOWS-TEST-GUIDE.md` and vice versa. Wording is a draft for the English guide; Arabic is not required for internal tooling text (the guide is English today).

| ID | Where | Message (draft) | Cause | Next step |
|---|---|---|---|---|
| HP-001 | cmd/PowerShell | `running scripts is disabled on this system` (PowerShell text: "File ... cannot be loaded because running scripts is disabled on this system") | policy Restricted | start with `hasm-preview.cmd`, or `powershell.exe -NoProfile -ExecutionPolicy Bypass -File <script>`; do not change the machine policy |
| HP-002 | cmd | `Group Policy controls the execution policy on this PC; the per-process switch is ignored` | `Get-ExecutionPolicy -List` shows MachinePolicy/UserPolicy | send the printed list to the administrator; stop here |
| HP-003 | PowerShell | `The file ... is not digitally signed` / blocked download mark | unsigned script with Mark-of-the-Web under AllSigned/RemoteSigned | `Get-ChildItem -LiteralPath <package folder> -Recurse -File | Unblock-File` after the hash check, then use the per-process bypass |
| HP-004 | SmartScreen / Smart App Control block of an extracted executable whose hash matched | "Windows protected your PC" | unsigned executable | internal build only: More info, Run anyway, on the test machine; if Smart App Control forbids it, report, do not turn it off silently |
| HP-010 | check | `openssl.exe not found` | Git for Windows puts only `Git\cmd` on PATH | `-OpenSslPath "C:\Program Files\Git\usr\bin\openssl.exe"` or install OpenSSL; needs 1.1.1 or newer |
| HP-011 | check | `psql.exe not found` | PostgreSQL `bin` not on PATH | `$env:Path += ';C:\Program Files\PostgreSQL\<n>\bin'` for this window, or `-PgBinDir` |
| HP-012 | check | `pg_dump <x> is older than the server <y>` | client tools older than server | install matching client tools; dumps are refused otherwise |
| HP-013 | check | `PostgreSQL server version <n> is below 16` | unsupported server | report, do not bypass (existing rule) |
| HP-014 | check | `WebView2 runtime not found` | needed by the desktop app | install the Evergreen WebView2 runtime from Microsoft (Windows 10); present on Windows 11 |
| HP-015 | check | `Visual C++ runtime not detected (warning)` | UNVERIFIED need | install the x64 redistributable only if the app fails to start with a missing vcruntime140.dll message |
| HP-020 | check/start | `PostgreSQL is not reachable on <host>:<port>` | server stopped or wrong port | start PostgreSQL (service: `Start-Service <name>` in an Administrator PowerShell; pg_ctl: the printed command), then retry |
| HP-021 | check | `login failed for PostgreSQL account '<name>' (the CREATEDB account / the CREATEROLE account)` | wrong password or missing role | re-run and re-type that account's password; nothing was created |
| HP-022 | check | `account '<name>' lacks CREATEDB / CREATEROLE or is a superuser` | wrong role attributes | use the two non-superuser accounts of the owner document |
| HP-023 | start | `no hasm-env.json in <WorkDir>` | pre-launcher install or wrong WorkDir | `hasm-preview adopt ...` with the original options, or pass the right `-WorkDir` |
| HP-024 | check | `port 7241 is in use by process <name> (PID n)` | another program or a stale API | stop that program, or `hasm-preview stop` if it is HASM; or choose another `-ApiUrl` port (needs a matching desktop build) |
| HP-025 | check | `free disk space on <drive> is <n> GB (need 2 GB, 10 GB recommended)` | low disk | free space or choose another `-WorkDir` / `-BackupRoot` |
| HP-026 | check | `WorkDir <path> is not on NTFS / contains % / is in OneDrive` | path rule | choose a local NTFS folder such as the default |
| HP-030 | setup/start | `this window is elevated (Administrator)` | F-411 rule | close it, open a NORMAL PowerShell as the Windows user who uses the app |
| HP-031 | setup | `elevated by a different account (<a> vs the signed-in user <b>)` | UAC asked for another admin account | use an account that is itself an administrator, or run setup as the normal user |
| HP-032 | upgrade | `the elevated window runs as a different Windows account than this one; nothing was changed` | as above for upgrade | sign in as an administrator account, then retry |
| HP-033 | upgrade | `exit 5 is NOT a failure when the state lists api-start-deferred` | elevated upgrade by design | the launcher runs the start step; manual: second normal window, run the printed `-StartApi` line |
| HP-034 | upgrade | `upgrade verification failed (exit 5 without api-start-deferred)` | real failure | do not start the old API; `hasm-preview rollback -BackupDir <dir> -RestoreDatabases` |
| HP-035 | upgrade | `failed after modification started (exit 4)` | partial upgrade | rollback command printed; keep backup and `_failed_<date>` databases |
| HP-040 | start/status | `the test certificate expired on <date>` | 7-day validity | `hasm-preview renew-cert` (data is not touched) |
| HP-041 | start | `the stored runtime credential cannot be decrypted` | different Windows user/profile | run as the user who did the setup, or `hasm-preview repair-credential` |
| HP-042 | renew-cert | `renewal failed; the previous certificate was restored` | step failure | read the printed reason, retry; data untouched |
| HP-043 | start/health | `curl error 60: the certificate is not trusted` | test CA not trusted by this process/user | health check uses `--cacert`; for the desktop app import the CA into the CURRENT user store (`-TrustCa` or the printed Import-Certificate line) |
| HP-044 | start/health | `no healthy answer within 90 s; last error: <class>` | API failed or DB down | `status -Logs`; check PostgreSQL first (readiness 503 `database_unavailable`) |
| HP-050 | any | `SHA256SUMS.txt mismatch: <file>` | corrupt or modified download | do not run anything; download again; compare with the hash from the second channel |
| HP-051 | check | `SHA256SUMS.txt hash <value>; compare it with the build page` | authenticity step | owner confirms, otherwise stop |
| HP-060 | setup | `setup was interrupted at step <n>` | resume point | `hasm-preview setup` resumes; or `cleanup` |
| HP-061 | setup | `step <n> is not safe to repeat; cleanup required` | non-idempotent step started | `hasm-preview cleanup`, then setup again |
| HP-062 | setup | `a PostgreSQL role named <r> already exists and was not created by this setup` | name collision | choose another `-RuntimeRole` or remove it yourself; the launcher will not alter it |
| HP-070 | cleanup | `refused: <name> is not recorded by this setup` / port 5432 | safety rule | none; manual SQL only with your own judgement |
| HP-071 | any | `-ServiceAccount is not supported in this preview` | F-200 option 1 | run without it; service hosting is a Phase 4.5 item |

---

# E. Testing plan (Pester-free)

## E.1 Style and constraints

- Follow `scripts/windows-preview/test-validators.ps1`, `test-setup-helpers.ps1`, `test-upgrade-helpers.ps1`: dot-source the helper file, small `Expect name actual expected` function, collect failures, `throw` at the end so the exit code is non-zero, print `[PASS]` line. No Pester module. Run with PowerShell 7 and with `powershell.exe` 5.1; new code must avoid PowerShell 7-only syntax (ternary `?:`, `??`, `&&`/`||` pipeline chains, `ConvertFrom-Json -AsHashtable`, `-Depth` on `ConvertFrom-Json`), enforced by a static self-check inside the test.
- Decision logic is written as pure functions with injected providers (a scriptblock returns the fact, tests pass fixtures), so most tests run on Linux `pwsh` without Windows. Windows-only behaviour (registry, DPAPI, icacls, CurrentUser\Root, Zone.Identifier streams, UAC) is tested only in hosted Windows jobs or by the owner.
- No test is weakened, deleted or skipped; expected counts only rise. Existing suites (`test-validators.ps1`, `test-setup-helpers.ps1`, `test-upgrade-helpers.ps1`) keep running unchanged.
- CI reality (verified): the three Windows workflows are `workflow_dispatch` only and are not required checks; nothing runs these tests on pull requests. Workflow files are treated as protected for this plan (lead brief), so every addition below that needs one is part of OWNER-WIN-CI. Until granted, the developer runs the suites locally with `pwsh` and records the output in the PR, and the package job (`windows-test-package.yml`, manual) is the only place they run automatically. Do not claim a pass that was not executed.

## E.2 `scripts/windows-preview/test-launcher.ps1` (new, runs wherever `pwsh` exists)

1. Prerequisite decisions with fixtures: each P-check returns PASS/WARN/FAIL per the table in B.2 for found/missing/old-version/foreign-port/low-disk/non-NTFS inputs; verdict exit code 0 vs 2; message IDs present.
2. Tool-version parsers: `psql (PostgreSQL) 16.4`, `psql (PostgreSQL) 18.6 ...`, `OpenSSL 3.2.1 30 Jan 2024`, `OpenSSL 1.1.1w`, `LibreSSL 3.8.2` (refused or warned per the final rule), garbage output.
3. `hasm-env.json`: round trip; unknown key refused; oversize refused; schema version mismatch refused; each field rejected with an invalid value from the existing validators; denylist guard rejects password-like keys and values (positive and negative, including `runtimeRole` allowed); explicit parameter conflicting with the file refused; legacy install without file gives HP-023.
4. Atomic write: temp file then move; interrupted write leaves the old file intact (simulate by throwing in the middle with an injected writer).
5. Step engine: sequence with fake steps; skip of `done`; `started` + idempotent class re-runs; `started` + non-idempotent class stops with HP-061; resume with conflicting parameters refused; no secret ever appears in the serialized state (scan output for fixture secret strings).
6. PID safety: injected process table; stale PID with different start time is not treated as ours; already-running detection leaves `runtime.json` untouched.
7. Certificate expiry classification: expired / expires in under 24 h / valid, using fixture dates and a fixture certificate generated at test time when `openssl` is available (else the test reports SKIPPED explicitly, never PASS).
8. Exit-code meaning: `Get-UpgradeExitMeaning` for 0-7 with state with and without `api-start-deferred` (exit 5 is deferred only with the step).
9. Command-line construction for the elevated stage: every argument validated, no secret parameter exists, `psqlPath`/`opensslPath` outside `%ProgramFiles%` ignored in elevated mode.
10. Static guardrail scan over `scripts/windows-preview/*.ps1`, `*.cmd`, `README-FIRST.txt` and the shipped guide: no `Set-ExecutionPolicy` unless `-Scope Process`; no `Unrestricted`, `-Scope LocalMachine`, `-Scope CurrentUser` policy change; no `reg add`/registry write under `Policies`; no `Add-MpPreference`/`Set-MpPreference` (Defender); no `-Verb RunAs` outside the single upgrade/rollback function; no `Invoke-Expression`; no use of `curl -k`/`--insecure`, `SkipCertificateCheck`, `ServerCertificateValidationCallback`; no `Write-Host` of variables named `*pw*`/`*secret*`; API start path contains no `RunAs`.
11. Documentation consistency: guide and Appendix B text contain the exact `-ExecutionPolicy Bypass -File` and `Unblock-File` commands; section 11 item 4 mentions `api-start-deferred`; step "after a reboot" exists; every `HP-nnn` in code is in the catalogue and in the guide and vice versa; README-FIRST.txt has at most 20 lines.
12. Existing-suite additions: `test-setup-helpers.ps1` gains the elevation-guard, service-account refusal and tool-resolution cases (F-411, F-412, F-200).

## E.3 Hosted Windows jobs (need OWNER-WIN-CI; manual dispatch like today)

- Smoke (`windows-test-smoke.yml`): copy the package, add `Zone.Identifier` to every file (`Set-Content -Path $f -Stream Zone.Identifier -Value "[ZoneTransfer]`nZoneId=3"`), set a Restricted process-level machine-equivalent test via `-ExecutionPolicy Restricted` where the runner allows, run `hasm-preview.cmd check` and `setup`, assert success, `Get-ExecutionPolicy -List` identical before/after, API token not elevated (run with the new `-AllowElevatedApi` default-refusal negative test first), tamper negative test (modify one script byte, expect exit 20).
- Setup resilience: `-OpenSslPath` nonexistent leaves no role; wrong password leaves no objects; setup, `cleanup`, setup on the same cluster; kill after `CREATE ROLE` then resume.
- Lifecycle: kill API, `start -WorkDir` only; double start; stop PostgreSQL then `start` shows HP-020; `renew-cert` then health over the new CA, same journal readable, old CA refused.
- Rehearsal (`windows-upgrade-rehearsal.yml`): variant without `-AllowElevatedApi` expects exit 5 and `api-start-deferred`, then the unelevated `-StartApi` (via a de-elevated child, for example `runas /trustlevel:0x20000` or a limited scheduled task; UNVERIFIED on hosted runners, keep NOT VERIFIED if not reliable).
- `-ServiceAccount` is refused (HP-071); no test creates local users (Option 2 only).

## E.4 Owner / clean-VM acceptance (kept NOT VERIFIED until recorded)

Fresh Windows 11 VM snapshot; browser download, Explorer extract, README-FIRST commands exactly as written; stock policy before and after; SmartScreen behaviour for the three executables; WebView2 and VC++ runtime presence; Git for Windows openssl location; reboot, then `start`; day-8 `renew-cert`; interrupted setup then resume and cleanup; upgrade with UAC (and a standard-user-plus-admin-credentials case); report results in the acceptance checklist (section 10 of the owner document).

## E.5 Review and gates for each package

Independent full-diff review with the diff against `origin/main` recorded in `docs/review-records/`; reviewer reruns `test-launcher.ps1`, `test-setup-helpers.ps1`, `test-upgrade-helpers.ps1`, `test-validators.ps1` with `pwsh`; security review (Opus-class per `CLAUDE.md` agent policy) for PKG-WIN-02, 04, 05 (elevation, DROP, trust store). Docs-only PR (PKG-WIN-01): the always-on verification jobs are the required checks; no `Windows` workflow runs.

---

# F. Security guardrails (apply to every package; each is testable)

1. No machine-wide or user-wide execution-policy change anywhere; only `-ExecutionPolicy Bypass` on a single process or `Set-ExecutionPolicy -Scope Process`.
2. No weakening of TLS: the API keeps serving a certificate chained to the name-constrained test CA; `curl --cacert` validation stays; `--ssl-no-revoke` stays the only relaxation (revocation lookup, existing); no `-k`. The CA key stays deleted; the trust import stays current-user with the Windows confirmation.
3. Authentication, TOTP/MFA, RBAC and licensing untouched; the first administrator's password is chosen by the tester and never generated, stored or printed; no new bootstrap path.
4. Database security untouched: runtime role stays `NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS`; the API never receives administrative variables (`Test-ForbiddenApiEnvName`); port 5432 refused without the existing override; `-ConfirmDisposable` required for every destructive or setup verb; no `sslmode` weakening except the existing loopback-only `-PgLoopbackNoTls`.
5. No secret in any file the launcher writes (B.3 denylist); runtime password only DPAPI-protected for the current user; logs masked as today; `HASM_SETUP_*` variables cleared as today.
6. The API is never started elevated (setup, start, upgrade, restart), unless the explicit `-AllowElevatedApi` CI switch is passed; no verb elevates the API; the only elevation in the launcher is the single upgrade/rollback child.
7. Hash verification precedes execution; unblock only touches files that matched; a mismatch stops with exit 20.
8. Cleanup and renew act only on objects recorded as created by this installation, show them first, and require typed confirmation for destructive steps.
9. No new persistence (scheduled task, service, Run key) without OWNER-WIN-1; if approved it is per-user, unelevated, removable by `cleanup`.
10. Nothing in this plan changes accounting, posting or any business rule; no migration; no change to `main`'s protected files.

---

# Appendix A. Draft `README-FIRST.txt` (package root, plain text, at most 20 lines)

```
HASM PREVIEW - READ THIS FIRST (internal, UNSIGNED test build; not for real data)
1. Right-click the downloaded .zip > Properties > tick "Unblock" > OK. Then extract it (for example to C:\HasmTest\artifact).
   If you already extracted it: after step 3 run  Get-ChildItem -LiteralPath C:\HasmTest -Recurse -File | Unblock-File
2. Open a NORMAL window (do NOT "Run as administrator") and double-click  hasm-preview.cmd  in this folder,
   or run:  powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\hasm-preview.ps1 check
   The bypass applies to that one window only. Never change the PowerShell execution policy for the whole PC.
3. "check" verifies every file against SHA256SUMS.txt and prints one hash. Compare it with the value on the build page
   (the lead sends it through a second channel). If it differs: STOP and do not run anything.
4. First time:        hasm-preview.cmd setup      (it asks for three passwords; nothing is stored in clear text)
   Next day / reboot: hasm-preview.cmd start      (start PostgreSQL first if it does not start by itself)
   Certificate over:  hasm-preview.cmd renew-cert (after 7 days; your data is not touched)
   Something broke:   hasm-preview.cmd status     then   hasm-preview.cmd cleanup   to undo a half-finished setup
   Newer build:       hasm-preview.cmd upgrade    (Windows asks once for administrator approval; "exit 5" is NORMAL here)
5. Windows says "scripts are disabled" or "Group Policy": see WINDOWS-TEST-GUIDE.md, section "If a script will not start".
   If your PC is managed by an administrator and refuses, ask them; do not look for a workaround.
6. Report problems with the message ID (HP-nnn) and exit code only; never send passwords, keys or authenticator codes.
```

# Appendix B. Draft quick-start correction (for `docs/WINDOWS-PREVIEW-2026-12-05.md`, Run 16 page and the package guide)

Delivered in two stages. Stage 1 is PKG-WIN-01 and needs no new script; stage 2 replaces the commands when PKG-WIN-05 exists. Proposed text, plain language:

**B.1 Stage 1 (works with the current scripts)**

> **Before step 2 (new): remove the download mark and learn the safe way to run scripts.**
> 1. Right-click the downloaded zip, choose Properties, tick Unblock, press OK, then extract it. (Or, in a normal PowerShell: `Unblock-File -LiteralPath "$env:USERPROFILE\Downloads\<zip name>.zip"`.) If you extracted first: after the hash check run `Get-ChildItem -LiteralPath C:\HasmTest -Recurse -File | Unblock-File`.
> 2. Every script is started like this, in a NORMAL PowerShell window (not "Run as administrator" unless a step says so), replacing `<script>` and its parameters:
>    `powershell.exe -NoProfile -ExecutionPolicy Bypass -File <script> <parameters>`
>    The bypass applies to that one command only and nothing on your PC is changed. Never use `Set-ExecutionPolicy` for the machine or your account, never choose `Unrestricted`. If a Group Policy manages your PC (`Get-ExecutionPolicy -List` shows a value for MachinePolicy or UserPolicy) the switch is ignored: ask your administrator.
> 3. If you see "running scripts is disabled" or "is not digitally signed", you did not use the line above or skipped the unblock step.
>
> **Step 3 (prerequisites), correction:** administrator rights are needed only for `-Upgrade`/`-Rollback` and, if the installer asks, for the desktop installer. `openssl.exe` is usually NOT on the PATH after installing Git for Windows; pass `-OpenSslPath "C:\Program Files\Git\usr\bin\openssl.exe"` (or add that folder to the PATH of the window).
>
> **Step 4b, replacement:** open a NORMAL PowerShell (not as administrator), signed in as the Windows user who will use the app, and run `powershell.exe -NoProfile -ExecutionPolicy Bypass -File C:\HasmTest\artifact\scripts\setup-test-environment.ps1 -PackageRoot C:\HasmTest\package -PgPort 5433 -PgAdminUser <createdb account> -PgRoleAdminUser <createrole account> -ConfirmDisposable -PgLoopbackNoTls -TrustCa`. (The setup must not run as Administrator: the API would then run with an Administrator token, and the certificate and credentials would belong to the wrong account.)
>
> **New step 4c, next day or after a reboot:** the API stops when you sign out or restart. Start PostgreSQL first (a PostgreSQL Windows service usually starts by itself; a server started with `pg_ctl` does not), then run the same `setup-test-environment.ps1` command with `-StartBackendOnly` and exactly the same `-PgPort`, `-PgAdminUser`, `-PgRoleAdminUser`, `-ApiUrl`, `-WorkDir` and `-PgLoopbackNoTls` options as the first time (write them down). If you forget `-PgLoopbackNoTls` the start fails after 90 seconds. The certificate is valid for 7 days; after that the stage-1 scripts cannot renew it (use PKG-WIN-03; until then rebuilding the test machine from the VM snapshot is the only documented way). Do NOT rerun the full setup on the same databases.
>
> **Step 7 (upgrade), replacement:** use TWO windows. Window A: PowerShell "Run as administrator": `powershell.exe -NoProfile -ExecutionPolicy Bypass -File C:\HasmTest\artifact\scripts\upgrade-hasm.ps1 -PackageRoot C:\HasmTest\artifact -InstallDir C:\HasmTest\package -WorkDir "$env:LOCALAPPDATA\HasmTest" -PgBinDir <PostgreSQL bin> -PgAdminUser <createdb account> -PgRoleAdminUser <createrole account> -CaCertPath "$env:LOCALAPPDATA\HasmTest\tls\ca.pem" -ExpectedSystemMax <from the build page> -ExpectedCompanyMax <from the build page> -Preflight`, then the same with `-Upgrade` instead of `-Preflight`. A successful upgrade from this window ENDS WITH EXIT CODE 5. That is normal: files and databases are upgraded and only the API start is waiting. Window B: a NORMAL PowerShell of the same Windows user: run the `-StartApi` command that window A printed (it asks for the PostgreSQL administrator password again) and wait for "post-upgrade verification passed".
>
> **Section 11 item 4, replacement:** Failure after modification: exit 4 is a failure. Exit 5 is a failure ONLY if the file `<BackupDir>\upgrade-state.json` does NOT contain `api-start-deferred` (check: `Select-String -Path <BackupDir>\upgrade-state.json -Pattern api-start-deferred`). If it does, do the Window B step above. For a real failure do not start the old API; use `-Rollback -BackupDir <folder> -RestoreDatabases` as before.
>
> **Section 11 item 1, replacement (after PKG-WIN-04):** if the setup stops, do not delete anything by hand. Run it again to resume, or run the cleanup (`hasm-preview cleanup`) and then setup again. Until PKG-WIN-04 exists the previous text applies (VM snapshot).
>
> **NOT VERIFIED list, add:** execution policy, Mark-of-the-Web and SmartScreen behaviour of the extracted scripts and executables on a clean Windows 11 machine; the two-window upgrade as a whole.

**B.2 Stage 2 (after PKG-WIN-05)**

> Replace every `powershell.exe -NoProfile -ExecutionPolicy Bypass -File ...setup-test-environment.ps1 ...` line by `hasm-preview.cmd setup`, the `-StartBackendOnly` command by `hasm-preview.cmd start`, step 7 by `hasm-preview.cmd upgrade` (one window; Windows asks once for administrator approval), and add `check`, `status`, `renew-cert` and `cleanup` as in `README-FIRST.txt`. Keep the stage 1 text as the documented fallback ("if the launcher cannot start").
