# REQUEST-002 window lock adapters and plan wiring (item c) - PENDING-CLOUD

What: implement `IUpdateWindowLocks` (Updates/UpdateWindowLocks.cs) over the real lock owners, one lock per `UpdateWindowLockKind`, `TryAcquireAsync` returning null when `pg_try_advisory_lock` is false, never waiting; the returned `IUpdateWindowLock` holds the connection and releases on dispose:
- BackupRun: `Backup/BackupRun.cs` run lock (`RunLockNamespace` 0x48425255, `pg_try_advisory_lock(@ns, 0)`).
- Retention: `Backup/RetentionService.cs` (exclusive variant; also `Backup/ReplicationService.cs` lock).
- Restore: per-company lock of `Backup/CompanyBackupService.cs` via `CompanyProvisioner.AcquireLockAsync` (per registered company).
- Provisioning: `CompanyDatabase/CompanyProvisioner.cs` `LockNamespace` 0x4850524F (`internal static AcquireLockAsync`, so the adapter must live in that assembly) and the two call sites in `CompanyDatabase/CompanyAdministration.cs`.
Wiring: construct one `UpdateWindowLockHolder` per apply, put `UpdateWindowLockSteps.Acquire(holder)` FIRST in `UpdateApplyPorts.Plan()` (before `open-marker`) and `Release(holder)` LAST (after reopen), pass the adapter into the `UpdateDatabasePorts.CreateAsync(...)` call in `Hasm.Admin/Program.cs` (~line 1386), and dispose the holder in the command's `finally` (after a ForwardFailed the locks stay held until then, by design). Update the plan-order pin in `UpdateDatabaseStepsTests` (`The_real_ports_cannot_be_built...`). Remove `run_retention_restore_provisioning_locks` from `UnbuiltPrerequisites` in that change.
Note: a rollback-only process (`update-rollback`) should also acquire the holder before compensating; the rollback plan is built from the same `Plan()`.

**CORRECTION (M-3, M-7):** supply `UpdateApplyPorts.WindowLocks` (the holder) so rollback and resume re-take the locks before compensating; the pre-update backup runs on the held BackupRun session (no second lock).

**RESIDUAL (delta-2 E-3):** forward `update-apply` without a holder runs the window unlocked (`Plan()` adds the lock steps only when `WindowLocks` is set) and `UpdateDatabasePorts.CreateAsync` has no holder parameter. It is fail-closed ONLY through `UpdateApplyReadiness` item `run_retention_restore_provisioning_locks`. Remove that item only together with a `CreateAsync` that REQUIRES the holder; the pin test `E3_the_apply_stays_fail_closed_...` enforces this. The state directory must be a local fixed path (E-4: an absent or inaccessible drive/share root fails closed).

**NOTE (F-2):** the same state-directory and installation-tree paths feed `UpdateOutputPathGuard.ProtectedRoots`; the output-path wiring sites are listed in REQUEST-001 (WIRING REQUEST).
