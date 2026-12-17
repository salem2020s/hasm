# Q-L30 STATUS

| Field | Value |
|---|---|
| Work item | Q-L30 (Q-L20 M1 follow-up: atomic overwrite; directory rename only if a real caller needs it) |
| Implementation owner | Claude Local (CLI) |
| Responsible | Local agent C |
| Working branch | local/q-l30-install-atomic (STACKED on local/q-l22-install-os-ports; depends on Q-L20 and Q-L22 reviews) |
| Shared-file reservations | src/backend/Hasm.Infrastructure/Installer/Windows/** ; tests/unit/Hasm.Infrastructure.Tests/Installer/Windows/** ; docs/evidence/queue/Q-L30-* |
| Status | DELIVERED |
| Start UTC | 2026-12-17 |

## Scope and decisions
1. Atomic overwrite (the Q-L20 M1 follow-up, file part): `WindowsInstallFileSystem.OverwriteFile` no longer writes in place. It checks that the target is an existing plain file at its own location, creates a NEW temporary file `.hasm-new-<guid>` in the SAME directory by handle (create-new, location verified), writes and flushes it, then renames it onto the target in ONE operation by its own handle (`IWinFileHandle.RenameReplace`, `SetFileInformationByHandle(FileRenameInfo, ReplaceIfExists)`, new seam member). The name is replaced, a link at the target name is never followed and its target never touched, a directory is refused by the OS. Any failure leaves the target as it was and removes the temporary file. The replaced file takes the ACL its folder gives a new file (the installer folders are protected and inherit the plan); a leftover `.hasm-new-*` after a crash is harmless.
2. Hard links (Q-L22 Low): the replace breaks the name away from other hard links, so an overwrite is never written through to a second name (native test: the other link keeps the old content).
3. Ancestor-junction pre-check (Q-L22 Low): pinned by a test where every per-handle location check would pass, so only the top-down ancestor check can refuse (mutation-verified).
4. Directory rename: NOT added. No caller of the transaction needs it (the move-aside uninstall was not recovered in Q-L20; `UninstallPlanner/Runner` delete listed paths). Recorded, not built.
5. Write-ahead journal (Q-C5 M1): the transaction appends an INTENT entry (payload = hash of the intent manifest: operation, version, set id, program file names and hashes) after the read-only preflight and BEFORE the first mutation; every outcome closes it (install/upgrade/repair entry on success, rollback entry on failure; a failure right after the intent now also appends the rollback entry). The chain stores payload hashes only, so a pending intent is proven by recomputing it from the SAME request. A new Apply of that request while its intent is the journal tail is refused with `interrupted_intent_pending`. `InstallTransaction.Recover(request)` (fresh install only) removes exactly what the request proves (program files whose content hash equals the request's, listed empty program folders, the empty program root, the service when its registration equals the layout's), never touches the preserved areas (named as `area_left_in_place:<area>`), refuses without a matching pending intent (`no_pending_intent`), for upgrade/repair (`recover_not_supported_repeat_the_operation`) and for an empty set id, and appends a closing entry. Existing tests changed legitimately: journal counts (intent + install; 4 after an upgrade) and the marker evidence starts at the marker sequence.

## Not done (needs a decision or a larger design)
- Upgrade/repair crash recovery cannot roll BACK (previous content is not stored); recovery is roll-forward by repeating the operation. Storing previous content needs a backup folder outside the preserved areas (owner/lead decision).
- External anchor of the journal chain (owner item E5) and a cross-process journal lock are not part of this slice.
- Preserved areas created by an interrupted fresh install stay in place after Recover (named); a later fresh install adopts empty ones through the existing gate.

## Evidence (LOCAL EVIDENCE; flock -o, -nodeReuse:false -p:UseSharedCompilation=false)
- Linux filter `Installer|InstallTransaction`: 658 passed, 6 skipped (the Windows-only tests), 0 failed.
- Real Windows (git archive copy, offline restore, `dotnet.exe test`, same filter): 664 passed, 0 failed, 0 skipped, including the native atomic-replace test (large and small content, no `.hasm-new-*` left, a reader without delete sharing makes the replace fail with the target unchanged, a hard link keeps its old content, a directory target and a junction are refused) and the earlier native tests.
- Mutation checks (each killed): no flush before rename; rename result ignored; no temporary-file cleanup; target pre-check removed; intent append removed; recovery content-hash check removed; closing entry after an intent-only failure removed (first attempt SURVIVED, the test was strengthened to fail the very first mutation, then killed); pending-intent detection removed; ancestor pre-check of the overwrite removed (first attempt survived, test strengthened to assert no temporary file was created, then killed).
- Full `Hasm.Infrastructure.Tests` (Linux): 8567 passed, 1 failed, 6 skipped (8574). The failure is the pre-existing `PhysicalEventSchemaDerivationTests` one (fixed by Q-L21 on the integration branch, not part of this stacked branch).
- PostgreSQL guard via `scripts/test-pg/local-pg-test.sh --class PlanExecutionDisabledTests --class PlanExecutionEpochScopeTests --expect ...=4 / =8 --workers 1`: 12 passed, 0 skipped, 0 failed, LOCAL PG GATE PASS.

## NOT RUN
Real service creation (admin); ACL apply with foreign principals (elevation); hosted CI; a real power-loss or kill of the process during an install (the interruption is emulated by dropping the closing entries from a completed run); a file symlink (needs privilege) as the overwrite target on real Windows (covered over the fake).
