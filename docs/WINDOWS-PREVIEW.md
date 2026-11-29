# Windows internal technical preview (unsigned)

**Status: INTERNAL, UNSIGNED technical preview. This is NOT Phase 4.5, not a release and not for production.** It packages the existing shared React + TypeScript frontend in the existing Tauri 2 shell (`src/desktop`) as an NSIS installer so that the desktop client can be tried on Windows against a separately started backend. No business functionality is added or changed; the shell stays a UI host with no database access (all data goes through the HTTPS API with the desktop bearer-token adapter, which keeps the token in memory only, so every start asks for the password again).

## 1. Build or obtain the package

* Workflow `.github/workflows/desktop-package.yml` ("Desktop preview package", job `desktop-preview-package`, GitHub-hosted `windows-latest` (a floating image: the CI guard in the protected `tools/verify` allows only the intended runner labels, so pinning e.g. `windows-2022` needs an owner-approved guard change; recorded as a Low follow-up, the image version is in the job log); Rust toolchain pinned to 1.90.0; actions pinned by tag like `desktop.yml`; plus the follow-up job `verify-artifact`). It is **not** a required check and does not modify `desktop.yml`.
* Triggers: `workflow_dispatch` (Actions tab, available once the file is on `main`; optional input `api_base_url`) and any pull request that touches the packaging files (path filter `.github/workflows/desktop-package.yml`, `scripts/windows-preview/**`; PRs that touch neither do not run it).
* Steps: derive the version `<tauri.conf version>-internal.<run number>` (for example `0.0.0-internal.12`); unit tests of the `api_base_url` validator; `npm ci`; `tauri build --bundles nsis` with a generated `--config` override (the committed `tauri.conf.json` is untouched) that sets the product name `HASM Preview`, the version and the description `UNSIGNED INTERNAL TEST BUILD`; build the shared frontend through the existing `beforeBuildCommand` and embed it (no dev server is used at run time); copy the installer; write the SHA-256 file and `manifest.json`; run the smoke test (section 4); upload the artifact only when the smoke test passed (on failure only `smoke-result.json` and `manifest.json` are uploaded as `...-FAILED-DIAGNOSTICS`, never the installer); job `verify-artifact` downloads the uploaded artifact and recomputes the installer SHA-256 against the `.sha256` file and `manifest.json` (fails on mismatch).
* Artifact: `HASM-Preview-UNSIGNED-INTERNAL-TEST-BUILD_<version>_<short sha>`, containing `…_x64-setup.exe`, `…_x64-setup.exe.sha256`, `manifest.json` and `smoke-result.json` (runner paths replaced by placeholders). `manifest.json` records `commit` (the pull request HEAD commit, or the pushed commit; on `pull_request` events `github.sha` is a synthetic merge commit, recorded separately as `builtFromSha`; the short SHA in the artifact name is the `commit` one), the run id and number and the event name. Retention 7 days. Verify with `Get-FileHash -Algorithm SHA256 <exe>` against the `.sha256` file before installing.
* The installer is **unsigned** (the workflow fails if Authenticode reports anything but `NotSigned`). Windows SmartScreen will warn; do not disable any OS protection to get past it: use "More info > Run anyway" on the test machine only. No credential, private key or production URL is in the build. No improvised certificate is used.
* **Backend address.** The app's only existing mechanism is the build-time `VITE_API_BASE_URL` (default `https://localhost:7241`) together with the `connect-src` of the Content-Security-Policy in `tauri.conf.json`; there is no first-run address dialog. The default build therefore talks to `https://localhost:7241`. A build for another test host takes the `api_base_url` input (an `https://host[:port]` origin, validated case-sensitively with anchored `\A...\z`: https only, no userinfo, path, query, fragment, whitespace or newline, port 1-65535; covered by `scripts/windows-preview/test-validators.ps1` run in CI; it sets both `VITE_API_BASE_URL` and the CSP in the override). A first-run configuration screen would be new product behavior and belongs to Phase 4.5.

## 2. Backend and disposable PostgreSQL for the preview (separate from the installer)

The installer contains no backend. Use a disposable PostgreSQL 16 server (never a development or production cluster; not port 5432 of a machine that holds real data) and the existing administrative tool `Hasm.Admin`, exactly in the order used by the full-stack E2E harness (`scripts/e2e-fullstack/run.sh`, PR 259, reference only). Build both projects with `dotnet build -c Release` (`src/backend/Hasm.Api`, `src/backend/Hasm.Admin`). A self-contained win-x64 publish of both (no SDK on the target) is described in `docs/WINDOWS-STANDALONE-PREVIEW.md` (slice P45-E1, internal preview).

