# CT-3: Phase 4.5 E4 slice S2, install / upgrade / uninstall transaction executor over ports (Cloud, High; Linux-testable part only)

Audit stamp: `origin/main` = `152851e291d928339b6b266df165611b3027cbb4` at 2026-12-13T22:32Z. Recheck before launch.
Branch / worktree: `claude/ct3-install-executor` from `origin/main`, worktree `/home/user/wt-ct3`. Model: Sonnet author; Sonnet independent review is sufficient unless the executor changes preservation or ACL decisions (then Opus).
Owner-decision dependencies: NONE for this slice (D-544 fail-closed defaults, D-273, D-231 apply to later slices). Honest limit: everything that needs Windows (real ACL apply and read-back, service registration, reparse-point probing, MSI) stays NOT VERIFIED and is OUT of scope; the WiX MSI skeleton needs a Windows CI job = a workflow change = owner instruction, so it is NOT part of this task. Migration: none.
Coordination: `docs/local-worker/BACKLOG.md` outlines "4.5 installer E-items that are Linux-testable" under LW-M4 (outline only; the LW-M4 assignment is the 3.15/3.16 skeletons). The lead confirms before launch that no Local package holds `Installer/*`.

## Pre-assignment audit
| Slice | Final class | Evidence | Missing |
|---|---|---|---|
| E1 self-contained publish, E2 Windows Service host, E3 PostgreSQL preflight | COMPLETE | `Hasm.Api/Hosting/WindowsServiceHost.cs`, `Installer/PostgresPreflight.cs @452de585`, `Hasm.Admin postgres-preflight` | none |
| E4 S1/S1b pure layout, ACL allow-list, ACL plan, preservation rules, preserved-set marker + `InstallJournalChain`, `layout-check` | COMPLETE (pure, unwired) | `Installer/InstallLayout.cs @84b4da02`, `AclAllowList.cs @1bd0bbe4`, `AclPlan.cs:9 @d9a89005`, `PreservationRules.cs:30 @1bd0bbe4`, `PreservedSet.cs:20,93 @1bd0bbe4`, `ExistingFolderGate.cs:4,21` (port `IAclReader`, `IExistingAreaProbe` at `PreservedSet.cs:143`), tests `Installer*Tests` | none |
| Executor that sequences them: create data root and areas in order, apply the ACL plan through a PORT, read back and evaluate with `AclPolicy`, write listed paths, markers LAST (commit point), install-journal append, rollback in reverse order removing only what this run created and only when empty, upgrade/repair/uninstall preservation | NOT IMPLEMENTED | `git grep -n -E "InstallExecutor|IInstallFileSystem|IAclApplier|InstallTransaction"` empty on main and on every remote ref (audit tool: 493 refs) | all |
| Handle-based file operations (act by handle opened without reparse traversal, E4 S1 Q12) | NOT IMPLEMENTED | Q12 text `docs/PHASE-4.5-E4-INSTALLER-LAYOUT.md` section 12 item 12 | Linux implementation over `FileStream`/`O_NOFOLLOW` + injectable Windows adapter stub (NOT VERIFIED) |
| `Hasm.Admin install-plan` / `install-apply` dry-run commands | NOT IMPLEMENTED | `Admin/Program.cs:301` only has `layout-check` | dry-run printing the ordered plan; apply needs ports supplied by the Windows slice, refused `installer_not_wired` otherwise |
| E4-SEC-1/2/3 tracker rows (AllowedHosts, upgrade script, CSP) | NOT IMPLEMENTED (belong to the MSI/hosting slice) | `docs/PHASE-4.5-E4-INSTALLER-LAYOUT.md` tracker table | out of scope here; keep rows |
| Program-directory switch for update-apply | COMPLETE | `Updates/UpdateFileSteps.cs @541b45cf` (atomic pointer switch, side-by-side install); no separate adapter needed | none |
| E10 desktop first-run dialog, E6 wizard, E7 bundled PostgreSQL, E8 licence step | NOT STARTED, OUT OF SCOPE | D-273, E4 section 12 (behind 4.1/4.2/4.4, E6 decisions) | later slices |

