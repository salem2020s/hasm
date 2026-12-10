# HASM Windows internal test guide

**INTERNAL MANUAL-TEST PACKAGE. NOT A RELEASE, NOT PHASE 4.5, NOT FOR PRODUCTION. UNSIGNED.** Nothing in this guide has been executed on a real Windows machine: **every step below is NOT VERIFIED on a Windows VM** until a tester records a result in section 7. Background and the formal WIN-001..008 procedure: `docs/WINDOWS-PREVIEW.md`, `docs/WINDOWS-STANDALONE-PREVIEW.md`.

## 1. What you need

* A Windows 11 VM (take a snapshot first) and a **disposable** PostgreSQL 16 server on it (or reachable from it): no real data, preferably port 5433 (the setup script refuses 5432 unless forced). Two NON-superuser accounts on it: one `LOGIN CREATEDB` (no CREATEROLE) and one `LOGIN CREATEROLE`. A superuser migration account is refused by the migration guard (`docs/MIGRATION-GUARD.md`, "Migration account"; found by the first hosted smoke run).
* `psql.exe` (PostgreSQL client tools) and `openssl.exe` (Git for Windows ships one) on `PATH`, or pass `-PsqlPath` / `-OpenSslPath`.
* The test package from workflow `.github/workflows/windows-test-package.yml` (run it manually from the Actions tab on the commit under test; artifact `HASM-WindowsTestPackage-UNSIGNED-INTERNAL_<sha>`, 7 days). It contains `backend\HASM-Backend-win-x64.zip` (backend + Hasm.Admin, self-contained), `desktop\*_x64-setup.exe` (+ `.sha256`, `manifest.json`), `scripts\` (setup script and helpers), this guide, `package-manifest.json` and `SHA256SUMS.txt`, all from one commit (the workflow fails if a component disagrees). Workflow status: added in PR 280, NOT RUN on GitHub until dispatched.

## 2. Verify the files

```powershell
cd <extracted package folder>
Get-Content .\SHA256SUMS.txt | ForEach-Object { $h,$f = $_ -split '  ',2; if ((Get-FileHash -Algorithm SHA256 $f).Hash.ToLower() -ne $h) { "MISMATCH $f" } }   # no output = all match
Get-Content .\package-manifest.json    # commit must be the commit you intend to test; desktop\manifest.json must name the same commit
```
Do not run anything whose hash differs. Then extract `backend\HASM-Backend-win-x64.zip` into a folder (for example `C:\HasmTest\package`): that folder is `-PackageRoot` and must contain `backend\` and `admin\`.

## 3. Prepare the backend (one script)

```powershell
cd <extracted package folder>\scripts   # the package ships its own copy of the script and helpers
.\setup-test-environment.ps1 -PackageRoot C:\HasmTest\package -PgPort 5433 `
   -PgAdminUser <createdb_account> -PgRoleAdminUser <createrole_account> `
   -ConfirmDisposable -PgLoopbackNoTls -TrustCa
