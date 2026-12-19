# HASM operations guide (DRAFT, LW-V3 I05)

**Status: DRAFT.** Each chapter below states only what was read in the repository sources named in it. Anything about installation on a real server, licensing, updates or backup recovery on production is **external**: it needs native evidence and owner gates that do not exist yet, and is only labelled here. No credential, key, token or production password appears in this guide and none may be added. The Arabic edition `DRAFT-V3-OPERATIONS-AR.md` has the same chapters in the same order; its human Arabic review is **external** and not done.

## 1. Where the references live (linked, not repeated)
| Need | Reference |
|---|---|
| Every `Hasm.Admin` command, synopsis, exit codes | [../admin-guide/cli-reference.md](../admin-guide/cli-reference.md) (checked against the usage switch by `AdminCliReferenceConformanceTests`) |
| Administrator guide index and its rules | [../admin-guide/README.md](../admin-guide/README.md) |
| HTTP routes by group, permissions, error codes | [../api-reference/README.md](../api-reference/README.md), [../api-reference/CONVENTIONS.md](../api-reference/CONVENTIONS.md), [../api-reference/ROUTE-INDEX.md](../api-reference/ROUTE-INDEX.md), [../api-reference/error-codes.md](../api-reference/error-codes.md), [../api-reference/permissions.md](../api-reference/permissions.md) |
| Per-feature API contracts | `docs/api-contracts/` (listed in the API reference README) |
| Backup, scheduling, configuration | [../DEVELOPMENT.md](../DEVELOPMENT.md) (backup chapters) |
| Alerts and diagnostics | [../RUNBOOK-OPERATIONS-ALERTS-AND-DIAGNOSTICS.md](../RUNBOOK-OPERATIONS-ALERTS-AND-DIAGNOSTICS.md) |
| Key rotation and support bundle | [../RUNBOOK-KEY-ROTATION-AND-SUPPORT-BUNDLE.md](../RUNBOOK-KEY-ROTATION-AND-SUPPORT-BUNDLE.md) |
| Linux server layout and steps | [../runbooks/linux/INSTALL.md](../runbooks/linux/INSTALL.md) (DRAFT) |
| Administrator guides (backup and restore, audit, identity and approvals, updates, Linux operations, troubleshooting; each with an Arabic version) | [../admin-guide/README.md](../admin-guide/README.md) (DRAFT) |

## 2. The administration tool (CLI)
Source of truth: `src/backend/Hasm.Admin/Program.cs`, documented in the CLI reference above.
- `Hasm.Admin` is an explicit administrative tool; the API never starts it. It uses the privileged database account.
- Configuration comes only from environment variables (`Hasm__Database__*`). Secrets are given through environment variables or hidden prompts, never as arguments.
- Exit codes: 0 Ok, 1 Failed, 2 Usage, 3 BadConfig, 4 InProgress, 5 AdminExists, 6 AuditFailed, 7 AuditIncomplete, 8 PartialFailure, 9 ApprovalRequired.
- A command that nobody classified for independent approval is refused with exit 2.
- `postgres-preflight [--lang en or ar]` is read only: it checks configuration, reachability, version, TLS, privileges and the system database state, and changes nothing.
- Sensitive role grants need an approved request of the independent-approval framework (`approval-request`, `approval-show`, `approval-approve`); the approver must be a different, MFA-enrolled identity administrator. See the CLI reference for each command.

## 3. The HTTP API
Read [../api-reference/README.md](../api-reference/README.md) first.
- One file per route group; each route row names the permission and the error codes read from source.
- Status words: WIRED (reachable), GATED (answers a refusal such as 501 or a `*_not_enabled` code until a gate opens), INERT (code exists but is not mapped).
- The permission column is source reading, not machine-proven, except for the few routes the conformance test compares with their handler guards (see the API reference README).
- Shared behaviour (errors, paging, exports) is in CONVENTIONS.md and is not repeated per route.

## 4. Backups (source: docs/DEVELOPMENT.md; NOT verified on production)
- `backup-run <root>` writes one run into a new owner-only folder under the root.
- `backup-status <root> [--max-age-hours N]` is read only, needs no database settings and is meant for the monitor. Non-zero exit means: 1 failed, missing or stale; 8 partial, warnings or advisories (for example `recovery_untested`).
- Encrypted, signed sets are the default. If encryption is not configured the run is refused (`backup_encryption_not_configured`, exit 3).
- Unencrypted sets exist for development and test only, behind an explicit setting; `backup-status` then reports exit 8. Never use them in production.
- A recovery key is not production-ready until a `backup-recovery-test` on a real run has passed (as stated in DEVELOPMENT.md).
- **Not claimed:** that a restore on a production server works. The restore drill is a later, owner or Cloud run.

## 5. Linux server package (DRAFT; NOT verified on a real Linux host)
Source: `scripts/linux/*.sh`, `deploy/linux/*`, [../runbooks/linux/INSTALL.md](../runbooks/linux/INSTALL.md).
- The package build writes a sorted manifest `SHA256SUMS` over every file, with NUL-safe traversal, and refuses file names with a newline or a backslash and any symlink or special file.
- Extract the archive into a new, empty, root-owned 0700 directory (verify the archive checksum first); see docs/runbooks/linux/INSTALL.md step 2 for why (check-then-use gap between verification and copy).
- `V3-health-smoke.sh` checks liveness and readiness by exact JSON status. Its test suite was observed by the owner against a loopback stub server only (earlier 11-check version: passed=11 failed=0); this is not validation on a native host.
- `install-layout.sh` validates the package against that manifest before any other step (also with `--dry-run`) and exits with code 4 and changes nothing on: missing, empty or malformed manifest, missing or extra file, checksum mismatch, duplicate entry, unsafe path, symlink.
- **Limit:** the manifest is inside the package and unsigned, so it detects damage, not authorship. Authenticity needs the archive checksum from a separate trusted channel; no signature process exists yet.
- The installer never starts or enables a service and never overwrites a real environment file. The backup unit now declares `Wants=network-online.target` together with its existing `After=`.
- The shell test suite and the unit tests for these files were written but their runs are recorded in `docs/evidence/lw-v3/` (see NEEDS.md for what is still unrun).

## 6. Alerts, diagnostics, key rotation
Follow the two runbooks linked in chapter 1. They are the reference; this guide does not restate their steps.

## 7. Not included yet (external or draft)
| Topic | Why it is not a verified chapter |
|---|---|
| Installation on Windows, installer, licence activation and trial | needs the later installer and licensing gates and native Windows evidence |
| Updates and rollback | the update contract and a real upgrade run do not exist |
| Production backup recovery | needs a real restore drill |
| In-application help and screen-by-screen user guides | not verified against source in this pass |
| Arabic wording | human Arabic review is external |
