# Q-L33 status

| Field | Value |
|---|---|
| Work item | Q-L33: the two Lows of the Q-L30/Q-L32 Opus delta review (L7, L8) |
| Status | DELIVERED |
| Branch | `local/q-l33-install-lows` (from `local/q-l32-install-rollback` 7fadd9cc4a1c, content-identical to what the lead is integrating; the integration head did not yet contain it when work started, merge forward later) |

- **L8:** `RemoveFileIfSha256` opens with READ sharing only (new open mode `OpenExistingNoFollowDenyWrite`, FILE_SHARE_READ), so an open writer makes the open fail (refusal, nothing deleted) and no writer can start while the handle lives.
- **L7:** fake cases where a link's or a folder's OWN bytes match the expected hash, and a plain file with matching bytes whose final location differs; each must be refused, so removing the plain-file or location check fails a test.

## Evidence (LOCAL EVIDENCE; flock -o, -nodeReuse:false, -p:UseSharedCompilation=false)
- Real Windows (git archive copy, offline restore, filter `Installer|InstallTransaction`): 695 passed, 0 failed, 0 skipped, including the native test with a second write handle (refused, file kept, then deleted after the writer closes; a plain reader does not block).
- Linux same filter: 686 passed, 9 skipped (Windows-only), 0 failed.
- Full Hasm.Infrastructure.Tests: 8595 passed, 1 failed (pre-existing PhysicalEventSchemaDerivation, fixed by Q-L21 on integration), 9 skipped.
- PlanExecutionDisabledTests=4 and PlanExecutionEpochScopeTests=8 via local-pg-test.sh: 12 passed, gate PASS.
- Mutants killed: share-all open (L8); plain-file/reparse check removed from RemoveFileIfSha256 (L7); location check removed (L7).
- Note: the first native test version failed because the test itself read the file with default sharing while its writer was open (test bug, fixed); the production behaviour was as intended.
