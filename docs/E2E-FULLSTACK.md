# Full-stack E2E (Browser -> React -> HTTPS API -> ASP.NET Core -> PostgreSQL)

Status: PR A of the owner-authorized Workstream A (harness plus the first scenarios). This is a SEPARATE test category from the fast mocked Playwright suite (`src/frontend/e2e`, `playwright.config.ts`, the `e2e-smoke` job), which is unchanged. Nothing here is a requirement of the SRS or a merge gate: the CI job is not listed in `.github/required-checks.json`.

## What makes it "real"
- The browser loads the production bundle (`vite build`, API address baked in) from an HTTPS static server and talks to the real `Hasm.Api` (Kestrel, HTTPS) with the real session cookie (`__Host-hasm_session`, Secure, SameSite=Strict). The specs never call `page.route`; there is no mock.
- The API uses a real PostgreSQL 16. The system database and two company databases are created only by the official tool `Hasm.Admin` (`init-system-db`, `grant-system-runtime`, `bootstrap-admin`, `register-company`, `provision-company`, `grant-company-runtime`, `grant-company-admin`), with the least-privilege runtime accounts. The API process gets no administrative credential: the API, Chromium and the test runner receive an allow-listed minimal environment (`PATH`, locale, `HOME` of the private NSS store, `NODE_EXTRA_CA_CERTS`, the runtime-role connection settings and `ASPNETCORE`/`Hasm__*` configuration) and never `HASM_TEST_PG_*`, `PG*` or any administrative password. Only the `Hasm.Admin` tool receives the administrative credentials. Self-checks: the orchestrator refuses to start the API or Playwright if the environment it built contains such a variable or value, and after the API is healthy it reads `/proc/<pid>/environ` of the running API process and fails the run if an administrative variable is present.
- Certificates are verified. The harness creates an ephemeral CA and a server certificate (SAN `127.0.0.1`), imports the CA into a throw-away NSS store that Chromium reads (`HOME=<run>/home`) and sets it as the only extra Node trust anchor. There is no `ignoreHTTPSErrors` and no certificate flag.
- Seeding uses the supported procedures only: the administrator is bootstrapped offline, enrols the authenticator through the API (password re-confirmed in the live session) and signs in with password plus TOTP (RFC 6238; each code is used once, the harness waits for the next 30 s step). The approved `generic` chart-of-accounts template and the company profile are applied through the API with that MFA session; a second user and a second company (no access for the administrator) are created for the negative scenarios.
- All secrets (passwords, database and role names, TOTP seed, key files) are generated at run time under an owner-only run directory, never committed, and redacted from console output and failure logs.

## Run locally (Linux, root, PostgreSQL 16 server binaries, `unshare --net`)
```
cd src/frontend && npm ci          # once
scripts/e2e-fullstack/run.sh       # all scenarios; extra arguments go to Playwright, e.g. --grep E2E-002
```
`run.sh` waits while another `dotnet test` process runs (CPU gate), takes a capacity token of `scripts/test-pg/run-isolated.sh`, builds the backend and the bundle, creates the cluster with the unchanged `scripts/test-pg/new-test-cluster.sh` inside a PRIVATE network namespace (127.0.0.1:5433 there only: no clash with other workers, 5432 never touched), runs Playwright (`playwright.fullstack.config.ts`, one worker), and always destroys the cluster and the run directory. Set `E2E_CHANNEL=chrome` to use the installed Chrome when the Playwright Chromium revision is not installed. Do not run `playwright install` on a shared machine.
CI: `.github/workflows/e2e-fullstack.yml` uses the external mode (`HASM_TEST_PG_ADMIN_CONNECTION`, `HASM_TEST_PG_ROLE_ADMIN_CONNECTION`, `HASM_E2E_EXTERNAL_PG_DISPOSABLE=yes-this-server-is-disposable`) against a job-local PostgreSQL container on 127.0.0.1:55432.

## Interruption and cleanup
On every exit path (success, failure, SIGINT, SIGTERM, SIGHUP) `run.sh` forwards the signal to the orchestrator, which stops the API, the static server, Playwright and the browser (each in its own process group), then the PostgreSQL cluster and the run directory (`/tmp/hasm-e2e-*`) are removed and the capacity token is released (children do not inherit the token's file descriptor). A SIGKILL of the harness itself cannot be handled; remove leftovers with `scripts/test-pg/destroy-test-cluster.sh` as printed.

## Scenarios
| Id | Proves | Status |
|----|--------|--------|
| E2E-001 | The API answers `healthy` over verified HTTPS; the bundle boots in Arabic RTL, shows the login form (not the unreachable state) and reached the real API. A failing test attaches console errors, failed requests and a live health probe. | implemented |
| E2E-002 | Unauthenticated and wrong-credential API access is refused (401, same answer for a wrong password and an unknown login; missing anti-CSRF header refused); UI wrong password shows an alert; the administrator signs in with password + TOTP, the cookie is HttpOnly/Secure/Strict, a protected screen shows seeded rows from PostgreSQL; logout revokes the session on the server (the old cookie gets 401, reload stays signed out); a user with no company access is refused company data. | implemented |
| E2E-003 | The permitted company is listed and entered with the right profile; a real but forbidden company and an unknown one are refused identically (403) and leave the selected company unchanged; a user without membership gets no company in API and UI. | implemented |
| E2E-004 | Master data: a group account created in the chart-of-accounts UI survives a page reload and is read back from the API (PostgreSQL). | implemented |
| E2E-005 | Draft -> submit of a non-posting document, with rejection of an unauthorized action. | deferred to PR C (needs a role/permission fixture and a document workflow that is complete in the UI) |
| E2E-006 | Financial posting paths stay closed (fail-closed) without altering permissions. | deferred to PR C |

## Limitations and gaps
- Web client only; the Tauri (bearer-token) client is not driven here (the mocked parity suite covers its transport). Windows is not covered: the local harness is Linux/root only.
- The seeded administrator belongs to one company, so the UI company-selection list is not exercised (the API list is).
- Failure artifacts are kept 2 days in CI (`retention-days: 2`). Traces and screenshots (failed tests only) can contain the run's throw-away credentials and TOTP seed in request data; they are worthless after teardown (the databases are destroyed). Console output and failure logs are redacted.
- The PostgreSQL runtime role created by the harness lives in the disposable cluster and disappears with it (CI container, local cluster).
- One worker: the database is shared and a TOTP step can be used once, so the scenarios wait up to 30 s per sign-in with the second factor.
- E2E-003 does not yet cover one user who belongs to two companies (the company-selection list in the UI): it needs a second membership in the seed, planned for the next scenarios.
- The workflow runs about 3 minutes on every pull request touching `src/frontend`, `src/backend`, `scripts/e2e-fullstack` or the workflow itself; it is not a required check. The e2e TypeScript is type-checked by `npm run typecheck` (`tsconfig.e2e.json`).