```
Without `-PgLoopbackNoTls` the script connects with `sslmode=verify-full` (optionally `-PgRootCertPath <root.pem>`); with it, TLS to PostgreSQL is disabled (loopback hosts only).
* Prompts (input hidden): the two PostgreSQL passwords and the first administrator's password (14+ characters, chosen by you; never generated, printed or stored). The script runs `Hasm.Admin` in the documented order (audit-keygen, encryption-keygen, init-system-db, grant-system-runtime, bootstrap-admin, register-company, provision-company, grant-company-runtime, grant-company-admin), creates a least-privilege runtime login with a random password (kept only DPAPI-protected in `%LOCALAPPDATA%\HasmTest\secrets`), creates a 7-day test CA and `localhost` certificate, starts `Hasm.Api` over HTTPS on `https://localhost:7241` and checks `GET /api/v1/health` against the test CA. Note: `/api/v1/health` is liveness only; `GET /api/v1/health/ready` reports `database_unavailable` (503) when PostgreSQL is not accepting connections, so check it first if sign-in fails while health is `healthy`. Service startup ordering is Phase 4.5 E2/E3 (NOT DONE).
* `-PgLoopbackNoTls` is only for a loopback PostgreSQL without TLS (the API/tool otherwise refuse). `-TrustCa` imports only the test CA (name-constrained to localhost/127.0.0.1 and the `-ApiUrl` host; its private key is deleted after signing) into the current user's store (Windows asks to confirm). Remove it afterwards: `Get-ChildItem Cert:\CurrentUser\Root | Where-Object Subject -eq 'CN=HASM test CA' | Remove-Item`.
* The script refuses to run without `-ConfirmDisposable`, refuses port 5432 without `-AllowPort5432`, never gives the API an administrative variable, never disables TLS, authentication or MFA. Failures report only the failing step and exit code (tool output is suppressed because it can contain connection details; rerun the single command by hand to see it).
* Restart later (the API runs detached with its output in `<WorkDir>\api.out.log` and `api.err.log`; its process id and start time are in `<WorkDir>\runtime.json` (and the bare id in `api.pid`); a VM restart stops it). After a successful setup `<WorkDir>\hasm-env.json` holds the non-secret options (never a password, key or credential; unknown or secret-looking entries are refused), so `.\setup-test-environment.ps1 -WorkDir <dir> -ConfirmDisposable -StartBackendOnly` is enough; an explicit option that contradicts the file is refused, `-PackageRoot` may be omitted. PostgreSQL must be running first (`-WaitForPostgres <seconds>` waits); an API that is already running is reported and left alone. `-Status` (read-only) and `-Stop` (only a process verified as `Hasm.Api` by name and start time) complete the set. An installation made by an earlier build has no `hasm-env.json`: give the original options once and it is written after a healthy start.
* Certificate: the test CA and server certificate live 7 days (printed at the end of every start). The start refuses an expired certificate with the date; `-RenewCertificate -ConfirmDisposable` creates a new pair (same name constraints), verifies it, swaps it in (the old files are restored if the restart fails), restarts the API and, when the CA is trusted (`-TrustCa`), removes the previous CA by its recorded thumbprint and imports the new one. Databases, keys and credentials are never touched. Not run on Windows yet (NOT VERIFIED).
* CORS: the script sets exactly one allowed origin, `Cors__AllowedOrigins__0=http://tauri.localhost` (section 3a). Browser testing against this API additionally needs `Cors__AllowedOrigins__1` set by hand (an exact origin, never `*`); a different API address needs a desktop build with that address (`api_base_url` input, `docs/WINDOWS-PREVIEW.md` section 1: there is no first-run address dialog).
* Rerun: the full setup cannot be repeated on the same databases; drop `hasm_test_system`, the company databases and the runtime role on the disposable server and delete `%LOCALAPPDATA%\HasmTest` first. The script clears the `HASM_SETUP_*` variables from its process at the end.
* Helper unit tests (no Windows needed, PowerShell 7 or 5.1): `pwsh -NoProfile -File scripts/windows-preview/test-setup-helpers.ps1`.

## 3a. Certificates, host names and CORS (QA-06, decision D-279)

**Supported desktop origin.** The packaged Windows app is Tauri 2 (crate 2.12) with the window option `useHttpsScheme` NOT set (its default is `false`), so WebView2 serves the app from `http://tauri.localhost`. That is the only origin the setup script allows. `https://tauri.localhost` (what `useHttpsScheme: true` would give) is NOT allowed and is refused by the API; `http://localhost:5173` (Vite dev server) is allowed only through `appsettings.Development.json`, which is not shipped. If the desktop build ever sets `useHttpsScheme: true`, change the allowed origin in the same change (the backend test `CorsOriginTests` pins the API side; the smoke step pins both directions end to end; it is manual-dispatch only and was verified green on head 2f923c7d, package run 46349605607, smoke run 46350236120, so re-dispatch it after any later change).

**How the API enforces it.** `Cors:AllowedOrigins` (environment `Cors__AllowedOrigins__<n>`) is an exact-match list; credentials are allowed only for those origins. Empty list = no CORS headers at all. The API refuses to start if an entry is not exactly `scheme://host[:port]` (http/https, lower case): wildcards, paths, query, userinfo, whitespace, a trailing dot, a trailing slash or an explicit default port (`:80`/`:443`) are all refused, and so is one comma-separated value; use one indexed variable per origin. CORS is a browser rule, not authentication: sign-in, RBAC and the required client header still apply to every request.

