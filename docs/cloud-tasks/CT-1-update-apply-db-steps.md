# CT-1: Phase 4.4 update-apply database steps, approval and audit wiring (Cloud, Critical, Opus review)

Audit stamp: `origin/main` = `152851e291d928339b6b266df165611b3027cbb4` (Batch D PR #796 merged) at 2026-12-13T22:32Z; tool `node scripts/ops/pre-assignment-audit.js` (slices file `docs/cloud-tasks/ct.slices.json`, output summarised in `docs/cloud-tasks/INDEX.md`). Recheck before launch (procedure section 3 rule 6).
Branch / worktree: `claude/ct1-update-apply-db-steps` from `origin/main`, worktree `/home/user/wt-ct1`. Model: Sonnet author; Opus independent full-diff security review (Critical: backup/rollback, database renames, privilege attributes).
Owner-decision dependencies: NONE. Decided: D-171..D-176 (apply procedure), D-231/D-232 (Q2: named MFA-verified administrator AND independent approval), D-233. Migration: none expected (journal is a file, locks are advisory, audit codes are code); if one proves necessary STOP and file a migration request, do not guess.
Reservation note: `docs/COORDINATION.md` section (l) still lists `Updates/*` (4.4) as RESERVED for Local package LW-M1. LW-M1 is DELIVERED and merged (#791); the lead must release that row before launch (not done by this brief).

## Pre-assignment audit (slice level)
| Slice | Final class | Evidence on main (`path:line @sha`) | Missing |
|---|---|---|---|
| Apply/rollback engine, journal, file steps, staging | COMPLETE (inert) | `Updates/UpdateApplyEngine.cs:56 @4f57adb5`, `UpdateApplyJournal.cs:32`, `UpdateFileSteps.cs @541b45cf`, `UpdateStaging.cs`; 57 tests `UpdateApplyEngineTests` | none; do NOT rewrite |
| Preflight checks 1-3, 5-7 (pure + read-only readers + `update-preflight`) | COMPLETE | `UpdateJournalPreflight`, `UpdateLivePreflightChecks.cs:11 @b5ff6800`, `UpdateLivePreflightReader.cs @9cca62a1`, `UpdateRoleSnapshotCheck` | check 6 before/after comparison needs the trial migration |
| Quiesce (NOLOGIN snapshot journaled first, session termination, locks, `update.open` marker, advisory lock) | NOT IMPLEMENTED | `UpdateApplyPorts(... IReadOnlyList<IUpdateStep> Quiesce ...)` is the seam: `UpdateApplyCommands.cs:4 @4f57adb5`; `grep Quiesce` finds no implementation | D-175 steps 2-4 |
| Copies (`CREATE DATABASE ... TEMPLATE`, `ALLOW_CONNECTIONS false`, grant-equality catalog comparison M4), trial migration on copies | NOT IMPLEMENTED | `grep TrialMigration` empty; reuse `CompanyMigrator` (`CompanyDatabase/CompanyAdministration.cs:37`) and `MigrationRunner` (`SystemDatabase/MigrationRunner.cs:16`) | steps 5-6 |
| Rename switch and rollback (D-176), reopen, health | NOT IMPLEMENTED | pattern only in `docs/PHASE-4.4.md:205-226`; slice 7 (D-145) is NOT built, so this task owns an `UpdateDatabaseSwitch` kept reusable | steps 7-10 |
| D-232 named administrator + independent approval; `ApprovalOperation.UpdateApply` | INACTIVE (wired:false) | `Approvals/ApprovalModel.cs:41 @bb717083` (`Wired = false`); `ApprovalRouting.cs:79 @541b45cf` classifies `update-apply` as `Ok` (inert) | claim at execution start, reclassification, MFA-fresh admin proof |
| Audit events `UpdateStarted/Applied/RolledBack/Committed/Released/Refused` | NOT IMPLEMENTED | codes only in `docs/PHASE-4.4.md:160,189,216,264`; `UpdateApplyCommands.cs:118` mentions UpdateApplied only in a comment on the journal state (no audit event is written anywhere) | allocate codes (lead, INTEGRATION-STATUS), write in the system stream |
| `Hasm.Admin` wiring | UNWIRED | `Admin/Program.cs:211-213` runs the commands with `ports: null` | construct real ports after configuration is loaded |
| Review follow-ups L-7 (`InstallSideBySide` records `existed=0` before `Execute`; `--platform` must be a single path segment), L-8 (journal stays after Applied: archive/`update-release`), `update-commit` trust-list hook | NOT IMPLEMENTED | `docs/PHASE-4.4.md:339,345` | all three |
No unmerged work overlaps: audit shows no branch changing `src/backend/Hasm.Infrastructure/Updates/*` relative to main (PR heads and 493 refs checked).

## Existing components to REUSE (do not rewrite)
| Component | Path | Commit | How to use it |
|---|---|---|---|
| `UpdateApplyEngine`, `UpdateApplyJournal`, `IUpdateStep` | `src/backend/Hasm.Infrastructure/Updates/` | 4f57adb5 | implement DB steps as `IUpdateStep`s; never touch journal format; crash-at-every-record test pattern from `UpdateApplyEngineTests` |
| `UpdateLivePreflightReader`, `UpdateLiveFactsReader`, `UpdateRoleSnapshotCheck`, `UpdateAdminPrivilegeCheck`, `UpdateSpaceCheck` | same | 9cca62a1 / b5ff6800 | role snapshot, sizes, grant facts |
| `PgBackupTool`, `CompanyBackupService` (backup run, locks) | `Backup/` | 452de585 | pre-update backup hook `IUpdatePreUpdateBackup`; keep `--no-owner --no-privileges` ONLY for backups, the update copy keeps privileges (M4) |
| `ApprovalService.ClaimAsync`, `ApprovalClaim`, `ApprovalOperationPolicy` | `Approvals/` | 6a4233fc | claim `ApprovalOperation.UpdateApply` at execution start (single use, payload-hash bound); set `Wired = true` only with the consumer |
| `OperatorMfaProof` | `Approvals/OperatorMfaProof.cs` | - | operator MFA proof of the named administrator |
| `ApprovalRouting.AdminCommands` | `Approvals/ApprovalRouting.cs:78-80` | 541b45cf | move `update-apply`/`update-rollback` from `Ok` to the approval path; update the pinning inventory tests, never weaken them |
| `CompanyRuntimePrivileges`, `SystemRuntimePrivileges`, `grant-company-runtime` | `CompanyDatabase/`, `SystemDatabase/` | - | re-apply and verify grants (M4) |
| Audit stream writers | `Audit/` | - | system-stream events with the allocated codes |

## Scope
D-175 steps 2-10 and the D-176 rollback, as `IUpdateStep` implementations plus the real `UpdateApplyPorts` factory, behind the existing fail-closed default; wire `Hasm.Admin` after configuration is loaded; named-administrator + MFA + independent approval (`update.apply`, claimed at execution start); audit events; L-7, L-8, `update-commit` trust-list installation hook; documentation of Windows items as NOT VERIFIED. Service stop/start stays an operator action until 4.5 (`api_still_running` check only).
Out of scope: installer, service adapter, signing keys, UI, slice 7 cutover (4.3), licence checks (4.2 owns entitlement).

## Allowed files
`src/backend/Hasm.Infrastructure/Updates/**` (new files preferred), `src/backend/Hasm.Admin/Program.cs` (the update hunks only; CT-3 adds install commands elsewhere in this file: second to merge merges `main` first), `src/backend/Hasm.Infrastructure/Approvals/ApprovalRouting.cs` and `ApprovalModel.cs` (OWNED by this task; CT-2 must not touch them), audit event code file, tests under `tests/unit/Hasm.Infrastructure.Tests/Update*` and `tests/integration/Hasm.Database.IntegrationTests/Update*`, `docs/PHASE-4.4.md`, `docs/DECISIONS.md` rows. Registry bookkeeping in `.github/workflows/backend.yml` ONLY as the DP-02 raise-only commit after validation.
Forbidden: migrations, `.github/workflows/**` other than the DP-02 registry lines, `tools/verify/**`, `CLAUDE.md`, existing assertions weakened.

## Tests
Unit (Linux): per-step intent/done crash matrix, role snapshot journaled and fsynced BEFORE the first `ALTER ROLE` (mutation proof), reopen/rollback from observed state, approval refusals (missing, wrong payload hash, reused, same person, expired), mutations of each guard.
PostgreSQL (isolated 5433 clusters only; classes `[PostgresFact]`): quiesce leaves no session and `NOLOGIN`; copy grant equality detects a missing table ACL / connect right / owner / connection limit (M4); failed migration on the second company rolls back by rename with grants verified; no audit write between copies and outcome (no `audit_stream_truncated` after rollback); `UpdateApplied` precedes reopen and a later failure does not roll back. PostgreSQL validation on the Cloud VM: only via `scripts/test-pg/cloud-validate.sh --sha <40-hex>` per `docs/CLOUD-PG-VALIDATION.md`; never run `run-isolated.sh`/`dotnet test` against PostgreSQL directly there; never bypass admission/limits.
Plus: `dotnet build src/backend/Hasm.slnx`, `dotnet test tests/unit/Hasm.Infrastructure.Tests`, `node tools/verify/check-qa.js` is not needed (no UI). errorCodes tripwire: codes printed only by `Hasm.Admin` are NOT client codes; keep the existing scan unedited.

## Acceptance criteria
1. With real ports, `update-apply` on a disposable cluster upgrades, and a forced failure at EACH of steps 5-8 restores the old databases by rename with identical grants (catalog comparison) and attributes; rollback itself resumable from any journal record.
2. `update-apply` without a valid independent approval or MFA-fresh named administrator refuses before any change.
3. Every mutating `Hasm.Admin` command refuses `update_in_progress` while an update is open (existing guard) and the new steps never run without the exclusive lock.
4. No Critical/High/Medium open after the independent Opus review; Lows recorded.
5. Nothing is activated: production composition still passes `ports: null` unless the installer wires it (4.5); a test pins that.
