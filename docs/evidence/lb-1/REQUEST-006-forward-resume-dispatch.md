# REQUEST-006 update-resume dispatch and classification (item f) - PENDING-CLOUD

What: wire the already tested `Hasm.Admin.Commands.UpdateResumeCommand` (logic: `Updates/UpdateForwardResume.cs`):
- `Hasm.Admin/Program.cs`: validity list (~line 188 `IsValid`) and dispatch case `update-resume` next to the update commands, using the same real-ports composition as `update-rollback` (`UpdateDatabasePorts.CreateAsync(..., rollbackStateDirectory: state)`, built only when `UpdateApplyReadiness` allows) and `ports: null` otherwise (refuses `update_apply_not_wired`).
- `ApprovalRouting.AdminCommands`: classify `update-resume` like `update-rollback` (enforced by `PrivilegeRoutingTests`).
- Remove `forward_resume_command` from `UnbuiltPrerequisites` in that change; add a Program.cs-level test that `update-resume` is not reachable while the switch is off.
Behavior (tests in `UpdateDatabaseStepsTests`, 5 new): forward only after `Done pnr`; failed reopen resumes and roles log in, no rename, `UpdateApplied` not re-written; refusals (nothing changed) for before-PNR, rolled back, applied/committed, rollback started; ambiguous stop inside the PNR step refused `point_of_no_return_ambiguous` (see OWNER-QUESTIONS OQ-LB1-1).
