# HASM Windows internal test preview 17 (comprehensive accounting and inventory preview)

**UNSIGNED INTERNAL TEST BUILD. Not a release, not production-ready, not Phase 4.5, never "1.0". Use only on a disposable machine or VM with a disposable PostgreSQL server and invented data. Native Windows acceptance has NOT been performed: it is your test session (`WINDOWS-PREVIEW-17-ACCEPTANCE.md`).**

## 1. Build identity

| Item | Value |
|---|---|
| Source commit (frozen, every component) | `a890a1224212efed6473b8aa0dd9690e2730c99d`, the tip of `feature/batch-1-2-cloud` (the consolidated integration branch; not `main`, not preview 16) |
| Internal preview version | `0.0.0-internal.17` |
| Build date | 2026-12-18 (UTC) |
| Where built | Locally, on the owner's Windows 11 machine: .NET SDK 10.0.405, Node 26.15.0, Rust stable MSVC, VS 2022 Build Tools. No hosted CI run, no workflow change. The steps are those of `.github/workflows/windows-test-package.yml` run by hand: `publish-backend.sh`, the validator and helper tests, `prepare-build.ps1 -RunNumber 17`, `npm ci`, `tauri build --bundles nsis`, `collect-package.ps1`, `smoke-test.ps1`, then the assemble steps |
| Installer | `desktop\HASM-Preview-UNSIGNED-INTERNAL-TEST-BUILD_0.0.0-internal.17_a890a12_x64-setup.exe`, sha256 `3c3a42b88c473cf800104577f8fd53273598b0abde2c52c024fe3fc0110980e6`, Authenticode **NotSigned** (SmartScreen will warn) |
| Backend | `backend\HASM-Backend-win-x64.zip` (sha256 `157e27b9f9f5700ea0435843b00015ffba78b642697ca3c6e7121f12b8dc952d`): self-contained win-x64 `backend\Hasm.Api.exe` and `admin\Hasm.Admin.exe`, 569 files verified against `manifest.sha256`. Contains no secrets, keys, certificates or development settings (guards in `publish-backend.sh`) |
| Migrations | Embedded in the backend and applied by `Hasm.Admin` through the setup script: company up to `0082`, system up to `0048`. Only merged, authorized migrations are included. Nothing awaiting D-214 is included (for example TAIL 0083-0085 and system 0049 are NOT in the build) |
| Toolchain differences from the hosted workflow | Rust: local stable instead of the workflow pin 1.90.0. Node 26 instead of 24. Recorded here; the behaviour is expected to be the same, but that is NOT VERIFIED |
| Package checksums | `SHA256SUMS.txt` (every file); `package-manifest.json` |

## 2. What this preview contains

It contains everything integrated, reviewed and executable at the frozen commit, including the work recovered during the repository consolidation. The complete classification is in **`WINDOWS-PREVIEW-17-CAPABILITIES.md`**.
- **Operational (class A):** company setup, fiscal years and periods, chart of accounts and cost centres, journals with approvals, general ledger, trial balance and financial statements, exchange rates and foreign-currency journals, items, groups, units, stock documents with FIFO and moving-average costing, stocktakes, negative-stock exceptions, parties, taxes and pricing setup, imports, attachments, Arabic and English.
- **Built but not usable by any real user (class D, gates intentionally closed):** sales and purchasing documents, receivables and payables, cash vouchers and transfers, cheques, bank reconciliation, printing templates, recurring runs, report designer, lot/serial/expiry reports, FX revaluation, data migration, licensing. The capability file names the exact gate for each. **No gate, role or licence was changed to make these reachable.**

## 3. Prerequisites on your Windows computer

- Windows 10/11 x64 with WebView2 (preinstalled on Windows 11).
- PowerShell 7 (`pwsh`) recommended. The setup script also runs on 5.1.
- A **disposable** PostgreSQL server (16 or newer), preferably on port **5433**. The script refuses 5432 unless forced; do not force it. It needs two NON-superuser accounts: one `LOGIN CREATEDB` (no CREATEROLE) and one `LOGIN CREATEROLE`. A superuser is refused.
- `psql.exe` and `openssl.exe` on `PATH` (Git for Windows ships `openssl.exe`), or pass `-PsqlPath` / `-OpenSslPath`.
- An authenticator app for TOTP.
- Free ports: 7241 (API).

## 4. Install, start, check, stop, uninstall

