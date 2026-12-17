# Linux server operations (administrator guide, DRAFT)

Arabic version: [linux-operations.ar.md](linux-operations.ar.md)

**Status: DRAFT, written from source (Q-L12).** Every command, option, exit code, path and message below was read in `scripts/linux/*`, `deploy/linux/*` or `src/backend/Hasm.Admin/Program.cs` (cited by file and line). **NOT VERIFIED on a real Linux server.** The only execution evidence is the Q-L3 run on WSL2 (local evidence, not a server host) summarised in section 7. Scope per the runbook: Linux backend plus an EXTERNAL PostgreSQL server; no support claim for any distribution. Installer and licensing are outside this guide. No human review of the Arabic text is claimed.

**Installation is NOT repeated here.** Follow [../runbooks/linux/INSTALL.md](../runbooks/linux/INSTALL.md) (layout table, the seven operator steps, integrity limits, known limits). This guide covers what the administrator does after those steps. Upgrade and rollback of the server are not part of the runbook and not available (see [updates.md](updates.md)).

## 1. Layout and ownership
The paths, owners and modes are defined once, in the runbook section 1 and in `deploy/linux/hasm-tmpfiles.conf` (for example `/etc/hasm` root:hasm 0750, `/var/lib/hasm` and its subdirectories hasm 0700, `/srv/hasm-backups` hasm 0700). Settings live in `/etc/hasm/api.env` (backend, runtime database account) and `/etc/hasm/admin.env` (administrative tool, privileged account); both come from the `*.env.example` templates and `install-layout.sh` never overwrites a real file (`scripts/linux/install-layout.sh:5`, `:66-70`). Keep `Hasm__Database__SslMode=VerifyFull` (`deploy/linux/admin.env.example`).

`install-layout.sh` REPLACES `/opt/hasm/api` and `/opt/hasm/admin` with the package contents (`scripts/linux/install-layout.sh:55-57`). That is a file copy, not a documented upgrade procedure: it does not stop services, migrate databases or take a backup.

## 2. Services and timers
| Unit | What it does (from the unit file) |
|---|---|
| `hasm-api.service` | runs `/usr/bin/dotnet /opt/hasm/api/Hasm.Api.dll` as user `hasm`, listening on `http://127.0.0.1:5000` only, `Restart=on-failure` after 5 s, logs to the journal under `SyslogIdentifier=hasm-api`, may write only below `/var/lib/hasm` and `/var/log/hasm` |
| `hasm-backup.service` and `hasm-backup.timer` | `Hasm.Admin backup-run /srv/hasm-backups` as user `hasm` with `EnvironmentFile=/etc/hasm/admin.env`; the timer is `OnCalendar=*-*-* 02:17`, `Persistent=true` |
| `hasm-backup-status.service` and `hasm-backup-status.timer` | `Hasm.Admin backup-status /srv/hasm-backups --max-age-hours 26` hourly; a non-zero exit fails the unit |

Start them with the command of the runbook step 7: `systemctl enable --now hasm-api.service hasm-backup.timer hasm-backup-status.timer`. Reading the journal and `systemctl` status is ordinary systemd use and is not documented here beyond the identifier above. What the backup commands do and how to read their exit codes: [backup-restore.md](backup-restore.md) sections 4 and 5. Retention deletion is not automated (runbook section 3).

## 3. Check the database connection (read-only)
`bash /opt/hasm/scripts/linux/check-postgres.sh [--env-file /etc/hasm/admin.env] [--admin-dll /opt/hasm/admin/Hasm.Admin.dll] [--lang en|ar]` reads the env file itself (KEY=VALUE lines, never sourced or executed, values never printed), refuses a non-validating TLS mode (`Hasm__Database__SslMode` other than `VerifyFull` or `VerifyCA`) and `Hasm__Database__AllowInsecureTransport=true` with exit 3, then runs `Hasm.Admin postgres-preflight --lang <en|ar>` (`scripts/linux/check-postgres.sh:12-32`).
- Exit 2: wrong arguments or language. Exit 1: unreadable env file or missing admin assembly. Exit 3: refused TLS or invalid settings. Otherwise the exit code of `postgres-preflight`: 0 ready, 3 settings invalid, 1 another check failed (`Program.cs:23`, `:394-416`).
- It prints one `[status] id: message` line per check and `Result: ready (nothing was changed).` or `Result: NOT ready (nothing was changed).` In Arabic with `--lang ar` (`Program.cs:405-407`).

## 4. Check that the service is alive and ready
`bash /opt/hasm/scripts/linux/V3-health-smoke.sh [base-url] [--allow-remote]` (default `http://127.0.0.1:5000`) reads `GET /api/v1/health` (must be 200 with status `healthy`) and `GET /api/v1/health/ready` (200 with status `ready`; 503 means the database is not reachable). It sends no credential, prints only status words and never a response body; it needs `curl` and `python3`. A non-loopback target is refused unless `--allow-remote` is given (`scripts/linux/V3-health-smoke.sh:1-56`).

