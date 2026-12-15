# REQUEST-007 update-commit / update-release dispatch, trust installer, previous-version release (item h) - PENDING-CLOUD

What:
1. `Hasm.Admin/Program.cs`: validity list (~line 188) and dispatch cases for `update-commit` and `update-release` using `Hasm.Admin.Commands.UpdateCommitCommand` / `UpdateReleaseCommand` (logic: `Updates/UpdateCommitRelease.cs`); `ports: null` when `UpdateApplyReadiness` does not allow wiring (refuses `update_apply_not_wired`). The command should require the named administrator and MFA proof like `update-apply` (D-232 pattern) and pass `--operator` consistently with it.
2. `ApprovalRouting.AdminCommands`: classify both commands (enforced by `PrivilegeRoutingTests`).
3. Adapter `IUpdateTrustInstaller` (atomic write of the new trust file: write new file, fsync, rename over the installed trust list; idempotent) and the source of the candidate list: the committed package's manifest `trust` (the private package copy is deleted at the end of `update-apply`, so Cloud must persist the manifest trust, e.g. as a hashed state file written at stage, or re-read the retained package) plus the installed trust file; build `UpdateCommitPorts(installed, candidate, installer, audit)`.
4. `UpdateReleasePorts(ops, audit)` from the real `NpgsqlUpdateDatabaseOps`.
5. NOT DONE (decision needed): release of the PREVIOUS VERSION folder (`install/versions/<previous>`). It is a deletion of installation files, outside the retained-evidence rule but still destructive; Local wrote no deletion for it. Cloud/owner decide (keep N versions vs delete) and whether it belongs in `update-release`.
6. Remove `update_commit_and_release` from `UnbuiltPrerequisites` in that change (and add the call-site tests).
Behavior pinned in `UpdateDatabaseStepsTests` (7 new): trust hook before commit record; regression/failing installer leaves update Applied; refusals; release drops only owned copies, never a foreign one, archives (renames) the journal, never deletes it; idempotent re-run.
