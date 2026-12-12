# Local SDK installation (Windows + WSL): ONE install command, ONE validation command

Design: `docs/LOCAL-SDK-EXECUTION-DESIGN.md`. Nothing here activates workers: `local_workers_enabled` is `false` after installation and stays so until the owner records activation. The PowerShell parts could not be executed in the Cloud environment: they are **NOT VERIFIED on Windows** (only static checks and the WSL side were tested on Linux).

## Install (from the repository checkout, in PowerShell on Windows)
```
powershell -ExecutionPolicy Bypass -File scripts\ops\local-sdk\install\Install-HasmLocalSdk.ps1
```
Optional: `-Target C:\HASM\AgentSDK` (default), `-Distro <name>`, `-Source <checkout>`, `-WhatIf`. What it does:
1. Copies the two protocol adapters (`adapters\hasm-mutex-adapter.ps1`, `adapters\hasm-sampler-adapter.ps1`) to `<Target>\adapters`. A file that differs from the previously installed one is never overwritten: it is backed up to `<Target>\backup\<UTC time>` and the new version is written as `<name>.new`. The owner's existing kit files are only read.
2. Calls, as root inside WSL, `scripts/ops/local-sdk/install/install-wsl.sh` which: installs a root-owned, hash-pinned release under `/opt/hasm-sdk/releases/<hash>` (`SHA256SUMS`, `current` symlink; the previous release stays for rollback); creates `/etc/hasm-sdk/broker.json` (policy defaults: pg workers 0 idle / default 2 / max 3, CPU 65 % / 85 %, RAM 4 GiB, `local_agent_limit` 2, `local_workers_enabled` false) and `/etc/hasm-sdk/pg-boundary.json` only if they do not exist (an existing file is kept; the defaults go to `<file>.new` and the old file is backed up under `/var/backups/hasm-sdk/<time>`); creates the unprivileged test user (fixed uid/gid 59871, no login shell, no home, no sudo) through `pg-boundary/admin.js ensure-user`.
3. The mutex name and helper wiring come from the owner's kit: top-level `*.json` files in `C:\HASM\AgentSDK` are read (keys such as `mutexName`, `mutexHelper`, `preflight`, case-insensitive, nested allowed); if none is found the default `Global\HASM-AgentSDK-BuildLock` is used. The kit's sampler or preflight script is passed to the sampler adapter (`-KitSampler`); it must emit the protocol v1 field names (`cpu_pct`, `ram_available_gib`, `pressure`, `host`) or the adapter fails closed. Nothing of the kit is re-implemented; the adapters only translate to the JSON line protocol.
The installer never grants root to workers and never edits `CLAUDE.md`, `.github` or `tools/verify`. First PostgreSQL pins are created separately by a human: `sudo node /opt/hasm-sdk/current/scripts/ops/local-sdk/pg-boundary/admin.js prepare-base --config /etc/hasm-sdk/pg-boundary.json --repo <root-owned clone> --base-sha <sha>`; review the printed hashes before enabling anything.

## Validate
```
powershell -ExecutionPolicy Bypass -File scripts\ops\local-sdk\install\Validate-HasmLocalSdk.ps1
```
It runs `scripts/ops/local-sdk-validate.sh --profile windows-wsl-kit` inside WSL, prints the JSON summary (`hasm-local-sdk-validation/1`) and a short table, and exits 0 only if every non-activation gate passes (tests, end-to-end dry run, mutation spot checks, installed release hash check, lock and sampler protocol conformance against the REAL configured helpers). `activation_gates` (Windows mutex provider, real sampler, wrapper on this machine, real PostgreSQL through the wrapper, owner activation) are always reported `NOT_VERIFIED`/false: the owner records them in `docs/LOCAL-SDK-QUEUE.md` section 12. On Linux CI: `bash scripts/ops/local-sdk-validate.sh --profile linux-ci`.

## Uninstall and rollback (documented, no destructive action by default)
- Adapters: copy the files from `<Target>\backup\<time>` back; delete `<name>.new` if unwanted.
- WSL release: `ln -sfn <previous release dir recorded in /var/backups/hasm-sdk/previous-release-*.txt> /opt/hasm-sdk/current`. Configs: restore `/var/backups/hasm-sdk/<time>/broker.json`.
- Full removal (manual, root, only when the owner decides): remove `/opt/hasm-sdk`, `/etc/hasm-sdk`, `/var/lib/hasm-sdk`, the user and group `hasm-pgtest`, and `<Target>\adapters`. The scripts never do this.
