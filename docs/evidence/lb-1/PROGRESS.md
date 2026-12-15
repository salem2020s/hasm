# LB-1 PROGRESS

## Slice (g) rollback-failure audit
- `UpdateAuditEvents.UpdateRollbackFailed = 2036` (free range 2036-2039), written through the existing `IUpdateAuditWriter` from `update-apply` and `update-rollback` (`UpdateApplyCommands.AuditRollbackOutcome`) when the engine returns `RollbackFailed`. Detail: `id;step;code` taken from the last `RollbackFailed` journal record (stable code only, no path or name). Best effort: an audit outage prints `audit_write_failed`, state stays RollbackFailed, roles stay blocked; a retry of `update-rollback` writes the event.
- `rollback_failure_audit` removed from `UnbuiltPrerequisites`; pin test updated (this item only).
- Tests (UpdateDatabaseStepsTests, 61/61 green locally, `dotnet test --filter UpdateDatabaseStepsTests`): apply path audits 2036 not 2032; rollback command audit + outage + retry; code range/distinctness.
- No file outside the reservation changed; no catalog/registry row needed seen (none found for 2036 in source).

## Slices d, c, b, a, e, f, h (components; wiring PENDING-CLOUD, strings stay in `UnbuiltPrerequisites`)
- (d) `UpdateOpenMarkerGuard` + pin of the CURRENT pending command set: `UpdateOpenMarkerGuardTests` 6/6. REQUEST-001.
- (c) `UpdateWindowLocks` (all-or-nothing acquire, reverse release on every path): `UpdateWindowLocksTests` 8/8. REQUEST-002.
- (b) `UpdatePreflightRunner` + apply step: `UpdatePreflightRunnerTests` 7/7. REQUEST-003.
- (a) `UpdateTrialMigration` on streamed copies, role before/after comparison, copy always dropped: unit 9/9; PostgreSQL `UpdateTrialMigrationDatabaseTests` 4/4 via `local-pg-test.sh`. REQUEST-004.
- (e) `UpdateFullHealthCheck` (database-side proofs through ports, stable failure codes): 10/10. REQUEST-005.
- (f) `UpdateForwardResume` + `UpdateResumeCommand` (ambiguous PNR stop refused): tests in `UpdateDatabaseStepsTests`. REQUEST-006, OQ-LB1-1.
- (h) `UpdateCommitRelease` + `UpdateCommitCommand`/`UpdateReleaseCommand` (trust hook before commit record, owned copies only, journal archived by rename): `UpdateDatabaseStepsTests` 72/72 total. REQUEST-007.
- All LOCAL EVIDENCE; Windows behaviour NOT VERIFIED.
