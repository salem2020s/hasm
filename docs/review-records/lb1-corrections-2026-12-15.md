# LB-1 corrections (Cloud direct, branch `claude/lb1-corrections`, base 1a8bf72c27b10d50e98a357971984739d6d908f4)

Source: `docs/review-records/lb1-local-delivery-review-2026-12-15.md`. STATUS: SOURCE EDITS ONLY. By the owner-priority instruction (the consolidated PostgreSQL validation run was building) NO dotnet build or test was run for these changes, so nothing here is compiled or tested, and no mutation proof was executed. The independent delta review must treat every row as UNVERIFIED until the build, the `FullyQualifiedName~Update` tests and the full `Hasm.Infrastructure.Tests` run are recorded below. No PostgreSQL test was run (policy). This record is not an approval.

| Finding | Change | Test (written, NOT RUN) | Mutation proof |
|---|---|---|---|
| H-1 | `IUpdateTrialMigrator` (database-explicit port); `RunAsync` reads the applied names of every live target before the first copy and after the last drop, refuses `trial_touched_live` | `A_migrator_that_touches_a_live_database_is_refused_trial_touched_live` (test double touching live); existing trial tests now assert live applied names unchanged | PENDING (remove the before/after comparison; expect that test to fail) |
| H-2 | `GuardRequired` plus `ReadOnly` allow-list replace the 9-name list; `provision-company` removed | `Every_Program_cs_command_is_classified_exactly_once_...` parses every `case "<cmd>"` label of Program.cs (read-only) and asserts equality; offline check of the current 65 labels against the two lists matched exactly | PENDING (drop one name from a list; expect failure) |
| M-1 | finally drops only when the copier returned or the copy carries this update's mark; else finding `trial_copy_not_owned` | `A_database_that_appears_after_the_check_...`, `A_copy_that_completed_is_dropped_even_when_the_ownership_mark_fails` | PENDING |
| M-2 | trial step compensation and `update-release` sweep owned `hupdt` copies (`SweepOwnedTrialCopiesAsync`); residual (crash before the mark) documented in PHASE-4.4 and the step comment | `The_sweep_drops_only_owned_...`, `The_compensation_of_the_step_sweeps_...`, `Release_checks_the_archive_name_BEFORE_dropping_anything_and_sweeps_only_owned_trial_copies` | PENDING |
| M-3 | false comment fixed; `UpdateWindowLockHolder.EnsureHeldForAsync` called by `update-rollback` and `update-resume` before the engine (via `UpdateApplyPorts.WindowLocks`, released in finally) | `A_rollback_in_a_new_process_takes_the_four_window_locks_BEFORE_compensating` (Held == 4 inside compensation), busy and not-open cases | PENDING |
| M-4 | `IsOpen` fails closed `update_state_unreadable` (path is not a directory, or enumeration fails) | `A_state_path_that_is_not_a_readable_directory_fails_closed_...` (a file as state path; a mode-000 test is not meaningful as root) | PENDING |
| M-5 | trial runs `UpdateTrialSchemaGate` and audit-verify (`IUpdateTrialProofs`) on each copy; codes `trial_schema_gate`, `trial_audit_verify` | `The_schema_gate_and_audit_verify_run_on_every_trial_copy_and_their_failures_are_findings` | PENDING |
| M-6 | lead decision recorded in PHASE-4.4 and REQUEST-004 (authoritative repeat after quiesce) | n/a (decision) | n/a |
| M-7 | lead decision recorded in PHASE-4.4 and REQUEST-002 (backup inside the held BackupRun session) | n/a (decision) | n/a |
| L-1 | `[PostgresRoleFact]` on the 4 PostgreSQL tests, adapted to the new port signatures (trial database used for the connection) | not run (PostgreSQL) | n/a |
| L-2 | direct all-or-nothing test | `Acquire_is_all_or_nothing_a_busy_third_lock_...` | PENDING (remove the catch-release; expect failure) |
| L-3 | `Decide` unit tests per journal state | `UpdateForwardResumeDecideTests` | PENDING (ambiguous branch -> null; expect failure) |
| L-4 | recorded: operator binding is Cloud's at dispatch (REQUEST-007) | n/a | n/a |
| L-5 | archive check first; `UpdateReleased` audit before the journal rename (a duplicate on re-run accepted, a lost event not) | covered by the release test above | PENDING |
| L-6 | recorded in PHASE-4.4 | n/a | n/a |
| L-7 | recorded in PHASE-4.4 (needs a cluster role-name port, Cloud adapter) | n/a | n/a |

New public surface: `IUpdateTrialMigrator`, `IUpdateTrialProofs`, `UpdateTrialSchemaGate`, `UpdateTrialMigration.SweepOwnedTrialCopiesAsync`, `UpdateApplyPorts.WindowLocks` (optional last parameter). `UpdateTrialMigration.RunAsync` and `UpdateTrialSteps.Trial` signatures changed (no caller outside the tests). Out of scope and untouched: Program.cs, ApprovalRouting, Backup/*, CompanyDatabase/*, protected files, OfflineDrafts/Source.