## Existing components to REUSE (do not rewrite)
| Component | Path | Commit | How to use it |
|---|---|---|---|
| `InstallLayout.Resolve` / `LayoutRequest`, `WindowsPathRules` | `Installer/InstallLayout.cs`, `WindowsPathRules.cs` | 84b4da02 | all paths come from the resolved layout, never string concatenation |
| `AclPlan.For`, `AclPolicy.Evaluate`, `DirectoryAcl`, `AclEntry` | `Installer/AclPlan.cs`, `AclAllowList.cs` | d9a89005, 1bd0bbe4 | desired ACL as data; the executor's `IAclApplier` port applies it and `IAclReader` reads back, then `AclPolicy.Evaluate` must be compliant or the step fails and rolls back |
| `PreservationRules` (`InstallOperation`, `PathFacts`, `PathAction`), `InstallerWritablePaths` | `Installer/PreservationRules.cs:30,121` | 1bd0bbe4 | every Create/Overwrite/Remove is decided here first; no input authorises removal of preserved data |
| `PreservedSetMarker`, `InstallJournalChain`, `ExistingAreaClassifier` | `Installer/PreservedSet.cs` | 1bd0bbe4 | markers written LAST; journal appended per step; existing areas classified before touching |
| `ExistingFolderGate`, `SettingsContentGuard` | `Installer/` | 1bd0bbe4 | pre-existing folder verdict; settings file content refusals (opt-outs, `AllowedHosts`) |
| Journal fsync / hash-chain / torn-record pattern | `Updates/UpdateApplyJournal.cs:32` | 4f57adb5 | copy the pattern for the install journal file only through `InstallJournalChain`; do not fork a second format |

## Scope
Pure `InstallExecutor` (new files in `Installer/`) over ports `IInstallFileSystem` (handle-based, reparse-refusing), `IAclApplier`, `IClock`, `IInstallJournalStore`; operations FreshInstall, Upgrade, Repair, Uninstall (preservation-first), FailedInstallRollback; deterministic fault injection (fail after every step) proves rollback leaves nothing created by the run and never removes preserved data; Linux real-filesystem adapter under a temp dir for tests; Windows adapters declared as interfaces with `NotWindows` refusal; `Hasm.Admin install-plan` (read-only, prints the ordered plan with codes) and `install-apply` refusing `installer_not_wired`; documentation in `docs/PHASE-4.5-E4-INSTALLER-LAYOUT.md` section 12 (what is TESTED on Linux versus NOT VERIFIED on Windows).

## Allowed files
`src/backend/Hasm.Infrastructure/Installer/**` (new files; existing files only for additive members), `src/backend/Hasm.Admin/Program.cs` (the install hunks only; CT-1 edits update hunks, second to merge merges `main` first), `src/backend/Hasm.Infrastructure/Approvals/ApprovalRouting.cs` is OWNED by CT-1: if the two new commands need classification, send CT-1's owner the two lines or wait for its merge, never edit concurrently. Tests `tests/unit/Hasm.Infrastructure.Tests/Installer*`; docs. Forbidden: `.github/**`, installer/WiX project files, scripts that run on Windows, migrations, `tools/verify/**`.

## Tests
Unit only (no PostgreSQL): crash/fault matrix at every step for each operation; preserved-set adoption, foreign content, journal mismatch refusals; ACL read-back non-compliance fails and rolls back; reparse/8.3/ADS path refusals through the port fakes; idempotent re-run; mutation proofs (remove marker-last, remove created-by-this-run check, remove empty check each fails a named test); `dotnet build src/backend/Hasm.slnx`, `dotnet test tests/unit/Hasm.Infrastructure.Tests`.

## Acceptance criteria
Every operation either completes with all markers written last and a verifiable journal, or leaves the pre-run state; preserved data is never removed by any path; all Windows behaviour is explicitly NOT VERIFIED in the docs and the PR text; no production wiring (`install-apply` refuses without ports); independent review records no open Critical/High/Medium.
