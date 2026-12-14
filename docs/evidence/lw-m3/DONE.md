# LW-M3 DONE (honest status)

## Final analysis of the PostgreSQL results of the 16 new integration tests (run 2, owner-run, reported)
- Counts: total 16, executed 16, passed 15, failed 1, skipped 0. Duration: 27 s in `dotnet test`, 33 s for the script (build 2 min 3 s excluded). Cleanup: 0 test sessions left, cluster data/secrets/lock/temp removed, run processes gone (exit 1 only because the script requires 0 failed).
- Production defects found by the 15 passing tests: none. Production defects found by the 1 failing test: none. Analysis of the failure: the engine did exactly what its policy says (window 3660 days, cap 31 per pass: cycle 0 expired and retried, then 30 later cycles produced); the test wrongly asserted a total factory-call count of 1.
- Disclosure about the fix: I CHANGED an assertion of my own new test (total calls `f.Calls == 1` became calls for cycle 0 `== 1`). This is not a weakening of an existing test (the test is new, from the previous checkpoint) and the check that matters is kept and made precise: the crashed cycle is produced exactly once and its database attempt is 2. The wider fact (later cycles are produced in the same pass) is now explicit in a comment. No other assertion was touched; no existing test was edited.
- Coverage gaps (unchanged, see PG-EXECUTION.md): the corrected test is not re-run; least-privilege runtime-role execution of the new managers; no durable statement-source store; MT940/CAMT refused; full suite not run.
- OUTCOME (run 3, owner-run, reported): `RecurringRunEngineIntegrationTests` 6/6 passed in 27 s (script 33 s), 0 sessions left, cleanup ok, exit 4 (subset). With run 2 this makes all 16 new integration tests passed on PostgreSQL (in two separate runs); no full-suite claim.
- (Superseded) exact command that was requested (owner-run, disposable cluster, subset): `scripts/test-pg/run-oneshot.sh --build --filter "FullyQualifiedName~RecurringRunEngineIntegrationTests"` (expect 6 passed; exit 4 for a passing subset), or with all three class names joined by `|` to re-run the 16 (expect 16 passed).

PostgreSQL addendum (see PG-EXECUTION.md): the pre-existing 0073/0074/0075 service classes passed 53/53 in an owner-run subset; the NEW code (engine, manager, lifecycle, adapters) has only unit coverage (fakes) plus 16 newly written, compiled but NOT yet executed PostgreSQL integration tests. Wherever "NOT VERIFIED: PostgreSQL behaviour of the adapters" appears below, it still holds for the new code.

## 5.1 stage 3 load validation: DONE as a written plan only
`docs/evidence/lw-m3/5.1-stage3-plan.md`: scenario catalogue (read, write, mixed, contention, overlays, capacity, endurance), proposed thresholds (all marked as proposals pending OD-PERF), data-volume model S0 to S3, run procedure, operator checklist, requests to Cloud. No code in `tools/` (protected). NOT VERIFIED: everything in it (nothing was implemented or run).

## 3.26 print template backend: DONE (code + unit tests), no endpoints/UI/wiring
New files: `PrintTemplates/PrintTemplateRendering.cs`, `PrintTemplates/PrintTemplateLifecycle.cs`, `tests/unit/.../PrintTemplateRenderingTests.cs` (126 test cases incl. theories). `PrintTemplateService.cs` untouched.
Verified (seen): build ok; `PrintTemplateRenderingTests` 126/126; whole `Hasm.Infrastructure.Tests` 5038/5038.
Defects found by my own tests: (a) test banned-token false positive ("Expression" in "RegularExpressions") fixed in the test; no production defect surfaced. Hardening made while writing: regex enumeration moved inside the timeout guard.
Mutation check (seen): removing HTML encoding and the publish-time validation made 8 tests fail; restored, green.
NOT VERIFIED: PostgreSQL behaviour of the adapter `PrintTemplateServicePort`; real browser/printer rendering; Arabic shaping/layout; any PDF output.

## 3.20 bank reconciliation service layer: DONE (code + unit tests), NOT activated
New files: `BankReconciliation/ReconciliationSessionRules.cs`, `BankReconciliation/ReconciliationSessionManager.cs`, `tests/unit/.../ReconciliationSessionManagerTests.cs` (56 tests). No existing file changed (so no minimal-diff list).
Conditions: C1 principal+permission seam, C2 hash+retain original bytes, C3 statement number only from the source (evidenced in every raw record), C4 explicit state machine with no forced closure, C5 scan at review and close plus open-flag gate. Existing PostgreSQL enforcement of C4/C5 is untouched.
Verified (seen): build ok; `ReconciliationSessionManagerTests` 56/56; whole `Hasm.Infrastructure.Tests` 4912/4912.
Mutation check (seen): disabling the permission check and removing the close-time scan made 2 tests fail (`C1_EachOperationNeedsItsOwnPermission`, `C5_ScanRunsBeforeTheCloseAndAFailedScanRefusesIt`); restored, green. Other rules NOT mutation-checked.
NOT VERIFIED: any PostgreSQL behaviour; the adapter `BankReconciliationServicePort`; MT940/CAMT paths (refused, see NEEDS N-320-2).

## 3.21 recurring run engine: DONE (code + unit tests)
New files: `Recurring/RecurringRunEngine.cs`, `Recurring/RecurringRunLedgerStore.cs`, `tests/unit/.../RecurringRunEngineTests.cs` (35 tests). No existing file changed.
Verified (seen): build 0 errors; `RecurringRunEngineTests` 35/35; whole `Hasm.Infrastructure.Tests` 4856/4856 passed.
Defect found by my own test and fixed: the scan limit was checked mid-run, after cycles were already claimed; now the scan completes before any write (test `ScanLimitFailsClosedWithoutRunningAnything` failed first, passes after).
"Test fails without the code": tests exercise only the new types (they do not compile without them); behavioural rules were checked by the red/green above for the scan limit only. NOT VERIFIED: mutation checks of the other rules.
NOT VERIFIED: the PostgreSQL adapter `RecurringRunLedgerStore` (delegation only, no PostgreSQL run); real IANA time zone ids (tests use custom zones, the host tzdata was not inspected).
