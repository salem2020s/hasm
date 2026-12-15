# HASM on a Linux server: install runbook (DRAFT, LW-M20 M-E/M-F)

**Status: DRAFT. NOT VERIFIED on a real Linux server.** Nothing here was executed on Linux; the templates were checked only as text (`tests/unit/Hasm.Infrastructure.Tests/Lw20/LinuxDeploymentFilesTests.cs`) and, when the owner runs it, by `bash scripts/linux/tests/test-linux-package.sh` (NOT RUN by Local: the console accepts no `bash` command other than the PostgreSQL entry). Real validation is T-LNX-006 (owner or Cloud, bound to the head SHA). Scope per Q-LNX-001/002: Linux backend plus an EXTERNAL PostgreSQL server; RHEL-compatible distributions only after actual validation. No support claim is made.

Upgrade and rollback (M-G) are NOT part of this runbook: they wait for the update contract (UPD-002).

## 1. Layout
| Path | Content | Owner, mode |
|---|---|---|
| `/opt/hasm/api`, `/opt/hasm/admin` | published binaries (read only for the service) | root, 0755 |
| `/etc/hasm/api.env`, `/etc/hasm/admin.env` | settings and secrets (from `deploy/linux/*.env.example`) | root:hasm, 0640 |
| `/etc/hasm/tls` | PostgreSQL CA file, edge certificate and key | root:hasm, 0750 |
| `/var/lib/hasm/{attachments,company-credentials,audit-checkpoints,keys/...}` | service data and key directories | hasm, 0700 |
| `/var/log/hasm` | log directory (the unit logs to the journal; this is for files written by tools) | hasm, 0750 |
| `/srv/hasm-backups` | backup root | hasm, 0700 |

The directories and modes are created by `deploy/linux/hasm-tmpfiles.conf` (installed as `/etc/tmpfiles.d/hasm.conf`).

## 2. Steps (operator)
1. On a build machine: `dotnet restore src/backend/Hasm.slnx`, then `bash scripts/linux/build-package.sh --out <new dir> --version <label>`; copy the archive and its `.sha256` to the server and verify the checksum.
2. Verify the archive checksum (`sha256sum -c`, using the `.sha256` obtained through a separate trusted channel) BEFORE extracting. Extract into a NEW, EMPTY directory that is owned by root and mode 0700 (for example under `/root` or `/var/lib/hasm-install`), never into `/tmp`, a home directory or any location another account can write: `tar -xzf <archive> -C <that dir> --no-same-owner --no-same-permissions`. Do not extract as an unprivileged user and then run the installer as root. The integrity check and the later copy are two separate steps (time-of-check/time-of-use): anyone able to write inside the extracted directory between them could swap a file after it was verified. The root-owned 0700 directory is what closes that window; the manifest check alone does not. Run the installer from that directory only, and do not leave it mounted or shared.
   Then run `sudo bash scripts/linux/install-layout.sh --package <extracted dir> --dry-run`, read the plan, then run it without `--dry-run`. It never starts a service and never overwrites a real env file. Before any other step (also in `--dry-run`) it validates the package against `SHA256SUMS` and exits with code 4, changing nothing, on: a missing, empty or malformed manifest; a file missing from or extra to the manifest; a checksum mismatch; a duplicate entry; a path with `..` or not starting `./`; a symlink or special file; a file name containing a newline or a backslash (build-package.sh refuses such names at build time too). The manifest is built NUL-safe and sorted (`LC_ALL=C`), so names with spaces are handled.
   **Limit:** `SHA256SUMS` travels inside the package and is not signed, so this check detects damage and accidental modification only; it is NOT proof of who built the package. Authenticity needs the archive `.sha256` (step 1) obtained through a separate trusted channel, and a real signature process is not yet part of this package.
3. Create `/etc/hasm/api.env` and `/etc/hasm/admin.env` from the examples; fill every `<placeholder>`. Keep `Hasm__Database__SslMode=VerifyFull`; copy the PostgreSQL CA to `/etc/hasm/tls/postgres-ca.pem`. The privileged database account appears only in `admin.env`.
4. `bash /opt/hasm/scripts/linux/check-postgres.sh` (read only; wraps `Hasm.Admin postgres-preflight`; refuses a non-validating TLS mode).
5. Initialise the system database and companies with `Hasm.Admin` (docs/DEVELOPMENT.md, "System database" and the company commands).
6. TLS edge: install `deploy/linux/nginx-hasm.conf.template` (replace the placeholders), certificates from the operator's own CA process. The proxy sets (not appends) `X-Forwarded-For` and must be the only way to the API; Kestrel listens on `127.0.0.1:5000` only. Firewall the PostgreSQL and API ports accordingly.
7. `systemctl enable --now hasm-api.service hasm-backup.timer hasm-backup-status.timer`; check `curl -fsS http://127.0.0.1:5000/api/v1/health/ready`.

## 3. Backups and monitoring (T-LNX-004)
`hasm-backup.timer` runs `Hasm.Admin backup-run /srv/hasm-backups` nightly at 02:17 (persistent). `hasm-backup-status.timer` runs `backup-status` hourly; a non-zero exit (1 failed, missing or stale; 8 partial) fails the unit: wire your monitoring to unit failure. Retention deletion is an owner decision and is not automated. After the first run, run the restore drill of `docs/evidence/lw-batch1/lw-m20/T-QA-006-DRILLS.md` (Cloud's real run).

## 4. Known limits
- Units, timers and nginx template are drafts; `systemd-analyze verify` and `nginx -t` have NOT been run.
- Log rotation of files under `/var/log/hasm` is not configured (the API logs to the journal).
- Firewall, SELinux or AppArmor profiles, and certificate renewal are the operator's.
