# F-416 Proposal: one packaged `hasm-preview.cmd` launcher (per-process bypass), a `hasm-env.json` state file and start/stop/status helpers

- **Finding ID:** F-416
- **Title:** Consolidated simplification of the Windows preview install and daily use, without weakening any control
- **Severity:** Medium (aggregate friction; each underlying defect is rated in F-410 to F-415)
- **Classification:** Improvement opportunity
- **Area:** Windows internal preview, installation friction
- **Source commit:** 3dfb0f15bc244dc202b387bff3e3d8ab585c56a0 (audit branch 7aba3b18ec1e95a5be2cc9775012788702b655e2)

## Affected components
- `.github/workflows/windows-test-package.yml:146-153` (the package content list: only four scripts, one guide, manifest, checksums)
- `scripts/windows-preview/setup-test-environment.ps1`, `upgrade-hasm.ps1`, `setup-helpers.ps1`, `upgrade-helpers.ps1`
- `docs/WINDOWS-PREVIEW-2026-12-05.md:7-26` (quick start with 10 steps, 8 to 12 long option lists)

## Evidence (why a launcher is needed)
- The owner currently types `.\setup-test-environment.ps1 -PackageRoot C:\HasmTest\package -PgPort 5433 -PgAdminUser <..> -PgRoleAdminUser <..> -ConfirmDisposable -PgLoopbackNoTls -TrustCa` (`WINDOWS-PREVIEW-2026-12-05.md:20`), the upgrade command with `-PackageRoot -InstallDir -WorkDir -PgBinDir -PgAdminUser -PgRoleAdminUser -CaCertPath -ExpectedSystemMax 44 -ExpectedCompanyMax 53` (`WINDOWS-PREVIEW-RUN-16.md` section 3a) and, for restart, "the same -Pg*/-ApiUrl options" (`WINDOWS-TEST-GUIDE.md:32`). The `-ExpectedSystemMax/-ExpectedCompanyMax` values change with every build and are hand-copied from prose.
- Nothing in the package removes the policy/MOTW obstacle (F-410), runs the prerequisite check (F-412), persists parameters (F-413), checks certificate expiry (F-414) or explains the two-shell upgrade (F-415). The package manifest already carries the commit; the migration maxima could be generated into it (`package-manifest.json`, `windows-test-package.yml:151`) instead of being typed.

## Proposed design (all keep existing safeguards)
1. `hasm-preview.cmd` at the package root, a few lines: `@echo off & powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\hasm-preview.ps1" %*`. Per-process bypass only, no `Set-ExecutionPolicy`, no registry change; it first verifies `SHA256SUMS.txt` itself (so a modified script is caught before it runs under Bypass), and prints `Get-ExecutionPolicy -List` when Group Policy overrides the switch. A `.cmd` also avoids the "Edit/Run with PowerShell" and MOTW prompts of `.ps1` double-clicks; it still carries MOTW, so the README tells the owner to run `Unblock-File` on the zip before extraction.
2. `scripts\hasm-preview.ps1` with verbs: `check` (read-only preflight: tools, PostgreSQL reachability and role attributes, ports, disk, WebView2 key `HKLM\SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}`, elevation state, certificate expiry), `setup`, `start`, `stop`, `status`, `renew-cert`, `cleanup`, `upgrade` (checks elevation, runs the elevated part, then launches the de-elevated `-StartApi` itself), `rollback`. Each verb calls the EXISTING scripts; no business or security logic is duplicated.
3. `<WorkDir>\hasm-env.json`: non-secret parameters (hosts, ports, names, paths, ApiUrl, PgLoopbackNoTls, package commit, `ExpectedSystemMax/CompanyMax` copied from the manifest, last certificate NotAfter, API PID). Written under the existing owner-only ACL, never contains passwords or the DPAPI blob; every verb reads it so `hasm-preview start` needs no options. Secrets continue to come from the DPAPI file and hidden prompts or the existing `HASM_*` variables.
4. Prerequisite messages (examples): `openssl.exe not found. Install Git for Windows or pass -OpenSslPath "C:\Program Files\Git\usr\bin\openssl.exe"`; `psql.exe not found: add "C:\Program Files\PostgreSQL\<n>\bin" to PATH for this window: $env:Path += ...`; `WebView2 runtime not found: install the Evergreen runtime from Microsoft (needed on Windows 10 only)`; `port 7241 already in use by PID n (Hasm.Api / other)`. No separate VC++ redistributable is needed for the self-contained .NET backend (not verified on a clean Windows machine; keep it in the NOT VERIFIED list rather than assert it).
5. README-FIRST.txt (plain text, 15 lines) at the package root with the exact three commands (`Unblock-File`, `hasm-preview check`, `hasm-preview setup`), shipped by `windows-test-package.yml` and covered by `SHA256SUMS.txt`.

## Security review points (so the proposal is not a weakening)
- The launcher must not accept a machine-wide policy change, must not auto-unblock files before the hash check, must keep `-ConfirmDisposable`, the port 5432 refusal, DPAPI secret handling and the "API never elevated" rule (F-411), and must not log passwords. Because the launcher runs scripts under Bypass, its first action is the hash verification against the package's own `SHA256SUMS.txt`; a stronger variant (signing the scripts) belongs to Phase 4.5.
- The state file is a convenience cache: a tampered file may only point to other paths or names, so each verb re-validates every value with the existing helpers (`Test-SafeIdentifier`, `Test-HttpsOrigin`, `Test-PgPortAllowed`, `setup-helpers.ps1:13-16`) before use.

## Owner approval required
No for the files under `scripts/windows-preview/` and `docs/` and for adding them to the package copy list (`windows-test-package.yml` is not on the protected list; a change to it needs the normal independent review). Yes if the owner wants the launcher to register a scheduled task/service or to change certificate validity (F-414), or if any change touches `.github/workflows/verification.yml` or `tools/verify/**`.

## Confidence
Medium to high (design proposal; each building block exists in the repository: `Test-Elevated`, state file pattern in `upgrade-hasm.ps1`, validators in `setup-helpers.ps1`).

## Proposed verification tests
- Pester-free unit tests in `test-setup-helpers.ps1` style for the state file validation and the tool-resolution helper (found, missing, explicit path).
- Hosted smoke with a Zone.Identifier stream on every package file and `Restricted` machine policy: `hasm-preview.cmd check` and `setup` succeed; `Get-ExecutionPolicy -List` unchanged afterwards; `start` after killing the API succeeds using only `-WorkDir`.
- A negative test that the launcher aborts when `SHA256SUMS.txt` does not match.

## Duplicate check
Searched `OWNER-DECISION-PACKAGE-2026-12-05.md`, `INTEGRATION-STATUS.md`, `DECISIONS.md`, `ROADMAP.md`, `RESTART-HANDOFF.md` and `docs/WINDOWS-*.md` for "launcher", "wrapper", ".cmd", "README-FIRST", "hasm-env": no existing proposal. Distinct from the Phase 4.5 installer/wizard roadmap items, which the owner has not yet approved and which this does not replace.