| Exit | Output | Meaning |
|---|---|---|
| 0 | `alive and ready` | liveness and readiness both as expected |
| 2 | `not alive (...)` or `unexpected readiness answer (...)` | transport failure or unexpected answer |
| 3 | `alive but not ready` | readiness answered 503 |
| 4 | `refused: ...` | usage refused (extra argument, malformed URL, port, non-loopback without `--allow-remote`) |

The same check the runbook step 7 gives is `curl -fsS http://127.0.0.1:5000/api/v1/health/ready`.

## 5. Reverse proxy
The nginx template `deploy/linux/nginx-hasm.conf.template` redirects port 80 to 443, terminates TLS (TLS 1.2 and 1.3), sets security headers, limits request bodies to 25 MB and proxies to `127.0.0.1:5000`, setting (not appending) `X-Forwarded-For`. The proxy must be the only way to the API; fill the placeholders and obtain certificates from your own process. The settings that make the API trust only the local proxy are `Hasm__ReverseProxy__Enabled=true` and `Hasm__ReverseProxy__KnownProxies__0/1` in `api.env.example`; set `Cors__AllowedOrigins__0` to the public origin. `nginx -t` has NOT been run on the template (nginx was not installed in the Q-L3 run).

## 6. Routine administration
Run `Hasm.Admin` commands as the operator with `dotnet /opt/hasm/admin/Hasm.Admin.dll <command>` and the settings of `admin.env` loaded. Which guide covers what:
| Task | Guide |
|---|---|
| backups, trial restore, recovery test, replication | [backup-restore.md](backup-restore.md) |
| audit verify, anchor, export, key age check | [audit-and-retention.md](audit-and-retention.md) |
| administrators, approvals, role grants, emergency account | [identity-and-approvals.md](identity-and-approvals.md) |
| package verify and pre-flight | [updates.md](updates.md) |
| failures and exit codes | [troubleshooting.md](troubleshooting.md) |
| support bundle and key rotation | [../RUNBOOK-KEY-ROTATION-AND-SUPPORT-BUNDLE.md](../RUNBOOK-KEY-ROTATION-AND-SUPPORT-BUNDLE.md) |

## 7. What was executed so far (Q-L3, WSL2 Ubuntu 24.04.5, unprivileged user; LOCAL EVIDENCE)
Copied from the runbook section 5 and `docs/evidence/queue/Q-L3-STATUS.md`; nothing was run again for this guide.
| Item | Result recorded by Q-L3 |
|---|---|
| Linux package suite `scripts/linux/tests/test-linux-package.sh` | passed=44 failed=0 |
| V3 health smoke suite `scripts/linux/tests/V3-health-smoke-test.sh` | passed=39 failed=0 |
| `systemd-analyze verify` on the five units and timers | exit 0, no warnings |
| Package build and checksums | exit 0; 148 manifest entries; checksums OK |
| `install-layout.sh --dry-run` as non-root | real package exit 0; seven tamper cases each exit 4 |
| `check-postgres.sh` fail-closed paths | exit 3 for disabled TLS and insecure transport and for empty settings |
| Real install as root; `check-postgres.sh` against a real server; real API with the smoke script; `nginx -t` | NOT RUN / NOT VERIFIED |

## 8. Step-to-source checklist
| # | Step | Command or file | Source |
|---|---|---|---|
| 1 | Install | runbook steps 1 to 7 | `docs/runbooks/linux/INSTALL.md` section 2 |
| 2 | Layout dry run | `sudo bash install-layout.sh --package <dir> --dry-run` | `scripts/linux/install-layout.sh:1-76` |
| 3 | Settings templates | `/etc/hasm/api.env`, `/etc/hasm/admin.env` | `deploy/linux/api.env.example`, `deploy/linux/admin.env.example` |
| 4 | Start services | `systemctl enable --now hasm-api.service hasm-backup.timer hasm-backup-status.timer` | `docs/runbooks/linux/INSTALL.md` step 7; `scripts/linux/install-layout.sh:73-76` |
| 5 | Check database | `bash check-postgres.sh [...]` | `scripts/linux/check-postgres.sh:12-32`, `Program.cs:394-416` |
| 6 | Check health | `bash V3-health-smoke.sh [url] [--allow-remote]` | `scripts/linux/V3-health-smoke.sh:1-56` |
| 7 | Nightly backup and hourly status | the two timers | `deploy/linux/hasm-backup.timer:6`, `deploy/linux/hasm-backup-status.timer:6` |
| 8 | Reverse proxy | nginx template | `deploy/linux/nginx-hasm.conf.template` |

## 9. Not claimed
- Anything on a real Linux server, any RHEL-compatible distribution, SELinux or AppArmor, firewall rules, certificate renewal and log rotation (the runbook lists these as the operator's or not configured).
- Server upgrade, rollback and the installer; the Windows service layout.
- That `Hasm.Admin` timers succeed unattended: the nightly backup needs the key and signing settings of [backup-restore.md](backup-restore.md) section 3, which `install-layout.sh` does not create.
