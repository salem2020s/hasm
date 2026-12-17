# Q-L32 STATUS

| Field | Value |
|---|---|
| Work item | Q-L32 (cross-process journal lock; the originally requested rollback-folder half was WITHDRAWN by the lead, see below; the branch name predates that) |
| Implementation owner | Claude Local (CLI) |
| Responsible | Local agent C |
| Working branch | local/q-l32-install-rollback (STACKED on local/q-l30-install-atomic @ 35d35be0e47d) |
| Shared-file reservations | src/backend/Hasm.Infrastructure/Installer/** ; tests/unit/Hasm.Infrastructure.Tests/Installer/** and InstallTransaction*Tests ; docs/evidence/queue/Q-L32-* |
| Status | DELIVERED (cross-process lock; rollback folder WITHDRAWN by lead, see the end of this file) |

## Done: cross-process install lock
- New port `IInstallLock` (`TryAcquire()` returns `InstallLockAttempt(Held, Busy)`), optional member `InstallPorts.Lock` (null = no lock; production wiring must supply it). `InstallTransaction.Apply` and `Recover` take it before the first read of the journal and hold it for the whole transaction; a held lock refuses with `install_in_progress` (step `lock`) before anything is read or changed; a lock that cannot be established or throws refuses with `install_lock_unavailable`; the lock is released on success, failure and exception.
- `WindowsInstallLock`: an exclusive handle (share none) of `<journal file>.lock` in the journal's directory. First holder creates it (create-new); an existing file is opened exclusively; a sharing violation or an already-exists race is "busy"; anything else (denied, directory, link, location differs, ancestor link, missing folder) is "not established" (never busy). The OS closes the handle when a holder dies, so a crashed install does not leave the lock held. The path may not lie in the program, config, secrets, data or logs folder. Seam: `WinOpenMode.OpenExistingExclusive` (share 0). Nothing is created below a link.
- Evidence (LOCAL): see the end of this file.

## BLOCKED: rollback folder and Recover for interrupted upgrade/repair (stopped as instructed, needs the lead)
The brief says: stop and tell the lead if the design conflicts with InstallLayout or an approved decision. It does, in three places:
1. `<install root>` does not exist in `InstallLayout`: it has `ProgramRoot` (for example `C:\Program Files\HASM`) and `DataRoot` (`C:\ProgramData\HASM`, parent of config, secrets, data, logs). A folder outside the program and the four areas is either a sibling of `ProgramRoot` (in the shared `Program Files`) or a child of `DataRoot` next to the areas.
2. `PreservationRules.Decide` is default deny (approved E4 design, sections 5 and 6, Q6/Q11): any path that is not in the program tree, in a preserved area, or the data root itself returns `outside_layout`; the only writes in the data root are creating it on a fresh install and removing it on rollback. A rollback folder is therefore refused today in BOTH candidate locations, and `PreservationRules` and the closed list `InstallerWritablePaths` are the security policy of the installer: a new allowed location is a policy change, not a routine implementation detail.
3. The approved design's own rollback hook (E4 design section 7, tied to the Phase 4.4 verifier) is the KEPT PROGRAM DIRECTORY switch-back, not a copy-out folder; D-231 Q3 forbids an automatic rollback once business operation resumes.
Proposal for ONE decision (nothing else is blocked): (A) `<DataRoot>\.hasm-rollback\<set id>\`, a new closed-list entry: create/remove allowed for Upgrade, Repair and FailedInstallRollback only, never Uninstall, never inside config/secrets/data/logs, protected DACL SYSTEM and Administrators (read-back verified), removed after the closing entry; or (B) the design's kept program directory as a sibling `<ProgramRoot>.previous\<set id>` (a move of the program tree needs the same-volume no-replace directory rename port that Q-L20 left open). Recommendation: (A), because it needs no directory rename and no change to the program root, and the content is program binaries only. With the decision the rest is mechanical: the intent manifest already holds the content hashes of the NEW files; it additionally needs the hashes of the previous files so Recover can prove the rollback copies.

## Evidence (LOCAL EVIDENCE; flock -o, -nodeReuse:false, -p:UseSharedCompilation=false)
- Linux `Installer|InstallTransaction`: see the numbers appended below by the final run.
- Mutation checks (5, each killed; one first SURVIVED because only the create path was covered, a test for a pre-existing lock file was added and then killed it): lock released early; busy reported as unavailable; non-exclusive open; ancestor check removed; busy flag removed.
- Real Windows (git archive copy, offline restore, `dotnet.exe test`, filter `Installer|InstallTransaction`): 681 passed, 0 failed, 0 skipped, including the native test that a second instance and a second PROCESS (`cmd` appending to the file) cannot open the lock file while it is held and can after release, and that nothing is created below a junction.
- Linux `Installer|InstallTransaction` (final head before docs): 673 passed, 7 skipped, 0 failed (the 7 skips are the Windows-only tests).
- Full `Hasm.Infrastructure.Tests` (Linux): 8583 passed, 1 failed, 7 skipped (8591); the one failure is the pre-existing PhysicalEventSchemaDerivation test (fixed by Q-L21 on the integration branch, not in this stack).
- PlanExecutionDisabledTests=4 and PlanExecutionEpochScopeTests=8 via `local-pg-test.sh`: 12 passed, 0 skipped, 0 failed, LOCAL PG GATE PASS.

## NOT RUN
Real service creation (admin), foreign-principal ACLs (elevation), hosted CI, a real crash of a lock holder (the OS releasing the handle is relied on, not demonstrated beyond release by dispose), rollback folder and interrupted upgrade/repair recovery (blocked, above).

## Lead decision: rollback folder WITHDRAWN
The lead withdrew the rollback-folder decision: it is not routine, because it would change the E4 closed-list installer security policy (`PreservationRules`, `InstallerWritablePaths`), and the approved rollback hook is the program-directory switch-back (Phase 4.4) under D-231 Q3. Upgrade and repair recovery stays roll-forward (repeat the operation), as approved. If it is ever needed it is owner question OQ-L8. No rollback-folder code exists on this branch (verified: no `.hasm-rollback` or rollback-folder identifier in `src` or `tests`; only the lock, the Q-L30 atomic overwrite and the Q-L30 intent/Recover for fresh installs). The section "BLOCKED: rollback folder" above is superseded by this withdrawal; the Status line is therefore DELIVERED (lock only).

## Wiring precondition: the lock is optional in the port (review L1 of the Opus review, recorded)
`InstallPorts.Lock` defaults to null and `InstallTransaction.Apply`/`Recover` then run WITHOUT a lock (fail-open default of a safety control). No production composition of the install ports exists yet (nothing is registered or wired), so there is no composition to assert against; the precondition is recorded here and for the wiring slice: the composition MUST supply a `WindowsInstallLock` (journal directory outside the preserved areas) and the wiring slice must add a test that a production-shaped composition without a lock is refused, or make the lock a required constructor parameter at that time. The behaviour without a lock is pinned by `A_throwing_transaction_still_releases_the_lock_and_without_a_lock_port_the_transaction_runs_as_before`.

## Q-L30 review fixes merged
This branch contains the Q-L30 round 2 fixes (M1 interrupted upgrade/repair finishes when repeated, Lows L1-L6, L3 documented as not feasible); see `Q-L30-STATUS.md`. The wording "rollback" in this file's earlier sections refers only to the withdrawn rollback FOLDER; the transaction's own in-run rollback is unchanged.

### Evidence after merging Q-L30 round 2 (LOCAL EVIDENCE)
- Real Windows filter `Installer|InstallTransaction`: 692 passed, 0 failed, 0 skipped (real second-process lock test included).
- Linux same filter: 684 passed, 8 skipped (Windows-only), 0 failed.
- Full Hasm.Infrastructure.Tests: 8593 passed, 1 failed (pre-existing PhysicalEventSchemaDerivation, fixed by Q-L21 on the integration branch), 8 skipped.
- PlanExecutionDisabledTests=4 and PlanExecutionEpochScopeTests=8: 12 passed, gate PASS.
