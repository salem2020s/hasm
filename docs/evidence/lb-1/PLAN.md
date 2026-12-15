# LB-1 PLAN (phase 4.4 update-apply readiness components)

Base: 2224d4f0b. Order (assignment): (g), (d), (c), (b), (a), (e), (f), (h). Every slice gets a review checkpoint (REVIEW-REQUEST.md with SHA range).

| Slice | Item | State |
|---|---|---|
| g | rollback-failure audit (event 2036, UpdateRollbackFailed) | DONE locally (unit green) |
| d | `UpdateOpenMarkerGuard` + pending-set pin test | DONE locally (6/6); REQUEST-001 PENDING-CLOUD |
| c | `IUpdateWindowLocks` + steps, fakes | DONE locally (8/8); REQUEST-002 PENDING-CLOUD |
| b | `UpdatePreflightRunner` + apply step | DONE locally (7/7); REQUEST-003 PENDING-CLOUD |
| a | trial migration on streamed copies, role comparison (PG facts via local-pg-test.sh) | DONE locally (unit 9/9, PG 4/4); REQUEST-004 PENDING-CLOUD |
| e | `UpdateFullHealthCheck` (schema gate + 4 proof ports) | DONE locally (10 tests); REQUEST-005 PENDING-CLOUD |
| f | forward-resume command (`UpdateForwardResume`, `Admin/Commands/UpdateResumeCommand`) | DONE locally (5 tests); REQUEST-006 PENDING-CLOUD; OQ-LB1-1 |
| h | commit / release components | queued |

Cloud-owned (never edited here): `runtime_grants_after_migration`, final emptying of `UnbuiltPrerequisites`, Program.cs wiring.
