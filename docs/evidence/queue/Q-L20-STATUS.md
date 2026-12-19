# Q-L20 STATUS

| Field | Value |
|---|---|
| Work item | Q-L20 (installer reconciliation of Q-C5: install transaction) |
| Implementation owner | Claude Local (CLI) |
| Responsible | Local agent C |
| Working branch | local/q-l20-install-transaction |
| Starting commit | fc05fa42d (origin/feature/batch-1-2-cloud), merged with local/q-l8-installer-os-slice a6a968f2a |
| Functional scope | Install transaction re-added from claude/lw-m12-installer 2521a5fe9 as an explicit integration commit (not a merge, H1), renamed; settings step through the C22 InstallConfigurator; one uninstall implementation; M2 done, M3 test added, M1 follow-up. Nothing wired, no DI registration, plan execution stays disabled. |
| Shared-file reservations | src/backend/Hasm.Infrastructure/Installer/** ; tests/unit/Hasm.Infrastructure.Tests InstallTransaction* ; docs/evidence/queue/Q-L20-* |
| Start UTC | 2026-12-17 |
| Status | DELIVERED (pending Cloud Opus architecture/security review) |

## Decisions (lead decision recorded; Cloud reviews)
1. ONE uninstall implementation: the integrated `UninstallPlanner`/`UninstallRunner` over `IUninstallOps` (C25 plus the Q-L8 Windows adapter, reviewed APPROVE, Windows 58/58). `UninstallExecutor` (move-aside design) is NOT recovered. Alternatives considered: keep the executor and retire `IUninstallOps` (the Q-C5 reviewer's recommendation, written before Q-L8; would discard the reviewed Windows adapter and a second port family would reach the OS slice) or keep both (H2 duplication, rejected). Its useful semantics are ported: `InstallTransactionPreservationTests` (20000-fact random property over `PreservationRules` for Uninstall; planner refusal of any preserved path in 2000 random plans; forbidden-call source scan; wiring scan). Follow-up: move-aside atomicity needs a same-volume no-replace directory rename port in `IUninstallOps` (today the runner may stop part-way after removing some program files: program files only, never preserved areas).
2. Rename instead of exemption (H1/L2/M4): `Installer/Execution` -> `Installer/Transaction`, `InstallExecutor.Run` -> `InstallTransaction.Apply`, inner `Transaction`/`Execute` -> `Steps`/`Go`. No type name matches `Execut(or|ion)|CompensationPlan|Epoch|Replay(Executor|Writer)`; no method name matches `Execute|Executor|Replay|Storno|Rebook`. PlanExecutionDisabledTests, backend.yml and the exemption patch are untouched and not needed (the patch and registry bump 458baf4a8 are not applied).
3. Single settings writer (H2): `InstallRequest` has no settings-bytes member any more; it carries `InstallSettingsRequest` and the E3 `PreflightCheck` list. The step calls `InstallConfigurator.Apply` over `IInstallConfigFiles` (port bundle gains `Config`); the E3/TLS gate is one definition (`InstallConfigurator.GateCode`, shared with Apply and used by the transaction to refuse EARLY, read-only). The transaction adds the created settings path to its rollback list. A source test pins that the transaction names no settings path of its own.
4. CS0104 gone by construction (the second `UninstallResult` is not recovered).
5. M2 DONE (small, clean): `IServiceController` gains `IsRunning`, `Current` and `Start`; upgrade/repair read the running state and registration first, stop only a running service, start it again after the post-check, and on any failure restore the previous registration (`Configure(previous)`) and start it again; rollback problems are reported (`service_configure_restore_failed`, `service_start_restore_failed`). Fresh install still registers without starting (start is a separate operator step, as in the reviewed design).
6. M3 DONE: `A_one_or_two_of_three_adopted_markers_is_a_mixed_preserved_set_and_refuses_before_any_change` (two variants), mutation-checked.
7. M1 NOT DONE, follow-up with design note: a write-ahead intent journal needs (a) an intent entry type in the hash chain before each mutating step, with the planned path list and the previous content hash of overwritten files, (b) a `recover` operation that reads the last intent without a completion/rollback entry and applies the same rollback rules (only paths in the intent that still match their recorded state), (c) a decision on where upgrade stores previous file content for crash recovery (a backup folder outside the preserved areas), and (d) the owner/E5 item on journal anchoring (`InstallJournalChain` anchor). This is a design-level change of the journal format, more than "small and clean", so it is recorded, not implemented; today a crash mid-install fails closed on the next run (`preflight_program_root_exists`) with manual recovery.

## Delivered files
src: `Installer/Transaction/InstallTransaction.cs`, `InstallTransactionPorts.cs`; `Installer/InstallSettingsBuilder.cs` (GateCode refactor, behaviour unchanged). tests: `InstallTransactionTests`, `InstallTransactionFailureInjectionTests`, `InstallTransactionFakes`, `InstallTransactionPreservationTests`.
Source blobs from `claude/lw-m12-installer` 2521a5fe9: InstallExecutor.cs efd9a077, InstallPorts.cs eb8e3d13, InstallExecutionFakes.cs b7972631, InstallExecutionTests.cs d16bacd0 (plus InstallFailureInjectionTests.cs and UninstallPreservationTests.cs semantics).

## Executed (LOCAL EVIDENCE, flock -o, -nodeReuse:false, -p:UseSharedCompilation=false)
- Linux unit, `--filter FullyQualifiedName~InstallTransaction`: 39 passed, 0 failed, 0 skipped.
- Mutation checks (each reverted, each killed): mixed-set check removed (1 failure); settings path not tracked for rollback (2); Start not restored on rollback (4); Configure not restored (1); early preflight gate removed (1).
- PostgreSQL via `scripts/test-pg/local-pg-test.sh --class PlanExecutionDisabledTests --class PlanExecutionEpochScopeTests --workers 1`: expected 4 and 8 (registry, source count 4 and 3 facts + theory data for the second), executed 4 and 8, 12 passed, 0 failed, 0 skipped, gate PASS: the rename keeps both guard classes green.
- Real Windows (owner host, dotnet.exe, `git archive HEAD src tests` into %TEMP%\hasm-q20, offline restore from the local NuGet cache, filter `InstallTransaction|Installer`): 552 passed, 0 failed, 0 skipped. These tests are in-memory ports; no real adapter for the transaction ports exists (IInstallFileSystem, IAclApplier, IServiceController, IInstallJournal OS implementations are NOT implemented: next slice).
- Full Hasm.Infrastructure.Tests (Linux, once at the end): 8459 passed, 1 failed, 2 skipped, total 8462. The one failure, `PhysicalEventSchemaDerivationTests.No_application_code_writes_or_reads_the_physical_event_tables_production_is_inert_until_the_wiring_slices`, is PRE-EXISTING on the base fc05fa42d and unrelated: `Purchasing/SqlGrniReadSession.cs` contains `DocumentPhysicalEvent` and is not in the test's allow-list (the offender list was determined by grep on the base commit). See CLOUD-REQUESTS.

## NOT RUN / NOT VERIFIED
OS implementations of the transaction ports on Windows (ACL apply/read-back, service control with Start/Current/IsRunning, handle-based file operations, journal fsync); CT-3 admin commands; PlanExecution* PostgreSQL classes other than the two above; hosted CI.

## Independent review fixes (Local review 2026-12-17, REQUEST CHANGES 0C/0H/1M)
- M1 fixed: the listed-paths step adds the configurator's `CreatedPath` to the rollback list ONLY when `cfg.Ok`; on failure a reported path (unknown ownership) is never removed and is named as the problem `settings_path_not_removed:<path>`. Test `InstallTransactionReviewFixTests.A_foreign_settings_file_...` FAILS without the fix (verified by stashing the source) and passes with it.
- L2 fixed: an empty set id is refused (`set_id_invalid`) for every operation (3 theory cases; Upgrade and Repair failed before the fix).
- L3 fixed: the `running` variable in Preflight is renamed `registered`.
- Linux filter `Installer|InstallTransaction`: 554 passed, 2 skipped, 0 failed (LOCAL EVIDENCE).
