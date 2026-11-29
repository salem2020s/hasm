# HASM Windows internal test guide

**INTERNAL MANUAL-TEST PACKAGE. NOT A RELEASE, NOT PHASE 4.5, NOT FOR PRODUCTION. UNSIGNED.** Nothing in this guide has been executed on a real Windows machine: **every step below is NOT VERIFIED on a Windows VM** until a tester records a result in section 7. Background and the formal WIN-001..008 procedure: `docs/WINDOWS-PREVIEW.md`, `docs/WINDOWS-STANDALONE-PREVIEW.md`.

## 1. What you need

* A Windows 11 VM (take a snapshot first) and a **disposable** PostgreSQL 16 server on it (or reachable from it): no real data, preferably port 5433 (the setup script refuses 5432 unless forced). Two accounts on it: one with CREATEDB, one with CREATEROLE (one superuser-like test account may serve as both).
* `psql.exe` (PostgreSQL client tools) and `openssl.exe` (Git for Windows ships one) on `PATH`, or pass `-PsqlPath` / `-OpenSslPath`.
* The three artifacts built from the **same commit** (section 6): the backend package (`backend\Hasm.Api.exe`, `admin\Hasm.Admin.exe`, `manifest.sha256`), the desktop installer (`..._x64-setup.exe`, `.sha256`, `manifest.json`). Until the combined workflow exists, build them separately: `scripts/windows-preview/publish-backend.sh` and the "Desktop preview package" workflow, and compare `commit` in `manifest.json` with the commit you built the backend from.

## 2. Verify the files

```powershell
Get-FileHash -Algorithm SHA256 .\HASM-Preview_..._x64-setup.exe   # compare with the .sha256 file
Get-Content .\package\manifest.sha256 | Select-Object -First 3      # entries: <sha256>  <path>; recheck a few files with Get-FileHash
```
Do not run anything whose hash differs.

## 3. Prepare the backend (one script)

```powershell
cd <repo>\scripts\windows-preview
.\setup-test-environment.ps1 -PackageRoot C:\HasmTest\package -PgPort 5433 `
   -PgAdminUser <createdb_account> -PgRoleAdminUser <createrole_account> `
   -ConfirmDisposable -PgLoopbackNoTls -TrustCa
```
* Prompts (input hidden): the two PostgreSQL passwords and the first administrator's password (14+ characters, chosen by you; never generated, printed or stored). The script runs `Hasm.Admin` in the documented order (audit-keygen, encryption-keygen, init-system-db, grant-system-runtime, bootstrap-admin, register-company, provision-company, grant-company-runtime, grant-company-admin), creates a least-privilege runtime login with a random password (kept only DPAPI-protected in `%LOCALAPPDATA%\HasmTest\secrets`), creates a 7-day test CA and `localhost` certificate, starts `Hasm.Api` over HTTPS on `https://localhost:7241` and checks `GET /api/v1/health` against the test CA.
* `-PgLoopbackNoTls` is only for a loopback PostgreSQL without TLS (the API/tool otherwise refuse). `-TrustCa` imports only the test CA into the current user's store (Windows asks to confirm). Remove it afterwards: `Get-ChildItem Cert:\CurrentUser\Root | Where-Object Subject -eq 'CN=HASM test CA' | Remove-Item`.
* The script refuses to run without `-ConfirmDisposable`, refuses port 5432 without `-AllowPort5432`, never gives the API an administrative variable, never disables TLS, authentication or MFA. Failures report only the failing step and exit code (tool output is suppressed because it can contain connection details; rerun the single command by hand to see it).
* Restart later (the API stops when its console window or the VM closes): `.\setup-test-environment.ps1 -PackageRoot ... -ConfirmDisposable -StartBackendOnly [same -Pg*/-ApiUrl options]`. The certificate lives 7 days; after that rerun the full setup in a new `-WorkDir`.
* The API allows the desktop origin `http://tauri.localhost` (CORS). Browser testing against this API additionally needs `Cors__AllowedOrigins__1` set by hand; a different API address needs a desktop build with that address (`api_base_url` input, `docs/WINDOWS-PREVIEW.md` section 1: there is no first-run address dialog).
* Helper unit tests (no Windows needed, PowerShell 7 or 5.1): `pwsh -NoProfile -File scripts/windows-preview/test-setup-helpers.ps1`.

## 4. Install and sign in

