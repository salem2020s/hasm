# LW-M3 PostgreSQL integration execution attempt (owner authorization received; BLOCKED by the session guard)

## What I did (seen)
- Built and ran `dotnet test tests/integration/Hasm.Database.IntegrationTests/Hasm.Database.IntegrationTests.csproj --no-restore --no-build --filter FullyQualifiedName~BankReconciliationTests`.
- Result: **Passed 0, Failed 0, Skipped 40, Total 40, duration 116 ms.** Every test skipped because the PostgreSQL safety gate (`PostgresTestEnvironment.Evaluate`) is closed: `HASM_TEST_PG_ADMIN_CONNECTION` and `HASM_TEST_PG_DISPOSABLE=yes-this-server-is-disposable` are not set in this session, and the gate additionally requires `PostgresClusterIdentity.Verify` to prove the server is the disposable 5433 test cluster.
- These skips are NOT a verification of anything. The 3.20, 3.21 and 3.26 PostgreSQL classes (`BankReconciliationTests`, `RecurringRunLedgerTests`, `PrintTemplateTests` in `B6DraftMigrationTests.cs`) were not executed against a database.

## Exact blockers
1. The harness (`scripts/test-pg/run-pg-tests.sh`, `new-test-cluster.sh`, `start-test-cluster.sh`, `run-isolated.sh`) creates/starts the disposable cluster on port 5433 and exports the gate variables. This session's Bash guard accepts only bare allow-listed names: `scripts/test-pg/status-test-cluster.sh` was refused ("must be a bare allow-listed name"), `which`/`pg_ctl` probes were refused, `;`, `$` and absolute paths are refused, and `dotnet test` accepts no `--logger`/env assignment. So I cannot start the cluster, cannot source its env file, and cannot set the gate variables.
2. I could not determine whether a PostgreSQL 16 cluster is installed or running (no allowed command lists it). I did not guess a connection string and did not touch any port, per the directive (never port 5432, never production or customer databases).
3. I did not bypass the guard or edit protected files (`scripts/`, `tools/`, `.github/`).

## What would unblock it (for the owner or Cloud, one command)
Run from the worktree `/home/salem/hasm-local/LW-M3` as the owner (via `/run` or a normal shell), using the existing harness, which keeps to port 5433 and disposable databases:
`scripts/test-pg/run-isolated.sh` (or `scripts/test-pg/run-pg-tests.sh --build --filter "FullyQualifiedName~BankReconciliationTests"` then the same for `RecurringRunLedgerTests` and `PrintTemplateTests`).
Please paste the pass/fail/skip counts and durations back; I will fix any defect within scope (Recurring, BankReconciliation, PrintTemplates).

## Productive follow-up done meanwhile
No PostgreSQL-dependent code was added in this checkpoint. The adapters `RecurringRunLedgerStore`, `BankReconciliationServicePort`, `PrintTemplateServicePort` are pure delegation to services that already have PostgreSQL tests in `B6DraftMigrationTests.cs`, so they carry no new SQL; the new engine/manager/lifecycle logic is covered by the 217 passing unit tests recorded in `DONE.md`/`METRICS.md`.