```powershell
# 1 verify the package (no output = all match)
cd <package folder>
Get-Content .\SHA256SUMS.txt | ForEach-Object { $h,$f = $_ -split '  ',2; if ((Get-FileHash -Algorithm SHA256 $f).Hash.ToLower() -ne $h) { "MISMATCH $f" } }
Get-Content .\package-manifest.json            # commit must be a890a1224212efed6473b8aa0dd9690e2730c99d

# 2 extract the backend
Expand-Archive .\backend\HASM-Backend-win-x64.zip C:\HasmTest\package     # contains backend\ and admin\

# 3 initialize databases, keys, test certificate, first administrator and two companies, then start the API
cd .\scripts
.\setup-test-environment.ps1 -PackageRoot C:\HasmTest\package -WorkDir C:\HasmTest\work -PgPort 5433 `
   -PgAdminUser <createdb_account> -PgRoleAdminUser <createrole_account> `
   -CompanyCount 2 -ConfirmDisposable -TrustCa [-PgLoopbackNoTls]
#   prompts (hidden): both PostgreSQL passwords and the administrator password (14+ chars). Nothing is stored in clear text.

# 4 health check
curl.exe --ssl-no-revoke https://localhost:7241/api/v1/health          # expected: healthy
.\setup-test-environment.ps1 -WorkDir C:\HasmTest\work -ConfirmDisposable -Status

# 5 desktop app
..\desktop\HASM-Preview-UNSIGNED-INTERNAL-TEST-BUILD_0.0.0-internal.17_a890a12_x64-setup.exe   # SmartScreen: More info > Run anyway
#   start "HASM Preview", sign in as testadmin, enrol TOTP, sign in again, pick a company

# 6 later starts / stop / certificate renewal (the test certificate lives 7 days)
.\setup-test-environment.ps1 -WorkDir C:\HasmTest\work -ConfirmDisposable -StartBackendOnly
.\setup-test-environment.ps1 -WorkDir C:\HasmTest\work -ConfirmDisposable -Stop
.\setup-test-environment.ps1 -WorkDir C:\HasmTest\work -ConfirmDisposable -RenewCertificate

# 7 uninstall
#   Settings > Apps > HASM Preview > Uninstall (databases and C:\HasmTest are intentionally kept)
#   then drop hasm_test_system, the company databases and the runtime role on the disposable server, delete C:\HasmTest,
#   and remove the test CA:  Get-ChildItem Cert:\CurrentUser\Root | Where-Object Subject -eq 'CN=HASM test CA' | Remove-Item
```

The full background (TLS, CORS origin `http://tauri.localhost`, certificate trust, rerun rules, creating a second user) is in **`WINDOWS-TEST-GUIDE.md`** in the package.

## 5. Tests already executed for this exact commit

| Check | Where | Result |
|---|---|---|
| Backend and admin publish, self-contained win-x64, guards (no secrets, keys, PDBs or dev settings) | native Windows | PASS (569 files, manifest re-verified) |
| `test-validators.ps1`, `test-setup-helpers.ps1`, `test-upgrade-helpers.ps1` | native Windows, pwsh 7 | PASS (6 accepted / 41 rejected; all setup verdicts; 318 upgrade assertions) |
| Tauri NSIS build | native Windows | PASS |
| `smoke-test.ps1` (existing installer smoke): silent install, files, registry entry, launch for 20 s without a dev server, window, WebView2 processes, page from `http://tauri.localhost`, uninstall, nothing else deleted | **native Windows (owner machine, temporary folder)** | 11 PASS. NOT VERIFIED: database untouched (the smoke touches no database) |
| Frontend typecheck and production build | WSL, integration worktree at the same commit | PASS (exit 0 each) |
| Frontend unit and interaction tests: `packages/ui`, `apps/web`, `packages/api-client` | WSL | ui 462/462; api-client 418/418; web 3411 passed / 6 failed. The 6 are the 5 known `errorCodes.test.ts` (D-310) baseline failures and 1 `ledger.test.tsx` A7-M1 case that is flaky under full-suite load (it passed 3 of 3 runs on its own) |
| Backend unit tests `Hasm.Infrastructure.Tests` (no database) | WSL | 8605 passed, 0 failed, 9 skipped |
| Licensing service tests | WSL | 25 passed, 0 failed; the 51 tests that need PostgreSQL were skipped (no database used) |
| `check-qa.js`, `check-docs.js`, `scan-secrets.js` | WSL | PASS (exit 0 each) |
| Capability reconciliation (endpoint map, registries, gates, routes, executed permission-to-preset dump) | WSL, compiled `Hasm.Infrastructure` | done; see the capability file |

## 6. Not executed: needs your Windows environment

- `setup-test-environment.ps1` against your PostgreSQL. With this build it is NOT VERIFIED on a real machine; earlier previews were only hosted-runner smoked.
- Sign-in, TOTP, company selection, and every scenario of the acceptance checklist.
- Arabic RTL and English LTR rendering on Windows, DPI and window sizes.
- Persistence across API and app restarts, and the upgrade from preview 16.
- Backup and restore (needs manual key configuration).
- PostgreSQL integration tests and the real-backend Playwright suite: these were not run in this preparation (hosted CI is deferred). The last recorded full local Playwright run was 344/344, on an earlier integration head (Q-I1).

## 7. Known limitations and open findings (read before reporting)

- **QA-2026-12-05/F-120 (open, NOT fixed):** the journal draft edit path has no automatic-source guard (acceptance J-5).
- **Q-L42, Q-L43, Q-L37:** not included (development freeze D-679; Q-L43 has an open REQUEST CHANGES).
- **vite 8.3.6:** the build tool still carries GHSA-p4f5-76q4-ffq7. The bump to 8.3.8 waits for an npm prefetch. It affects the dev server and build only, not the shipped app.
- **The window title shows "HASM - ???" in the smoke log.** This is probably the console encoding of the Arabic part of the title; check it visually (L-1).
- **Unsigned:** no auto-update, no Windows service, no first-run wizard, no backend-address dialog. The API address is the built-in `https://localhost:7241`.
- **Every class-D capability is closed by design.** If one appears to a default user, it is a defect.
