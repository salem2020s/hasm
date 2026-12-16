# F-413 The API is an unmanaged child process; after a reboot or closed shell the owner must retype every original option, and the restart path is not in the quick start

- **Finding ID:** F-413
- **Title:** No persisted installation parameters, no start/stop/status helper; `-StartBackendOnly` silently depends on options that exist nowhere on disk
- **Severity:** Medium
- **Classification:** Confirmed defect (usability/operability gap) with documented limitation (no Windows service)
- **Area:** Windows internal preview, installation friction, restart after reboot
- **Source commit:** 3dfb0f15bc244dc202b387bff3e3d8ab585c56a0 (audit branch 7aba3b18ec1e95a5be2cc9775012788702b655e2)

## Affected components
- `scripts/windows-preview/setup-test-environment.ps1:28-61` (parameters), `:171-182` (`Get-RuntimeEnv`), `:264-270` (start-only branch), `:284-300` (API start, pid file), `:324-326`
- `scripts/windows-preview/upgrade-hasm.ps1:875-900` (`Start-HasmApi`), `:1173-1178` (`-StartApi` guard)
- `docs/WINDOWS-TEST-GUIDE.md:32`; `docs/WINDOWS-PREVIEW-2026-12-05.md:184, :204` (and quick start steps 1-10, which never mention restarting)

## Evidence
- The API is started as `cmd.exe /d /c ""Hasm.Api.exe" 1>log 2>log <NUL"` with `CreateNoWindow` (`setup-test-environment.ps1:287-290`): a plain child process of the owner's session, not a service, scheduled task or RunOnce entry. Windows sign-out or reboot kills it. The documents state this as a limitation ("Backend processes stop on VM restart and are restarted with the setup script `-Start...` option", `WINDOWS-PREVIEW-2026-12-05.md:184`; "a VM restart stops it", `WINDOWS-TEST-GUIDE.md:32`) but the 10-step quick start (`:9-26`) never tells the owner how to start the API on the next day; the restart is only item 9 of the acceptance checklist (`:204`) written as "Restart the API (`-StartBackendOnly`)" with no command line.
- `-StartBackendOnly` is not a self-sufficient mode. It still requires `-PackageRoot` (mandatory, `:31`) and `-ConfirmDisposable` (`:72`), and the environment of the API is rebuilt from the CURRENT command line: `Get-RuntimeEnv` uses `$PgHost, $PgPort, $SystemDatabaseName, $RuntimeRole, $KeyId, $dirs.*` and adds `SslMode=Disable` / `AllowInsecureTransport` only if `-PgLoopbackNoTls` is passed again (`:171-182`); `Kestrel__Endpoints__Https__Url` comes from `-ApiUrl` (`:275`). Nothing persists these values: `grep -n "ConvertTo-Json\|Set-Content" setup-test-environment.ps1` shows only the DPAPI credential (`:207`), the CA/cert files, the SAN extension file and `api.pid` (`:300`). `WINDOWS-TEST-GUIDE.md:32` says "[same -Pg*/-ApiUrl options]", i.e. the owner must remember them.
- Failure when an option is forgotten (verified by reading the code path): omit `-PgLoopbackNoTls` on restart and the API gets no `SslMode=Disable`, so it tries TLS to the no-TLS loopback PostgreSQL (the setup itself uses `-PgLoopbackNoTls` in every documented command line, `WINDOWS-PREVIEW-2026-12-05.md:20`); the script then spends 90 s polling and ends with the generic `no healthy answer from ... within 90 s` (`:315`), while curl errors are discarded (`2>$null`, `:311`). Omit `-PgPort`/`-WorkDir`/`-KeyId`/`-SystemDatabaseName` and the defaults (5433, `%LOCALAPPDATA%\HasmTest`, `test-1`, `hasm_test_system`) are silently used, which for a non-default install points at the wrong server/keys.
- No check that an API is already running: `api.pid` is overwritten (`:300`) without reading the old one; a second start while the first still listens on 7241 can pass the health check against the OLD process (`:308-312`) while `api.pid` now names a different PID, so the printed `Stop-Process -Id <pid>` (`:316`) targets the wrong process.
- PostgreSQL itself: neither the scripts nor the documents say whether the test PostgreSQL starts automatically after a reboot. `docs/WINDOWS-UPGRADE-QUICKSTART-2026-11-30.md:78,82,129` shows manual `pg_ctl` for the throw-away instance and the 55432 instance; for a `pg_ctl`-started 5433 cluster the owner must restart it by hand before the API (otherwise the API starts but `/api/v1/health` is `healthy` while `/health/ready` returns 503 `database_unavailable`, `WINDOWS-TEST-GUIDE.md:28`).
- For upgraded installs `upgrade-hasm.ps1 -StartApi` cannot be used as a general restart: `if (-not ((Test-UpgradeStepDone ... 'api-start-deferred') -or ... 'rollback:api-start-deferred')) { Stop-Run $EXIT_USAGE 'this run did not defer the API start; nothing to do.' }` (`:1178`). The restart there depends on the owner's own pre-existing launch script (`docs/WINDOWS-UPGRADE-QUICKSTART-2026-11-30.md:143` "no service management").

