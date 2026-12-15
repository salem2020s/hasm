# LB-1 PLAN (phase 4.4 update-apply readiness components)

Base: 2224d4f0b. All slices built as components; Cloud wiring PENDING-CLOUD (REQUEST-001..007). No slice is activation.

| Slice | Item | State |
|---|---|---|
| g | rollback-failure audit (event 2036) | DONE; string removed from UnbuiltPrerequisites |
| d | `UpdateOpenMarkerGuard` + pending-set pin | DONE (6 tests); REQUEST-001 |
| c | `IUpdateWindowLocks` + steps | DONE (8 tests); REQUEST-002 |
| b | `UpdatePreflightRunner` + apply step | DONE (7 tests); REQUEST-003 |
| a | trial migration, streamed copies, role comparison | DONE (9 unit, 4 PG); REQUEST-004 |
| e | `UpdateFullHealthCheck` | DONE (10 tests); REQUEST-005 |
| f | `UpdateForwardResume` + Admin command class | DONE (5 tests); REQUEST-006; OQ-LB1-1 |
| h | `UpdateCommitRelease` + Admin command classes | DONE (7 tests); REQUEST-007 (previous-version release undecided) |

Cloud-owned: `runtime_grants_after_migration`, final emptying of `UnbuiltPrerequisites`, Program.cs wiring, backend.yml registry line for `UpdateTrialMigrationDatabaseTests` (4).
