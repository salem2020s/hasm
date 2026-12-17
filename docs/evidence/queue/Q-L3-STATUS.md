# Q-L3 STATUS

| Field | Value |
|---|---|
| Work item | Q-L3 (T-LNX-001..006 local half, LW-V3 Linux carry-forward) |
| Implementation owner | Claude Local (CLI) |
| Responsible | Local lead (no subagent) |
| Working branch | local/q-l3-linux-validation |
| Starting commit | 9251c12a212f1858dffc96963adb0c34e17c9a7a (origin/feature/batch-1-2-cloud) |
| Functional scope | run both Linux shell suites and the C# Linux pins on WSL2; carry forward ONLY scripts/linux, deploy/linux, docs/runbooks/linux from origin/local/LW-V3 @ 9ac163e7b; package build; non-root layout install; check scripts; real API + health smoke only through a sanctioned entry; fix defects in the reserved Linux files with pins; runbook update; evidence |
| Shared-file reservations | deploy/linux/*, scripts/linux/*, docs/runbooks/linux/*, tests/unit/Hasm.Infrastructure.Tests/Lw20/*Linux* (Q-L3 only). Overlap notice for Cloud: repo-hygiene HYG2-RECOVERY-CANDIDATES row 1 plans a Cloud selective recovery of local/LW-V3 including these Linux files; Q-L3 owns that Linux carry-forward per queue row Q-L3 (two files were still missing on the integration head: install-layout.sh integrity check, hasm-backup.service Wants=; the other LW-V3 Linux changes are already on the integration head). Cloud: do not re-apply the Linux part of row 1. The row-1 backend file Recurring/Scheduler/RecurringScheduler.cs falls inside Q-L2's boundary and is OLDER than the integration head (it would remove TickAsync): not taken by Q-L3 |
| Start time (UTC) | 2026-12-16T23:55Z (first edit); claim published 2026-12-17T00:14:36Z (claim rule received mid-run) |
| Status | ACTIVE |
| Last pushed SHA | see git log of this branch |

## Executed so far (WSL2 Ubuntu 24.04.5, kernel 6.18.58.1-microsoft-standard-WSL2, user salem uid 1000; NOT a server host)
* `bash scripts/linux/tests/test-linux-package.sh`: exit 0, passed=44 failed=0 (expected 44) — log q-l3/test-linux-package.log
* `bash scripts/linux/tests/V3-health-smoke-test.sh`: exit 0, passed=39 failed=0 (expected 39) — log q-l3/V3-health-smoke-test.log
* `systemd-analyze verify` on the 5 unit/timer files: exit 0 each, no warnings — q-l3/systemd-analyze-verify.log
* `dotnet test tests/unit/Hasm.Infrastructure.Tests --no-restore --filter Lw20.LinuxDeploymentFilesTests|V3LinuxBackupUnitsPinTests|V3LinuxTlsEdgeNegativeTests` (after offline restore from the local cache): Passed 42, Failed 0, Skipped 0
* Package build: in progress
