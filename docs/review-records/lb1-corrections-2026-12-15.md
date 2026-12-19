# LB-1 corrections (Cloud direct, branch `claude/lb1-corrections`, base 1a8bf72c27b10d50e98a357971984739d6d908f4)

Source: `docs/review-records/lb1-local-delivery-review-2026-12-15.md`. STATUS: built and tested after the lead released the build hold (nice -n 19, -m:1). EXECUTED: `Hasm.Infrastructure.Tests` build (0 errors); `FullyQualifiedName~Update`: 282 passed, 0 failed, 0 skipped (before: 260 per the review; the first run had 1 failure, a fake copier that did not honour the copier contract of removing its own half copy, fixed in the test); full `Hasm.Infrastructure.Tests`: 6655 passed, 0 failed, 0 skipped; `Hasm.Database.IntegrationTests` BUILD only (0 errors, compile only); ci-guard passed. NOT RUN: every PostgreSQL fact (the 4 `UpdateTrialMigrationDatabaseTests` and all others; lead only via cloud-validate.sh); `Hasm.Admin`/`Hasm.Api` tests (no file of those projects changed). Note: the integration build ran concurrently with the full unit run (brief overlap of two heavy jobs). This record is not an approval.

| Finding | Change | Test (executed, passing) | Mutation proof |
|---|---|---|---|
| H-1 | `IUpdateTrialMigrator` (database-explicit port); `RunAsync` reads the applied names of every live target before the first copy and after the last drop, refuses `trial_touched_live` | `A_migrator_that_touches_a_live_database_is_refused_trial_touched_live` (test double touching live); existing trial tests now assert live applied names unchanged | EXECUTED: KILLED (1 failed) - mutation (remove the before/after comparison; expect that test to fail) |
| H-2 | `GuardRequired` plus `ReadOnly` allow-list replace the 9-name list; `provision-company` removed | `Every_Program_cs_command_is_classified_exactly_once_...` parses every `case "<cmd>"` label of Program.cs (read-only) and asserts equality; offline check of the current 65 labels against the two lists matched exactly | EXECUTED: KILLED (1 failed) - mutation (drop one name from a list; expect failure) |
| M-1 | finally drops only when the copier returned or the copy carries this update's mark; else finding `trial_copy_not_owned` | `A_database_that_appears_after_the_check_...`, `A_copy_that_completed_is_dropped_even_when_the_ownership_mark_fails` | EXECUTED: KILLED (1 failed) - mutation |
| M-2 | trial step compensation and `update-release` sweep owned `hupdt` copies (`SweepOwnedTrialCopiesAsync`); residual (crash before the mark) documented in PHASE-4.4 and the step comment | `The_sweep_drops_only_owned_...`, `The_compensation_of_the_step_sweeps_...`, `Release_checks_the_archive_name_BEFORE_dropping_anything_and_sweeps_only_owned_trial_copies` | EXECUTED: KILLED (3 failed) - mutation |
| M-3 | false comment fixed; `UpdateWindowLockHolder.EnsureHeldForAsync` called by `update-rollback` and `update-resume` before the engine (via `UpdateApplyPorts.WindowLocks`, released in finally) | `A_rollback_in_a_new_process_takes_the_four_window_locks_BEFORE_compensating` (Held == 4 inside compensation), busy and not-open cases | EXECUTED: KILLED (2 failed) - mutation |
| M-4 | `IsOpen` fails closed `update_state_unreadable` (path is not a directory, or enumeration fails) | `A_state_path_that_is_not_a_readable_directory_fails_closed_...` (a file as state path; a mode-000 test is not meaningful as root) | EXECUTED: KILLED (1 failed) - mutation |
| M-5 | trial runs `UpdateTrialSchemaGate` and audit-verify (`IUpdateTrialProofs`) on each copy; codes `trial_schema_gate`, `trial_audit_verify` | `The_schema_gate_and_audit_verify_run_on_every_trial_copy_and_their_failures_are_findings` | EXECUTED: KILLED (1 failed) - mutation |
| M-6 | lead decision recorded in PHASE-4.4 and REQUEST-004 (authoritative repeat after quiesce) | n/a (decision) | n/a |
| M-7 | lead decision recorded in PHASE-4.4 and REQUEST-002 (backup inside the held BackupRun session) | n/a (decision) | n/a |
| L-1 | `[PostgresRoleFact]` on the 4 PostgreSQL tests, adapted to the new port signatures (trial database used for the connection) | not run (PostgreSQL) | n/a |
| L-2 | direct all-or-nothing test | `Acquire_is_all_or_nothing_a_busy_third_lock_...` | EXECUTED: KILLED (2 failed) - mutation (remove the catch-release; expect failure) |
| L-3 | `Decide` unit tests per journal state | `UpdateForwardResumeDecideTests` | EXECUTED: KILLED (1 failed) - mutation (ambiguous branch -> null; expect failure) |
| L-4 | recorded: operator binding is Cloud's at dispatch (REQUEST-007) | n/a | n/a |
| L-5 | archive check first; `UpdateReleased` audit before the journal rename (a duplicate on re-run accepted, a lost event not) | covered by the release test above | EXECUTED: KILLED (1 failed; archive check removed) - mutation |
| L-6 | recorded in PHASE-4.4 | n/a | n/a |
| L-7 | recorded in PHASE-4.4 (needs a cluster role-name port, Cloud adapter) | n/a | n/a |