**Test certificate.** The setup script makes a 7-day CA (`CN=HASM test CA`, `CA:TRUE,pathlen:0`, `nameConstraints` permitting only `localhost`, `127.0.0.1` and the `-ApiUrl` host) and a server certificate (SAN = the API host, `serverAuth`, 7 days, ECDSA P-256). The CA private key is deleted right after signing. Host names are validated by Windows (Schannel/WebView2) against the SAN, so the app must be built for the same host name (`api_base_url`).

**Trusting the CA on Windows (current user only).** Either run the setup with `-TrustCa` or by hand:
```powershell
$ca = "$env:LOCALAPPDATA\HasmTest\tls\ca.pem"      # adjust to your -WorkDir
$thumb = (New-Object System.Security.Cryptography.X509Certificates.X509Certificate2 $ca).Thumbprint
$thumb                                               # must equal the `test CA thumbprint` line printed by the setup run on the API host; stop if it differs
certutil -hashfile $ca SHA256                        # record it; recheck before importing on another machine
certutil -addstore -user Root $ca                    # Windows asks to confirm
Get-ChildItem Cert:\CurrentUser\Root | Where-Object Thumbprint -eq $thumb   # verify
```
Remove it when testing ends (`Get-ChildItem Cert:\CurrentUser\Root | Where-Object Subject -eq 'CN=HASM test CA' | Remove-Item`). Never import it into the machine store and never share the CA for other sites; after 7 days both certificates expire and the setup must be rerun in a fresh WorkDir.

**`curl: CRYPT_E_NO_REVOCATION_CHECK (0x80092012)`.** Windows curl (Schannel) tries to download a CRL/OCSP answer for the certificate; a private test CA publishes none, so the revocation check cannot complete and curl fails although the chain is valid. For command-line diagnostics only, add `--ssl-no-revoke` (it skips only the revocation lookup; chain, host name and validity are still verified, e.g. `curl.exe --ssl-no-revoke --cacert ca.pem https://localhost:7241/api/v1/health`). Never use it, or any "insecure"/`-k` option, as a fix for the app. The desktop app (WebView2) does not use curl and was reported working against the HTTPS backend once the CA was trusted (owner feedback 4.3); Chromium-based WebView2 soft-fails an unreachable revocation endpoint, but this is to be confirmed in the final manual QA, not by any bypass. If the app still shows a certificate error, the cause is a missing CA trust, a host name not in the SAN or an expired certificate, never a reason to disable validation.

**Production certificate lifecycle (recommendation; not implemented here, Phase 4.5 E2/E3).** (1) Use a certificate whose chain clients already trust: a public CA for an internet-facing host, or the customer's own enterprise CA distributed by Group Policy/MDM to the Trusted Root store (machine-wide), never the test CA. (2) The certificate names exactly the host in the desktop build's `api_base_url` (SAN, no wildcard certificates for HASM unless the owner decides otherwise). (3) Renewal: certificates of at most one year (public CAs allow less); renew at least 30 days before expiry, deploy the new certificate to Kestrel/the reverse proxy and restart; the installer/wizard shows the expiry date and warns 30 days ahead; no client reinstall is needed while the root stays the same. (4) Private keys stay on the server (DPAPI/ACL-protected file or the Windows store), never in the installer or repository. (5) Supported origins are written by the installer from the chosen client type (desktop `http://tauri.localhost`, plus the web origin if the web client is served), never wildcarded. (6) Certificate revocation uses the CA's CRL/OCSP; an enterprise CA must publish a reachable CRL so Windows revocation checks succeed without any bypass. Owner confirmation of points 2, 3 and 6 is requested with Phase 4.5.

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
| Imports | Import framework with chart-of-accounts spreadsheet (XLSX)/CSV import: upload, map, dry run, submit; the import needs a second user holding the import-approver role (the user is created as in section 10; the role is a PRIVILEGED grant: a direct `Hasm.Admin grant-import-approver` now fails with exit 9 and needs `--approval <request-id>` after `approval-request` and `approval-approve` by two different MFA-enrolled identity administrators, the second created once with `bootstrap-second-admin`, see docs/DEVELOPMENT.md; not done by the script) to be approved | 3.2D; E2E-005 |
| Ledger and reports | Journal entries (control view), general-ledger reports, report center, financial statements and statement mapping, spreadsheet (XLSX)/PDF export | 3.2B, 3.3 |
| Inventory master data | Items, item groups, units, inventory-master-data import, inventory accounting configuration | 3.4, 3.7A |
| Stock | Stock documents (to approval), stock balances and item ledger, stocktakes, adjustments, negative-stock exception | 3.5, 3.8A, 3.8B |
| Parties and tax/pricing setup | Party registry and central approval of changes, party roles, taxes, pricing configuration | 3.9A, 3.10, 3.11 |
| Attachments | Attachment retention policy screen | 3.12 |
| Cash (fail-closed) | Cash accounts, cash vouchers and transfers screens exist but are permission-gated | 3.14 slices; E2E-006 |
| Commercial documents | Screen exists; no document type is registered in production, so no commercial draft can be created | E2E-006 |

