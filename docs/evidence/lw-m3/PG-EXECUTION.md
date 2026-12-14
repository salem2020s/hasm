# LW-M3 PostgreSQL integration execution

## Run 1 (owner-run, VERIFIED by the owner's report; I did not see the raw output)
Command: `scripts/test-pg/run-oneshot.sh --build --filter "FullyQualifiedName~BankReconciliationTests|FullyQualifiedName~RecurringRunLedgerTests|FullyQualifiedName~PrintTemplateTests"`, disposable cluster only (127.0.0.1:5433, own temp root, fresh credentials).
Reported result: **total 53, passed 53, failed 0, skipped 0**; test duration 158 s; wall clock 285.038 s; zero remaining database sessions; cluster and credentials cleaned up; exit code 4 = expected for a passing SUBSET. Evidence on the owner's machine: `/tmp/hasm-pg1-results-OhKaxm` (not inspected by me).
(Before this, my own attempt ran the same classes without the gate: 40 skipped, nothing verified; a second owner attempt exited 2 because another run held the worktree lock. Both superseded by this run.)
The per-class split of the 53 was not reported to me; from the listing of my earlier runs the classes hold 40 (`BankReconciliationTests`), 8 (`RecurringRunLedgerTests`) and presumably 5 (`PrintTemplateTests`): that split is inferred, only the total is reported.

## What that run covers and what it does NOT (important)
| Code | Covered by run 1? | By what |
|---|---|---|
| `RecurringRunLedgerService`, schema 0073 | YES (existing tests) | `RecurringRunLedgerTests` |
| `BankReconciliationService`, schema 0074 | YES (existing tests) | `BankReconciliationTests` |
| `PrintTemplateService`, schema 0075 | YES (existing tests) | `PrintTemplateTests` |
| NEW LW-M3 code: `RecurringRunEngine`, `RecurringRunLedgerStore`, `ReconciliationSessionManager`, `BankReconciliationServicePort`, `PrintTemplateLifecycle`, `PrintTemplateServicePort`, renderer/validator | **NO**: run 1 ran only the pre-existing classes. Their direct coverage so far is the 217 unit tests against fakes. |
| Full integration suite, other projects, frontend | NO. This is a SUBSET run; no full-suite verification is claimed. |

## Run 2 (owner-run, reported by the owner; the new LW-M3 integration tests): 15 of 16 passed, 1 failed
Command: `scripts/test-pg/run-oneshot.sh --build --filter "FullyQualifiedName~RecurringRunEngineIntegrationTests|FullyQualifiedName~ReconciliationSessionManagerIntegrationTests|FullyQualifiedName~PrintTemplateLifecycleIntegrationTests"`. Reported: **total 16, executed 16, passed 15, failed 1, skipped 0**, dotnet duration 27 s (script 33 s), 0 leftover sessions, cluster destroyed, exit 1 (script: "Not clean"). Results `/tmp/hasm-pg1-results-aNwdnd` (not inspected by me).
The single failure was `RecurringRunEngineIntegrationTests.A_stale_claim_in_the_database_is_expired_and_retried_by_the_engine`: expected 1 factory call, got 31. Root cause: a TEST defect (no production defect): the test used a catch-up window of 3660 days, so the same pass, after expiring and retrying the stale cycle 0, legitimately back-filled 30 further cycles (cap 31 per pass). The engine behaved as designed. Fix: the test now counts factory calls for cycle 0 only (must be exactly 1) and still checks attempt = 2 in the database. The corrected test compiles (discovered, skipped locally) but has NOT been re-run on PostgreSQL: a re-run is needed. So the 15 passing tests (two-engine race, idempotent pass, retry bound, duplicate document id refused, unregistered/paused no-ops, the whole reconciliation manager group C1 to C5 and the whole print template lifecycle group, including the byte-exact body round trip) are the first real-PostgreSQL evidence for the new manager, lifecycle and the recurring engine.

## Run 3 (owner-run, reported): the corrected recurring engine class, 6 of 6 passed
Command: `scripts/test-pg/run-oneshot.sh --build --filter "FullyQualifiedName~RecurringRunEngineIntegrationTests"`. Reported: **total 6, executed 6, passed 6, failed 0, skipped 0**, dotnet duration 27 s, script 33 s (build 2 min 39 s excluded), 0 sessions left, cluster/secrets/lock/temp removed, build 0 errors (365 baseline warnings), exit 4 = "SUBSET PASSED" (expected). Results `/tmp/hasm-pg1-results-IRt13Z` (not inspected by me).
Combined status of the 16 new integration tests: 10 (reconciliation 5 + print template 5) and 5 recurring passed in run 2, and all 6 recurring (including the corrected stale-claim test) passed in run 3: **all 16 have now passed on PostgreSQL, but in two separate runs on the same commit lineage; the three classes were not re-run together after the test fix.** Still a SUBSET: no full-suite verification, no per-class registry check was run.

## Gaps found and tests written (statuses updated by runs 2 and 3 above)
New integration test files (in my authorized paths; compile verified with `dotnet build`, discovered by the runner, and they SKIP locally because the gate is closed: 14 discovered in the `Recurring` filter run = 8 existing + 6 new):
- `RecurringRunEngineIntegrationTests.cs` (6): two engines racing on one cycle give one row/document/claim event; second pass idempotent and no back-fill by default; failure keeps reason and retries to the bound; retry completes the same row and a duplicate document id is refused by PostgreSQL; stale database claim is expired and retried; unregistered factory and paused template write nothing.
- `ReconciliationSessionManagerIntegrationTests.cs` (5): V-36 C2/C3 stored hash, statement number, parser version and raw record from the original bytes with retention, NULL statement number when the source has none, same-bytes re-import refused; C1 no principal or permission reaches no table; C1/C4 full lifecycle (suggest, difference, match, review freeze, reviewer cannot close, close without review refused); C5 reversal after review flagged by the close-time scan, close refused with the flag open, independent acknowledgement then close, no forced closure and nothing voided; unmatch through the manager frees amounts.
- `PrintTemplateLifecycleIntegrationTests.cs` (5): publish stores only validated bodies and the PostgreSQL round trip returns the exact body so the hash re-check holds; unregistered type and retired template refuse; seal fixes a concrete version once, reprint renders it after the hash re-check even with a newer version; seal refusals; no principal/permission writes nothing.
Total new: 16 integration tests, **0 executed**. They must be registered in the PostgreSQL registry and run by Cloud/owner; I may have errors in them that only a real run reveals (e.g. assumptions about `Clock`, flag acknowledgement ordering, and Arabic text round trip). Please send the output and I will fix within scope.

## Remaining gaps (not covered by any test)
- MT940/CAMT.053 import through the manager is refused by design (no test against PostgreSQL needed).
- Runtime-role (least-privilege) execution of the new managers: the new tests use the owner test principal; the existing runtime-role tests cover the services only.
- The statement-source store is a seam; no durable implementation exists to test.
- Performance/concurrency of the manager beyond the two-engine race.
