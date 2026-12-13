# LW-46 needs (items outside the allowed paths)

No migration, settings table or schema change is needed: S4 reporting and preview are computed on read from the existing audit tables; nothing is stored.

## N1. ApprovalRouting classification of the five new commands (Cloud, file outside the allowed paths)

`src/backend/Hasm.Infrastructure/Approvals/ApprovalRouting.cs` (`AdminCommands`) must classify every Admin command; `Program.cs` refuses an unclassified command at start-up and the existing `PrivilegeRoutingTests.Every_command_of_the_admin_tool_is_classified_and_every_classification_names_a_real_command` fails until the entries exist. I may not edit that file (and may not edit existing tests), so Cloud must add, next to `["audit-verify"] = Ok("read-only")`:

```csharp
["audit-export"] = Ok("read-only: READ ONLY snapshot of one stream into a new owner-only file; never changes the chain (Phase 4.6 S3b)"),
["audit-export-verify"] = Ok("read-only: offline verification of an export file, no database (Phase 4.6 S3b)"),
["audit-copy"] = Ok("verifies an export, then copies it atomically to a destination folder without overwrite; never touches the database, the chain or the source (Phase 4.6 S4)"),
["audit-retention-report"] = Ok("read-only: age and size of one audit stream; no deletion exists (Phase 4.6 S4)"),
["audit-retention-preview"] = Ok("read-only: what a policy would remove; nothing is deleted, deletion is not implemented (Phase 4.6 S4, owner question 4.6-Q1)"),
```

Until then the new commands are refused at start-up ("not classified for independent approval") and that one existing unit test fails. Everything else is implemented and unit-tested through `AuditExportCommands`, which does not depend on the Admin entry point.

## N2. NuGet restore

The worktree had no `obj/project.assets.json` (no restore, no network). See METRICS.md for how builds and tests were run.