## 6. Known limitations (read before reporting a defect)

* Unsigned; Windows SmartScreen warning is expected. No auto-update, no installer for the backend, no Windows service, no first-run wizard, no backend-address dialog (all Phase 4.x, not delivered).
* The backend is a self-contained win-x64 publish started by hand; PostgreSQL is not bundled; secrets are environment variables of the started process (test only).
* For the script-created Company Administrator: cash vouchers/transfers and stock endpoints answer 403 (fail-closed by design, E2E-006; stock endpoints: `docs/E2E-FULLSTACK.md` line 38); the Commercial Approver role cannot be granted with the supported offline tool; commercial documents, financial posting of cash documents, revaluation, replay execution and landed-cost capitalization are inert or disabled. These are not defects.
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

## 8. Automated hosted-runner smoke of the scripts (workflow `windows-test-smoke.yml`)

Manual dispatch only (Actions tab > "Windows test smoke", or `gh workflow run windows-test-smoke.yml --ref <branch> -f package_run_id=<run id of a successful "Windows test package" run>`; optional `-f run_installer_smoke=true`). It downloads that run's assembled package, verifies `SHA256SUMS.txt`, runs `test-setup-helpers.ps1` (PowerShell 7 and 5.1), creates an isolated disposable PostgreSQL cluster on the runner (loopback, port 5433, `initdb` of the runner image's preinstalled PostgreSQL, which is version 17 on the current image, NOT 16; the version is recorded in the result) with the two non-superuser accounts `hasm_createdb` and `hasm_createrole`, runs `setup-test-environment.ps1 -ConfirmDisposable -PgLoopbackNoTls` non-interactively (secrets only as masked environment variables), checks `/api/v1/health` over HTTPS against the test CA and that the same request without the test CA is refused, and uploads artifact `windows-test-smoke-result` (`SMOKE-RESULT.txt`: PASS/FAIL/NOT RUN per step, no secrets). Read-only permissions (contents, actions); not a required check.
Overlay: the workflow compares the package's `setup-test-environment.ps1` and `setup-helpers.ps1` with the copies of the workflow's own commit after LF normalization (the package is assembled on Linux, a Windows checkout may use CRLF). Identical: the packaged files run unmodified and `package scripts as shipped` is PASS. Different: the workflow commit's copies replace them (so fixes can be tested without rebuilding), the helper tests and the setup run on those files, and `package scripts as shipped` is NOT VERIFIED.
Result: run 46316392316 (branch `feature/windows-smoke-fix`, package run 46310786416, installer smoke on) PASSED all steps **on the overlaid scripts only**, on the hosted runner's PostgreSQL **17.12** (not 16), not on a Windows 11 VM; no sign-in, TOTP or app-to-API session was exercised. A re-run after the review fixes is recorded in the pull request. A hosted runner does not replace section 7.
Sign-in result (current): run 46486307023 (branch `feature/windows-smoke-login`, commit ed7f08c0 = main 86d8cd35 merged in, package run 46480067246 at commit a5c0204a, installer smoke on) PASSED all steps including the seven sign-in checks and the QA-01 / QA-06 steps, on the hosted runner's PostgreSQL 17.12 and the scripts as shipped. This is the API only: the Tauri app, WebView2, the browser UI sign-in and your Windows 11 VM with PostgreSQL 18.6 are NOT verified by it. Earlier result (superseded, kept for the record): run 46320744889 at f951bdb on package run 46319289587.

## 9. Upgrading an existing installation