## Impact
Every new Windows session or reboot costs the owner a hand-assembled 8-option command and a 90 s wait that fails opaquely if one option is wrong. For testers this is the second most frequent friction after the execution policy (F-410).

## Recommended action
1. Persist the non-secret setup parameters at the end of the successful setup: `<WorkDir>\hasm-env.json` (PgHost, PgPort, SystemDatabaseName, RuntimeRole, KeyId, ApiUrl, PgLoopbackNoTls, PgRootCertPath, PackageRoot, PsqlPath, OpenSslPath, company ids; ACL-protected with the existing `Protect-Directory`; NEVER passwords or DPAPI blobs). `-StartBackendOnly -WorkDir <dir>` (or a default of `%LOCALAPPDATA%\HasmTest`) reads it and refuses conflicting command-line values.
2. Add `scripts\start-api.ps1`, `stop-api.ps1`, `status.ps1` to the package (copy list `windows-test-package.yml:149`): start reads `hasm-env.json`, checks the stored PID (`Get-Process -Id`, name `Hasm.Api`), checks port 7241 and PostgreSQL reachability (`psql -c "select 1"` or a TCP connect), starts the API, prints the exact log paths and the first failing curl error instead of discarding it.
3. Document in the quick start (new step "Next day / after a reboot") the single command, and how PostgreSQL is started for the test cluster (service name or `pg_ctl` line).
4. Optional, still unelevated and per-user: `schtasks /create /sc onlogon` or a Startup-folder shortcut that runs `start-api.ps1`, opt-in only; a real Windows service stays a Phase 4.5 item.

## Owner approval required
No for scripts/docs (not protected). A scheduled task or service is an architecture/packaging decision of Phase 4.5 and must not be added without the owner; the state file and start/stop helpers do not need it.

## Confidence
High (script paths verified line by line); the "healthy against the old process" race is medium.

## Proposed verification tests
- Unit: parse/serialize `hasm-env.json`, refusal when it contains any key matching `password|secret|key` values; precedence rules.
- Hosted smoke: after setup, kill the API, run `start-api.ps1` with only `-WorkDir`, assert health 200 and that `api.pid` matches the new `Hasm.Api.exe` process; start twice and assert the second run reports "already running" without overwriting the PID; stop PostgreSQL and assert a precise "PostgreSQL not reachable on port N" message.

## Duplicate check
Searched `OWNER-DECISION-PACKAGE-2026-12-05.md`, `INTEGRATION-STATUS.md`, `DECISIONS.md`, `ROADMAP.md`, `RESTART-HANDOFF.md` for "StartBackendOnly", "reboot", "restart the API", "hasm-env", "start-api": no hit. "No Windows service" is a stated limitation (`WINDOWS-PREVIEW-2026-12-05.md:43`-area section 9, `:182`); this finding concerns the missing parameter persistence and helpers, not the service itself. No existing F-xxx finding covers it.
