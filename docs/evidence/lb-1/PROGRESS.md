# LB-1 PROGRESS

## Slice (g) rollback-failure audit
- `UpdateAuditEvents.UpdateRollbackFailed = 2036` (free range 2036-2039), written through the existing `IUpdateAuditWriter` from `update-apply` and `update-rollback` (`UpdateApplyCommands.AuditRollbackOutcome`) when the engine returns `RollbackFailed`. Detail: `id;step;code` taken from the last `RollbackFailed` journal record (stable code only, no path or name). Best effort: an audit outage prints `audit_write_failed`, state stays RollbackFailed, roles stay blocked; a retry of `update-rollback` writes the event.
- `rollback_failure_audit` removed from `UnbuiltPrerequisites`; pin test updated (this item only).
- Tests (UpdateDatabaseStepsTests, 61/61 green locally, `dotnet test --filter UpdateDatabaseStepsTests`): apply path audits 2036 not 2032; rollback command audit + outage + retry; code range/distinctness.
- No file outside the reservation changed; no catalog/registry row needed seen (none found for 2036 in source).
