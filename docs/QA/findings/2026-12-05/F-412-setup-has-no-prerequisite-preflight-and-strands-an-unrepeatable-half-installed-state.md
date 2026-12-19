# F-412 Setup has no prerequisite preflight; a missing tool or a mistyped password after step 3 leaves an unrepeatable half-installed state with no cleanup tool

- **Finding ID:** F-412
- **Title:** `setup-test-environment.ps1` validates parameters but not the tools and credentials it needs, and its first irreversible step (CREATE ROLE) runs before most failure points
- **Severity:** Medium
- **Classification:** Confirmed defect (robustness / recoverability) with Improvement opportunity for the cleanup tool
- **Area:** Windows internal preview, installation friction, partial setup recovery
- **Source commit:** 3dfb0f15bc244dc202b387bff3e3d8ab585c56a0 (audit branch 7aba3b18ec1e95a5be2cc9775012788702b655e2)

## Affected components
- `scripts/windows-preview/setup-test-environment.ps1:71-90` (the only preflight), `:145-160` (`Invoke-Tool`), `:191-203` (passwords then CREATE ROLE), `:214-232` (Hasm.Admin steps), `:248-252` (openssl), `:304-305` (curl), `:326` (rerun note)
- `docs/WINDOWS-TEST-GUIDE.md:8, :34`; `docs/WINDOWS-PREVIEW-2026-12-05.md:65, :230-234`

## Evidence
- Preflight (section "0. argument and safety validation", `:71-90`) checks switches, name shapes and that `Hasm.Api.exe` / `Hasm.Admin.exe` exist (`:88`). It does NOT check that `psql.exe`, `openssl.exe` or `curl.exe` are runnable, that the PostgreSQL server answers on `-PgPort`, that the two accounts authenticate and have CREATEDB/CREATEROLE, that port 7241 is free, or that `-PgRootCertPath` exists. `psql` and `openssl` default to bare names (`:45-46`) resolved through PATH only.
- A missing tool surfaces as a raw .NET exception from `[System.Diagnostics.Process]::Start($psi)` at `:149` (no label, no hint). `Invoke-Tool` suppresses tool output by design (`:157`), so a wrong password reports only "psql CREATE ROLE failed with exit code 2 (output suppressed ...)" with no hint which of the three passwords or which account is wrong.
- Order of side effects: directories and ACLs (`:186-188`) -> three password prompts (`:191-193`) -> `CREATE ROLE` on the server (`:203`) -> DPAPI credential file (`:207`) -> audit-keygen, encryption-keygen, init-system-db, grant-system-runtime, bootstrap-admin, register/provision/grant company (`:214-230`) -> **openssl only at `:248-252`** -> API start and curl check (`:287-315`).
  - Missing/unfindable `openssl.exe` therefore fails AFTER the role, system database, company databases and keys exist. The guide says Git for Windows "ships one" (`WINDOWS-TEST-GUIDE.md:8`, `WINDOWS-PREVIEW-2026-12-05.md:65`) but a default Git for Windows install puts only `Git\cmd` on PATH while `openssl.exe` lives under `Git\usr\bin` or `Git\mingw64\bin` (platform knowledge, not read from the repository; medium confidence), so this is the likely first failure for the owner.
  - A mistyped CREATEDB-account password (asked first of the two, `:191`) is not detected by `CREATE ROLE` (which uses the CREATEROLE account, `:203`) but fails at `init-system-db` (`:216`), again after the role exists.
- The script cannot be rerun: "the full setup is not repeatable on the same databases (the role and system database already exist): drop them on the disposable server and delete $WorkDir first" (`:326`; `WINDOWS-TEST-GUIDE.md:34`). The company database names are not printed and no cleanup script exists; the owner must find the generated names (`register-company` output is consumed by `Get-CompanyIdFromOutput`, `:224`, not shown).
- Section 11 of the owner document says the opposite for a failed setup: "Stop at the first failure. Change nothing further; do not delete anything, and do not rerun setup on the same databases" (`WINDOWS-PREVIEW-2026-12-05.md:230`); the only recovery offered is a VM snapshot (`:234`). The two instructions together leave a non-technical owner with no safe procedure.

## Impact
A single missing PATH entry or password typo (both plausible on first run) wastes the whole attempt, may leave a role, a system database, one or more company databases, key files and a DPAPI credential behind, and forces manual SQL cleanup (or a VM revert) before the next try. This is the largest contributor to "installation takes many attempts" for a preview whose purpose is quick owner testing.

## Recommended action
1. Add a read-only preflight block before any prompt or side effect: resolve `psql`, `openssl`, `curl` with `Get-Command` plus a search of the usual locations (`C:\Program Files\PostgreSQL\*\bin`, `C:\Program Files\Git\usr\bin`, `...\mingw64\bin`); on a miss print the exact parameter to pass (`-PsqlPath`, `-OpenSslPath`) or the install source; test port availability (7241 and `-PgPort` listening); run `SELECT 1` plus `rolcreatedb` / `rolcreaterole` checks for both accounts (this validates passwords before CREATE ROLE and gives a precise "wrong password for account X").
2. Generate the CA and server certificate (step 5) BEFORE the first database mutation, so the openssl failure mode cannot strand a database.
3. Make the script resumable: record completed steps (no secrets) in `<WorkDir>\setup-state.json` (as `upgrade-hasm.ps1` already does with `upgrade-state.json`) and skip finished steps (idempotent role create `IF NOT EXISTS` is not possible for a role password, so reuse the stored DPAPI credential).
4. Provide `-Cleanup` (or `cleanup-test-environment.ps1`) that lists, then after typed confirmation drops the registered company databases, `hasm_test_system`, the runtime role, removes `<WorkDir>` and the `HASM test CA` from `CurrentUser\Root`; refuses port 5432 and non-test names. Reconcile `WINDOWS-PREVIEW-2026-12-05.md:230` with it.

## Owner approval required
No for scripts and docs (not protected). Note: a cleanup tool drops databases, so it needs the same `-ConfirmDisposable` gate and an independent review; it must never run against port 5432 without the existing override.

## Confidence
High for the ordering and missing checks (read from the script); medium for the Git-for-Windows PATH claim.

## Proposed verification tests
- `test-setup-helpers.ps1`: unit tests for the tool-resolution helper (found / not found / explicit path) and the port-in-use check.
- Hosted smoke negative cases: run setup with `-OpenSslPath nonexistent.exe` and assert exit before any `CREATE ROLE` (server has no `hasm_test_runtime`); run with a wrong PG password and assert no role/db created; run setup, then `-Cleanup`, then setup again on the same server and assert success.

## Duplicate check
Searched `OWNER-DECISION-PACKAGE-2026-12-05.md`, `INTEGRATION-STATUS.md`, `DECISIONS.md`, `ROADMAP.md`, `RESTART-HANDOFF.md` for "not repeatable", "cleanup", "setup-test-environment": only the non-repeatability is documented as a limitation in `WINDOWS-TEST-GUIDE.md:34` / `WINDOWS-PREVIEW-2026-12-05.md:230`; no decision accepts the missing preflight/cleanup. No existing F-1xx..F-2xx finding covers it (F-200 concerns ACL/service account only).