New public surface: `IUpdateTrialMigrator`, `IUpdateTrialProofs`, `UpdateTrialSchemaGate`, `UpdateTrialMigration.SweepOwnedTrialCopiesAsync`, `UpdateApplyPorts.WindowLocks` (optional last parameter). `UpdateTrialMigration.RunAsync` and `UpdateTrialSteps.Trial` signatures changed (no caller outside the tests). Out of scope and untouched: Program.cs, ApprovalRouting, Backup/*, CompanyDatabase/*, protected files, OfflineDrafts/Source.

Mutation method: one source mutation at a time (H-1 live comparison disabled; H-2 a command removed from GuardRequired; M-1 unconditional drop; M-2 sweep drop removed; M-3 EnsureHeld returns early; M-4 not-a-directory check removed; M-5 audit finding discarded; L-2 catch-release removed; L-3 ambiguous branch changed; L-5 archive check removed), rebuild, run the named class(es), restore; the tree was clean afterwards.

## Round 2: delta-review findings D-1..D-6 (branch `claude/lb1-corrections-2`, from 9499f17e)
Executed: build 0 errors; `FullyQualifiedName~Update` 288 passed, 0 failed, 0 skipped; full `Hasm.Infrastructure.Tests` 6661 passed, 0 failed, 0 skipped. NOT RUN: all PostgreSQL facts; integration project not rebuilt in this round (its source unchanged). Program.cs unchanged.

| Finding | Change | Test | Mutation (executed) |
|---|---|---|---|
| D-1 HIGH | classification from `AdminCommands` (82): `GuardRequired`, `ReadOnly` with reasons, `UpdateOwn`; `provision-company` guarded; case-label cross-check kept; REQUEST-001/PHASE-4.4 corrected | `D1_every_ApprovalRouting_AdminCommands_key_...` | remove provision-company: KILLED (1); remove audit-keygen (not a case label): KILLED (1) |
| D-2 MEDIUM | `EnsureForResumeAsync` fail closed without holder (`window_locks_unavailable`); `Plan()` builds lock steps from `WindowLocks` | `D2_the_forward_resume_command_...`, `D2_the_rollback_command_...`, `D2_rollback_and_resume_refuse_...` (through the real commands) | rollback call removed: KILLED (2); resume call removed: KILLED (2); no-holder throw removed: KILLED (1); Plan ignores holder: KILLED (3) |
| D-3 MEDIUM | `IsOpen` proves absence by listing the nearest existing ancestor; seam `IStateFileSystem` | `D3_an_inaccessible_state_directory_or_ancestor_...` (fake file system, no root dependence) | ancestor check removed: KILLED (1) |
| D-4 LOW | `update-preflight` guarded | pin test | removed from guarded: KILLED (1) |
| D-5 LOW | interface comment corrected; residual documented | `D5_a_half_copy_whose_own_cleanup_failed_...` | not-owned finding removed: KILLED (2) |
| D-6 LOW | null live journal refused `trial_live_unreadable`; scope documented | `D6_an_unreadable_live_journal_...` | null check disabled: KILLED (1) |

## Round 3: delta-2 findings E-1..E-5 (branch `claude/lb1-corrections-3`, from a3bb9f16)
Executed: build 0 errors; `FullyQualifiedName~Update` 290 passed, 0 failed, 0 skipped; full `Hasm.Infrastructure.Tests` 6663 passed, 0 failed, 0 skipped. NOT RUN: PostgreSQL facts; integration build (unchanged source). Program.cs unchanged.

| Finding | Change | Test | Mutation (executed) |
|---|---|---|---|
| E-1 HIGH | `backup-retention-plan` moved to `GuardRequired` (writes audit 2014 and the checkpoint, no retention lock). All 21 `ReadOnly` entries re-audited against the dispatch code (grep of every audit/DB write path plus reading each handler): no other audit append, checkpoint write, DB write or key-material write found | D1 test asserts it is guarded and not read-only | removed from guarded: KILLED (1); added to ReadOnly: KILLED (1) |
| E-2 LOW | exact reasons for audit-readiness (checkpoint dir created when absent, probe file), identity-audit-report --out, encryption-key-retirement-report --json, audit-export; kept exempt (no database, audit or installation/update state) | n/a (text) | n/a |
| E-3 LOW | pin test: the readiness item may be removed only when `CreateAsync` requires the holder; documented in REQUEST-002 | `E3_...` | item removed: KILLED (1) |
| E-4 LOW | no existing ancestor -> `update_state_unreadable` | `E4_...` | reverted to return false: KILLED (1) |
| E-5 LOW | classification of update-resume/commit/release noted in REQUEST-007 | n/a | n/a |

## Round 4: delta-3 follow-ups F-1..F-4 (branch `claude/lb1-followups`, from origin/feature/batch-1-2-cloud @ 69ea478a)
| Finding | Acceptance criterion | Change | Test | Mutation (executed) |
|---|---|---|---|---|
| F-1 LOW | the E-3 pin must reject a nullable or defaulted holder parameter | predicate `IsRequiredNonNullableHolder` (no default AND `NullabilityInfoContext` `WriteState == NotNull`) used by the E-3 pin | `F1_the_holder_requirement_predicate_...` (required passes; nullable, defaulted, other type fail) | nullability condition removed: KILLED (1) |
| F-2 LOW (narrow) | report/export output paths inside the update state directory, the installation tree or the journal/marker/lock files are refused; fail closed on traversal and unresolvable paths | new inert component `UpdateOutputPathGuard` (+ `IOutputPathFileSystem` seam, `RealOutputPathFileSystem` with link resolution and bounded loop depth); wiring is a Cloud request naming each command site (REQUEST-001) | `UpdateOutputPathGuardTests` (24 cases: inside, siblings, dotdot, empty, NUL, unresolvable path and root, relative, fake symlink in and out, case, Windows drive and UNC shapes, ProtectedRoots, Require, real symlink and link loop) | prefix match to equality only: KILLED (12); prefix without separator: KILLED (3); case rule ignored: KILLED (2); dotdot check removed: KILLED (3); unresolvable root skipped: KILLED (1); link resolution off: KILLED (1); marker file dropped from ProtectedRoots: KILLED (1) |
| F-3 LOW | the audit-readiness reason names every effect | reason now also lists the open-for-write check of each existing checkpoint file (no byte written) and the deletion of probe files older than one hour | pin test unchanged (text) | n/a |
| F-4 LOW | comment on the right assertion | moved to the `provision-company` assertion | n/a | n/a |
Known limit of the output guard: raw `..` segments are refused outright (conservative, not resolved), the check is advisory (administrator-level, race after check) and Windows behaviour (junctions, UNC) is covered only by the fake seam: NOT VERIFIED on Windows.
