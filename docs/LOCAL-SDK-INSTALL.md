# Local SDK: install, validate, activate, use (Windows + WSL), one command each

Design and threat model: `docs/LOCAL-SDK-EXECUTION-DESIGN.md`. Console: `docs/LOCAL-SDK-CONSOLE-CHANGES.md`. **Everything is disabled after installation** (`local_workers_enabled=false`); activation is its own command and needs a passing validation. The PowerShell parts could not be executed in the Cloud environment: they are **NOT VERIFIED on Windows** (static checks, the WSL-side logic on Linux, and the owner's one-time self-check below).

Owner facts used (real, inspected): kit `C:\HASM\AgentSDK`, repo `C:\HASM\Repository`, WSL distro `Ubuntu-24.04`; the kit files `hasm_resource_policy.json`, `hasm_resource_manager.py`, `hasm_build_lock.ps1` (a dry-run PROBE of `Global\HASM-BuildLock-v1-Probe`, never a lock), `hasm_admission.py`, `hasm_local_validate.py`, `hasm_console_v06.py` and the profile are only READ or copied to backups; none is rewritten.

## The commands (run from the repository checkout, in PowerShell; `-ExecutionPolicy Bypass` as shown)
| Step | Command |
|---|---|
| install | `powershell -ExecutionPolicy Bypass -File scripts\ops\local-sdk\install\Install-HasmLocalSdk.ps1` (options `-Target C:\HASM\AgentSDK -Distro <name> -WorkerUser <wsl user> -WhatIf`) |
| self-check once (Windows side) | `powershell -ExecutionPolicy Bypass -File scripts\ops\local-sdk\install\Test-HasmLocalSdkWindows.ps1` |
| validate | `powershell -ExecutionPolicy Bypass -File scripts\ops\local-sdk\install\Validate-HasmLocalSdk.ps1` |
| activate | `powershell -ExecutionPolicy Bypass -File scripts\ops\local-sdk\install\Activate-HasmLocalSdk.ps1 -ConfirmActivation` |
| start (service + console, slot 1) | `powershell -ExecutionPolicy Bypass -File scripts\ops\local-sdk\install\Start-HasmLocalSdk.ps1` (reservation file default `<Target>\reservations\slot<N>.json` or `-Reservation <file>`; second agent: `-Slot 2 -NoService` in a second window) |
| status | `...\Status-HasmLocalSdk.ps1` |
| pause / resume | `...\Pause-HasmLocalSdk.ps1` / `...\Resume-HasmLocalSdk.ps1` |
| shutdown (graceful, idempotent) | `...\Shutdown-HasmLocalSdk.ps1 [-WaitSeconds 600]` |
| deactivate / rollback | `...\Deactivate-HasmLocalSdk.ps1` / `...\Deactivate-HasmLocalSdk.ps1 -Rollback [-Timestamp <t>]` |
| Linux CI validation | `bash scripts/ops/local-sdk-validate.sh --profile linux-ci` (exit 0 PASS, 1 FAIL, 4 NOT_VERIFIED) |

Every PowerShell script calls WSL with `wsl.exe -d <distro> [-u <user>] --exec <argv array>` (no shell parses a path or argument). Node 18+ must be on root's PATH in the distro (`/usr/bin/env node`); python3 is required for the admission listener.

## What install does
1. **Reads the owner's REAL `hasm_resource_policy.json`** (snake_case, case-sensitive). Required keys: `wsl_distribution`, `sample_interval_seconds`, `low_cpu_window_seconds`, `high_cpu_window_seconds`, `scale_out_cpu_below_percent`, `pause_cpu_above_percent`, `minimum_wsl_available_gib`, `minimum_windows_available_gib`, `minimum_windows_disk_free_gib`, `windows_workspace`, `default_pg_capacity`, `maximum_pg_capacity`, `idle_pg_workers`, `maximum_heavy_builds`, `maximum_local_agents`. A missing or mistyped key, a case/camel-case variant (`defaultPgCapacity`) or a mutex-name, helper or preflight key (never read from the kit) is refused with a clear message; other keys are ignored and reported. Mapping: sample every 5 s; admit only if CPU stayed below 65 % for the whole 30 s low window (7 samples); stop admitting when CPU stayed above 85 % for the whole 15 s high window; RAM >= 4 GiB (WSL, from `/proc`), host RAM >= 4 GiB and host disk >= 20 GiB (Windows adapter); pg workers idle 0 / default 2 / max 3; one heavy build; `maximum_local_agents` (2) = `local_agent_limit`. The file is **never modified**; a copy goes to `/var/backups/hasm-sdk/<time>/`. An existing `broker.json` is never overwritten (backup + `broker.json.new` + a report of differences).
2. **Console**: copies `hasm_console_v06.py` to `hasm_console_v06.py.bak-<time>` (v06 itself untouched) and installs `hasm_console_v07.py` beside it.
3. **WSL, as root** (`install-wsl.sh`): a root-owned hash-pinned release under `/opt/hasm-sdk/releases/<hash>` (`SHA256SUMS`, `adapters.manifest.json`, `current` symlink, previous release kept); accounts `hasm-broker` (uid 59870, nologin; owns the broker state and runs the listener) and `hasm-pgtest` (uid 59871, the unprivileged test user), group `hasm-sdk` (the worker user is added: log in again); configs `/etc/hasm-sdk/broker.json` and `/etc/hasm-sdk/pg-boundary.json` (root-owned, `local_workers_enabled=false`); the **adapter pins** (file + sha256) are written from the release manifest.
4. **Adapters**: the two PowerShell adapters are copied to `<Target>\adapters` only if they match the release manifest, the folder gets an owner-only ACL (current user, SYSTEM, Administrators) and the ACL is verified. The broker never executes these copies (see H3 in the design): it reads the release copy, verifies its sha256 before **every** spawn and hands PowerShell exactly those bytes (`-EncodedCommand`). `/mnt/c` is untrusted input everywhere.

## Validate (one command)
`Validate-HasmLocalSdk.ps1` checks the Windows copies (hashes, ACL, v06 backup) and runs `scripts/ops/local-sdk-validate.sh --profile windows-wsl-kit` as root in WSL, which stores `/var/lib/hasm-sdk/validation-summary.json`. Gates: verifier, broker, kit (policy/adapters/ctl/task/drain), install, boundary, admission and console tests, the end-to-end dry run, the mutation spot checks (7 mutants), `kit_install`, `kit_policy` (the installed config equals the owner policy), `kit_lock_conformance` and `kit_sampler_conformance` (the real adapters, exactly as the broker spawns them). Statuses are honest: **a skipped suite is NOT_VERIFIED (FAIL in the kit profile), `overall` is PASS only if every required gate is PASS**. `hasm_local_validate.py` is run only as an evidence step if present and can never make a gate pass. Always NOT_VERIFIED: the activation gates, `console_v06_parity_on_windows`.

## Activate
`Activate-HasmLocalSdk.ps1 -ConfirmActivation` runs `local-sdk-ctl activate --confirm-activation` as root. It refuses (exit 17, nothing changed) without the flag, without a validation summary of the `windows-wsl-kit` profile, when any non-activation gate is not PASS, when the summary is older than 24 hours or was produced with workers enabled. On success it backs up `broker.json`, sets `local_workers_enabled=true` and journals an `activation` event. `Deactivate` sets it back (idempotent); `-Rollback` restores a backup and never leaves workers enabled.

## Use
`Start-HasmLocalSdk.ps1` refuses unless the broker reports `workers_enabled`, starts the service (`local-sdk-ctl serve` as root: the admission listener as `hasm-broker` plus the PostgreSQL queue drain) and opens `hasm_console_v07.py --worker --slot 1`. The worker side is `local-sdk-task` (inside WSL as the worker uid): `fetch`, `validate`, `claim`, `brief`, `checkpoint`, `complete`, `pg-run`, `status`, `pause`, `resume`, `session`. JSON fields are documented in the design (section 5d). First delegated task: below.

### Network for builds (least privilege)
Dependency RESTORE is the only step with network: `dotnet restore` runs as the unprivileged uid **outside** the private namespace with a scrubbed environment (no root variables, no credentials; verified by a test that dumps the environment as that uid) and, if `restore_proxy` is set in `pg-boundary.json`, only through that allow-list proxy. Hosts to allow (NOT VERIFIED against a real restore): `api.nuget.org` (V3 index and package download) and the NuGet CDN it redirects to (`*.nuget.org`, `globalcdn.nuget.org`); npm is not used by this wrapper (if a UI build is ever added: `registry.npmjs.org`). BUILD and TEST run afterwards inside the private network namespace together with the cluster, with no external network.

## First delegated task: LS-001 (exact steps, Cloud issues the real reservation)
Local sharded PostgreSQL validation of the exact head of a branch; product code read-only; allowed files only `docs/evidence/ls-001/**`; 2 pg workers. Template `docs/local-sdk/examples/LS-001.reservation.json` (placeholders `@BASE_SHA_40_HEX@`, `@ISSUED_AT@`, `@CLAIM_DEADLINE@`, `@EXPIRES_AT@`, `@ISSUED_AT_COMPACT@`, `@4HEX@`, `@CLOUD_SESSION@`; a filled fake example is `LS-001.reservation.filled-example.json`, both tested with `node scripts/ops/local-sdk-verify.js validate --authoring`).
1. Cloud lead fills the placeholders (reservation id timestamp = `issued_at`), commits the reservation to `local-sdk-coordination` with the attestation, and tells the owner the id.
2. Owner (once per branch): create the worktree under `/var/lib/hasm-sdk/workers/ls-001` at `base_sha` on branch `local/LS-001-pg-validation`; create the pinned base: `sudo node /opt/hasm-sdk/current/scripts/ops/local-sdk/pg-boundary/admin.js prepare-base --repo <root-owned clone> --base-sha <sha>`; **review the printed hashes** (the pin file is the trust anchor).
3. Owner: `local-sdk-task fetch --repo <clone> --out ~/.hasm-sdk/inbox`; place the trusted lock facts as `/var/lib/hasm-sdk/state/inbox/<id>.facts.json` and reserve it with the broker (`local-sdk-broker --config /etc/hasm-sdk/broker.json reserve --reservation <file> --facts <facts>`).
4. Owner: `Start-HasmLocalSdk.ps1 -Slot 1` with `--reservation <file>` (the console claims it, registers the slot, fetches the brief). The agent works, every commit carries `Local-SDK-Fence: <id>:<token>`; tests only via `local-sdk-task pg-run --reservation-id <id> --shard pg-shard-1` (the root drain runs the boundary).
5. Checkpoints every 25 minutes (automatic) and on exit; post the `[LOCAL-SYNC]` text from `C:\HASM\AgentSDK\sync\` to the coordination thread. Cloud verifies with `local-sdk-verify.js verify-push`.

## v06 behaviour parity table (v07 vs `scripts/ops/local-sdk/console/baseline/hasm_console_v06.py`)
| v06 behaviour | covered by |
|---|---|
| `--check` JSON fields, no key printed, `api_request_sent` false | `test_console_v07.Args.test_check_json_parity_with_v06_fields` |
| optional explicit `--budget`, finite and positive, omitted by default | `Args.test_budget_stays_optional_and_validated`; `Session.test_full_worker_session` (no `max_budget_usd`) |
| `/status /cost /queue /clear /interrupt /exit`, queue max 10, `[RESULT n ...]` | `Session.test_full_worker_session`, `Static.test_diff_against_v06_is_limited_to_documented_hunks` (lines kept) |
| interrupt: waits for the result, marks INTERRUPTED (owner request) | `Session.test_interrupt_semantics_unchanged_and_deregistration` |
| fault handling (ERROR/STOPPED), clean shutdown | `Session.test_fault_deregisters_and_checkpoints`, `test_eof_while_idle_closes_cleanly` |
| EOF / Ctrl-C handling, colored prompt, 0.5 s toolbar, patch_stdout | toolbar string rendered in `test_full_worker_session`; terminal rendering on Windows **NOT VERIFIED** |
| no lead-lock access | `Static.test_no_lock_state_access_in_v07` |
| no key in output/log/state/child env | `Session.test_api_key_never_printed_logged_or_passed` |
| worker mode fails closed (disabled, no reservation, slot mismatch, invalid, admission refused) | `Fail.*` |
| path hook denies writes outside `allowed_files` (verifier) | `Hook.test_path_policy_uses_the_verifier`, `test_bash_allow_list` |
| `--pilot` isolated tool-free streaming pilot | unchanged code (the pilot path still uses `deny_tool`); exercised only indirectly: **real SDK/API NOT VERIFIED** |

## Rollback and uninstall (nothing is deleted by default)
Adapters: copy back from `<Target>\backup\<time>`; console: v06 and `hasm_console_v06.py.bak-<time>` are untouched; config: `Deactivate-HasmLocalSdk.ps1 -Rollback`; release: `ln -sfn <previous release from /var/backups/hasm-sdk/previous-release-*.txt> /opt/hasm-sdk/current`. Full removal (manual, root, only on the owner's decision): `/opt/hasm-sdk`, `/etc/hasm-sdk`, `/var/lib/hasm-sdk`, the users `hasm-broker`, `hasm-pgtest` and the group `hasm-sdk`, `<Target>\adapters`.

## NOT VERIFIED (state exactly this)
Windows: every PowerShell script and adapter executing, the named mutex (acquire, contention, release, abandoned recovery) and the Windows sampler through the production adapters, ACLs, WSL interop with `--exec`, `-EncodedCommand` stdin behaviour, the console on a Windows terminal, v06 parity. WSL/real: PostgreSQL through the boundary with real dotnet test (only a fake-cluster namespace test and `dotnet --version` run here), the NuGet restore hosts, host sleep, the real Claude Agent SDK and API, the UNC worktree path for the SDK `cwd`, GitHub-side attestation facts. `Test-HasmLocalSdkWindows.ps1` is the single command that proves the Windows items on the owner's machine.