To move an EXISTING installation to a newer package without repeating PostgreSQL, key, company or certificate setup, use `scripts/windows-preview/upgrade-hasm.ps1` (included in `scripts\` of newer packages): `-Preflight` first (read-only), then `-Upgrade`, `-Rollback` if needed. See the "Upgrade helper" section of `docs/WINDOWS-UPGRADE-PREVIEW.md` (the manual procedure there is the fallback). A hosted-runner rehearsal exists (`windows-upgrade-rehearsal.yml`); it is not the owner's VM.

## 10. Creating a second user (technical operator only, until an administration screen exists)

There is no user, membership or role administration screen yet (no api-client functions for it either), and `Hasm.Admin` has no command that creates a user (`bootstrap-admin` refuses once an administrator exists). The only path is the authenticated HTTP API, as the identity administrator created by the setup script. Every state-changing call must carry the `X-Hasm-Request` header (presence only, `HasmAuthentication.cs:158-163`). Server rules apply unchanged (RBAC, MFA freshness, audit); the Trial two-user limit is not enforced on this path (`docs/DEVELOPMENT.md:582`). Not run on a Windows VM: NOT VERIFIED.

```powershell
$api = 'https://localhost:7241/api/v1'; $h = @{ 'X-Hasm-Request' = '1' }
function Read-Plain($prompt) { $ss = Read-Host $prompt -AsSecureString; $b = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($ss); try { [Runtime.InteropServices.Marshal]::PtrToStringBSTR($b) } finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($b) } }
$pw  = Read-Plain 'Administrator password'
# 1 sign in (cookie session). The response status tells what is next:
#   status 'mfa_required': POST $api/auth/mfa/verify { challenge = $r.challenge; code = <authenticator code>; client = 'web' } with the SAME -WebSession $s
#   status 'mfa_enrolment_required': enrol first in the app (the enrolment challenge is not a session), then sign in again
$r = Invoke-RestMethod -Method Post -Uri "$api/auth/login" -SessionVariable s -Headers $h -ContentType application/json -Body (@{ login = '<admin login>'; password = $pw; client = 'web' } | ConvertTo-Json)
$pw = $null   # do not keep the password
# 2 create the user (identity administrator only; password at least 12 characters, `PasswordPolicy.MinLength`, prompted, never typed in the script)
$np = Read-Plain 'New user password'
$u = Invoke-RestMethod -Method Post -Uri "$api/admin/users" -WebSession $s -Headers $h -ContentType application/json -Body (@{ login = 'clerk1'; displayName = 'Clerk One'; password = $np; isIdentityAdministrator = $false } | ConvertTo-Json)
$np = $null
# 3 select the company, add the membership, list roles
Invoke-RestMethod -Method Post -Uri "$api/session/company" -WebSession $s -Headers $h -ContentType application/json -Body (@{ companyId = '<company id>' } | ConvertTo-Json)
Invoke-RestMethod -Method Post -Uri "$api/access/members" -WebSession $s -Headers $h -ContentType application/json -Body (@{ login = 'clerk1' } | ConvertTo-Json)
Invoke-RestMethod -Uri "$api/access/roles" -WebSession $s
# 4 assign a role (scope: see TryParseScope in AccessEndpoints.cs; scopeId is null for company scope).
#   A step-up may be required first: POST $api/auth/mfa/step-up { code }
#   You can only grant a role whose permissions you hold yourself (cannot_grant_permission otherwise).
Invoke-RestMethod -Method Post -Uri "$api/access/assignments" -WebSession $s -Headers $h -ContentType application/json -Body (@{ userId = '<id from step 2>'; roleId = '<role id>'; scope = 'company'; scopeId = $null } | ConvertTo-Json)
```

Body fields are those of `CreateUserRequest`, `GrantMembershipRequest` and `AssignRoleRequest` (`AuthEndpoints.cs:13`, `AccessEndpoints.cs:16-17`); routes `AuthEndpoints.cs:36`, `AccessEndpoints.cs:65,77-78`. For the privileged presets, once the user exists, use the offline tool: `Hasm.Admin grant-company-admin|grant-import-approver|grant-cash-account-manager <login> <company-id>` (privileged grants other than the first Company Administrator of a company need `--approval <request-id>`, see docs/DEVELOPMENT.md).