1. **Secrets stay out of files.** Read passwords with `Read-Host -AsSecureString` or a secrets manager and pass them as process environment variables for one command only. Never commit them or write them into scripts.
2. **Runtime login.** With a CREATEROLE account create the least-privilege runtime login: `CREATE ROLE <runtime_role> LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS PASSWORD '<generated>';`
3. **Administrative environment** (for `Hasm.Admin` only; the API process must not receive the administrative variables): `Hasm__Database__Host`, `Hasm__Database__Port`, `Hasm__Database__SystemDatabaseName`, `Hasm__Database__Username`/`Password` (the runtime role), `Hasm__Database__AdminUsername`/`AdminPassword` (CREATEDB account), `Hasm__Database__RoleAdminUsername`/`RoleAdminPassword` (CREATEROLE account), `Hasm__Database__CompanyCredentialDirectory`, `Hasm__Audit__KeyDirectory`, `Hasm__Audit__ActiveKeyId`, `Hasm__Audit__CheckpointDirectory`, `Hasm__Encryption__KeyDirectory`, `Hasm__Encryption__ActiveKeyId`, `Hasm__Attachments__StorageDirectory`. The directories must be owner-only. A loopback test server without TLS additionally needs `Hasm__Database__SslMode=Disable` and `Hasm__Database__AllowInsecureTransport=true` (disposable loopback only; the tool refuses otherwise).
4. **Commands** (`dotnet Hasm.Admin.dll <command>`), in order: `audit-keygen <key-id>`, `encryption-keygen <key-id>`, `init-system-db`, `grant-system-runtime`, `bootstrap-admin <login> "<display name>"` (the first administrator's password is taken from `HASM_BOOTSTRAP_ADMIN_PASSWORD` or prompted), `register-company` (prints the company id), `provision-company <company-id>`, `grant-company-runtime <company-id>`, `grant-company-admin <login> <company-id>`.
5. **HTTPS with a validated certificate.** The desktop client validates TLS through the operating system; there is no "ignore certificate" switch. Create a short-lived test CA and a server certificate for `localhost` (adjust the SAN to the test host name when `api_base_url` is used):

   ```
   openssl ecparam -name prime256v1 -genkey -noout -out ca.key
   openssl req -x509 -new -key ca.key -sha256 -days 7 -subj "/CN=HASM preview test CA" -addext "basicConstraints=critical,CA:TRUE,pathlen:0" -addext "keyUsage=critical,keyCertSign,cRLSign" -out ca.pem
   openssl ecparam -name prime256v1 -genkey -noout -out server.key
   openssl req -new -key server.key -subj "/CN=localhost" -out server.csr
   printf "basicConstraints=critical,CA:FALSE\nkeyUsage=critical,digitalSignature\nextendedKeyUsage=serverAuth\nsubjectAltName=DNS:localhost,IP:127.0.0.1\n" > server.ext
   openssl x509 -req -in server.csr -CA ca.pem -CAkey ca.key -CAcreateserial -sha256 -days 7 -extfile server.ext -out server.pem
   ```

   Trust only the CA, only on the test machine, and remove it afterwards: `Import-Certificate -FilePath ca.pem -CertStoreLocation Cert:\CurrentUser\Root` (confirm the Windows prompt); remove with `Get-ChildItem Cert:\CurrentUser\Root | Where-Object Subject -eq 'CN=HASM preview test CA' | Remove-Item`. Keep `ca.key` and `server.key` owner-only and outside the repository (`*.pem`/`*.key` are git-ignored).
6. **Start the API** (runtime variables only, no administrative variables): `ASPNETCORE_ENVIRONMENT=Production`, `Kestrel__Endpoints__Https__Url=https://localhost:7241`, `Kestrel__Certificates__Default__Path=<server.pem>`, `Kestrel__Certificates__Default__KeyPath=<server.key>`, the `Hasm__Database__*`, `Hasm__Audit__*`, `Hasm__Encryption__*` and `Hasm__Attachments__*` values of step 3 without the admin credentials, then `dotnet Hasm.Api.dll`.
7. **Health check:** `Invoke-RestMethod https://localhost:7241/api/v1/health` returns `status = healthy` (this fails with a trust error until step 5 is done, which is the point of the check). No separate readiness endpoint exists today.
8. **Administrator MFA.** The first administrator signs in with the bootstrap password and completes authenticator (TOTP) enrolment through the app's supported enrolment flow; use a test authenticator, record no secret in files.

## 3. Windows 11 clean-VM test procedure and status

Run on a clean Windows 11 VM (snapshot before install). A status is entered **only** for what was actually executed; this document was written without access to a Windows 11 VM.

| ID | Milestone | Procedure | Status |
|---|---|---|---|
| WIN-001 | Package build | Run the workflow; download the artifact; verify the SHA-256. | Executed by CI on the GitHub-hosted runner (run URL in the PR description): the build, the creation of the installer, the checksum file and manifest, and job `verify-artifact`, which downloads the uploaded artifact and compares the installer SHA-256 with the `.sha256` file and the manifest (PASS only if that job is green in the cited run). Not run on a VM (a build does not need one). |
| WIN-002 | Clean install | Run the setup on the VM (interactive, or `/S /D=<dir>`); check the Start-menu entry and the uninstall entry in Apps. | NOT VERIFIED on a clean Win11 VM. A silent install to a temp directory is executed by the hosted-runner smoke test (section 4), which is not a clean Win11 VM. |
| WIN-003 | Launch without dev server | Start HASM Preview with no Node/Vite process running; the login screen appears. | NOT VERIFIED on a VM. Process liveness on the hosted runner: section 4. |
| WIN-004 | Secure backend connectivity | With sections 2 steps 5-7 done, the login screen reaches `https://localhost:7241` with no certificate warning; with the CA removed the connection is refused. | NOT VERIFIED |
| WIN-005 | Login with a test identity | Sign in as the bootstrap administrator, complete TOTP enrolment, sign in again with the code. | NOT VERIFIED |
| WIN-006 | One implemented master-data workflow | In the installed app open the company of `grant-company-admin` and create and save one master-data record that exists in the app today (for example a unit or an item group), then open it again. | NOT VERIFIED |
| WIN-007 | Restart and persistence | Close the app, restart API and app, sign in again (the desktop session is not kept); the record of WIN-006 is still there. | NOT VERIFIED |
| WIN-008 | Clean uninstall | Uninstall from Apps; confirm the app folder is gone and that PostgreSQL databases, the credential, key and attachment directories of the backend are untouched. | NOT VERIFIED (the hosted-runner smoke test checks file and registry removal and canary files only; no database exists there). |

## 4. What the automated smoke test does

`scripts/windows-preview/smoke-test.ps1` runs as the last build step on the hosted runner (**GitHub-hosted windows runner, not a clean Win11 VM**, a non-interactive session with whatever the image provides). It records each step in `smoke-result.json` and the job summary and **fails the job on any FAIL**. Asserted steps: silent NSIS install into `%RUNNER_TEMP%\hasm-preview-parent\install` with exit code 0; one application executable and `uninstall.exe` present; uninstall registry entry present; launch of the installed executable (no dev server), alive for 20 seconds; the main window title starts with the stable part `HASM` (the bilingual suffix is not asserted; a missing window handle is reported as NOT VERIFIED, not as pass); a WebView2 process using the app profile folder exists; best effort, the WebView page target is read through a loopback-only DevTools port and must come from the embedded app origin (`tauri.localhost`; if the endpoint is unreachable the step is NOT VERIFIED, not pass); silent uninstall with exit code 0; every file the installer created is gone; the registry entry is gone; and **five canaries are intact with unchanged content**: a sibling file and a sibling directory next to the install directory (in its parent), a foreign file the test adds inside the install directory (not created by the installer), and one file each in `%APPDATA%\com.hasm.desktop` and `%LOCALAPPDATA%\com.hasm.desktop`. The test creates and removes its canaries itself. It cannot test connectivity, login, workflows, data persistence or database preservation, and on the hosted run 46259405716 the DevTools endpoint was not reachable (connection refused), so the page-content step was NOT VERIFIED there (the WebView2 process and window title assertions passed); the page-content check does not prove that the login screen rendered correctly. The result of the latest run is in the pull request description; this document is not edited per run.

## 5. Internal preview vs mandatory final Phase 4.5

Nothing below is dropped from Phase 4.5 (`docs/ROADMAP.md`, SRS 2.2, 2.4-2.7, 17.1; Phase 4.4 for updates); the preview deliberately does not deliver it.

| Capability | Internal preview | Final Phase 4.5 / 4.4 |
|---|---|---|
| Code signing of the desktop package | none (explicitly unsigned) | signed package (trusted publisher certificate) |
| Signed update packages, tamper refusal | none | Phase 4.4 |
| Backup before update, compatibility checks | none | Phase 4.4 / 4.5 |
| Upgrade and rollback | none (uninstall and reinstall only) | clean install and upgrade on each model |
| Deployment models: Windows all-in-one, central server, split | none (desktop client only) | all three |
| Windows Server and Linux backend installers | none (backend started by hand) | installers |
| Local or external PostgreSQL setup | manual disposable server (section 2) | installer-driven, both options |
| TLS certificate configuration | manual test CA (section 2) | wizard / managed certificates |
| Secret and key management | environment variables for the test only | managed secrets and keys |
| First administrator and company setup wizard | `Hasm.Admin` commands by hand | first-run wizard |
| Service configuration (backend as a service) | none | service install and configuration |
| Health and dependency checks | `/api/v1/health` by hand | installer and operations checks |
| First-run backend address dialog | none (build-time address) | part of the wizard |
| Clean-machine and VM install/upgrade tests | NOT VERIFIED here | mandatory acceptance tests |