1. Run the installer (SmartScreen will warn because it is unsigned: "More info > Run anyway", on the test VM only; do not disable any OS protection).
2. Start **HASM Preview**. The login screen appears; the app talks to `https://localhost:7241` with a valid certificate (no warning). The desktop session lives in memory only: every start asks for the password again.
3. Sign in as the administrator and complete authenticator (TOTP) enrolment with a test authenticator app; sign in again with the code.
4. Select the company created by the script (the administrator is granted company administration only).
5. Uninstall via Apps when done; databases and the `%LOCALAPPDATA%\HasmTest` directory are intentionally left untouched (delete them by hand on the disposable VM).

## 5. Business functions available for manual testing

Derived from merged phases (`docs/ROADMAP.md`, `docs/INTEGRATION-STATUS.md`), the menu of `src/frontend/apps/web/src/App.tsx` and the full-stack E2E scenarios (`docs/E2E-FULLSTACK.md`). Menu entries appear only when the signed-in user holds the permission; the Company Administrator created by the script does not hold every code (see limitations). Same screens on Web and Desktop.

| Area | Screens / functions (menu) | Evidence |
|---|---|---|
| Sign-in and security | Password + TOTP sign-in, logout (server-side revocation), company selection, Arabic RTL / English LTR | E2E-001..003 |
| Company setup | Details/profile and settings, currencies, exchange rates, branches, warehouses, fiscal years and periods, document numbering, history | Phases 3.1A-3.1D |
| Accounting setup | Chart of accounts (create group/account, business-type templates), cost centers and policies, approval policies, fiscal closing | 3.2A-3.2C; E2E-004 |
| Imports | Import framework with chart-of-accounts Excel/CSV import: upload, map, dry run, submit; independent approver | 3.2D; E2E-005 |
| Ledger and reports | Journal entries (control view), general-ledger reports, report center, financial statements and statement mapping, Excel/PDF export | 3.2B, 3.3 |
| Inventory master data | Items, item groups, units, inventory-master-data import, inventory accounting configuration | 3.4, 3.7A |
| Stock | Stock documents (to approval), stock balances and item ledger, stocktakes, adjustments, negative-stock exception | 3.5, 3.8A, 3.8B |
| Parties and tax/pricing setup | Party registry and central approval of changes, party roles, taxes, pricing configuration | 3.9A, 3.10, 3.11 |
| Attachments | Attachment retention policy screen | 3.12 |
| Cash (fail-closed) | Cash accounts, cash vouchers and transfers screens exist but are permission-gated | 3.14 slices; E2E-006 |
| Commercial documents | Screen exists; no document type is registered in production, so no commercial draft can be created | E2E-006 |

## 6. Known limitations (read before reporting a defect)

* Unsigned; Windows SmartScreen warning is expected. No auto-update, no installer for the backend, no Windows service, no first-run wizard, no backend-address dialog (all Phase 4.x, not delivered).
* The backend is a self-contained win-x64 publish started by hand; PostgreSQL is not bundled; secrets are environment variables of the started process (test only).
* For the script-created Company Administrator: cash vouchers/transfers and stock endpoints answer 403 (fail-closed by design, E2E-006); the Commercial Approver role cannot be granted with the supported offline tool; commercial documents, financial posting of cash documents, revaluation, replay execution and landed-cost capitalization are inert or disabled. These are not defects.
* Not available at all: Purchasing, Sales, Receivables/Payables, FX differences, Cheques, Bank reconciliation, Licensing/Trial, Backup/Restore UI, Signed updates (planned phases per `docs/ROADMAP.md`).
* The tests covered by CI are Linux/Chromium and a hosted `windows-latest` install/uninstall smoke test; **a real Windows 11 VM run, DPI/RTL rendering on Windows, WebView2 behavior and the setup script itself are NOT VERIFIED.**
* Mobile web (slice 2) is browser-only and not part of this package.

## 7. Result log (fill in on the VM)

| ID | Check | Result / date / tester |
|---|---|---|
| T-1 | Hashes verified (section 2) | NOT VERIFIED |
| T-2 | `setup-test-environment.ps1` completes, health = healthy | NOT VERIFIED |
| T-3 | Install, launch, login screen without certificate warning | NOT VERIFIED |
| T-4 | Password + TOTP enrolment and sign-in | NOT VERIFIED |
| T-5 | Create a chart-of-accounts group, restart API and app, sign in, record is still there | NOT VERIFIED |
| T-6 | Chart-of-accounts import to the submitted state | NOT VERIFIED |
| T-7 | Uninstall leaves databases and `HasmTest` directory untouched | NOT VERIFIED |
