# LW-M3 METRICS (consolidated)

Branch local/LW-M3, base main 0ac1236a. Commits: 4 phase commits (3.21, 3.20, 3.26) plus the final 5.1 plan/metrics commit.

| Phase | New production files | New test files | New tests (cases) | Unit project total after |
|---|---|---|---|---|
| 3.21 recurring run engine | 2 (`RecurringRunEngine.cs`, `RecurringRunLedgerStore.cs`) | 1 | 35 | 4856 |
| 3.20 reconciliation manager | 2 (`ReconciliationSessionRules.cs`, `ReconciliationSessionManager.cs`) | 1 | 56 | 4912 |
| 3.26 print template backend | 2 (`PrintTemplateRendering.cs`, `PrintTemplateLifecycle.cs`) | 1 | 126 | 5038 |
| 5.1 stage 3 | 0 (docs only: `5.1-stage3-plan.md`) | 0 | 0 | 5038 |
| Total | 6 | 3 | 217 | 5038 (start 4821), 0 failed, 0 skipped |

Existing files changed: none (production, tests, migrations, protected paths). `PermissionCatalog.cs` untouched (see NEEDS N-320-1, N-326-4).
Mutation checks (seen): 3.20 two mutations caught by 2 tests; 3.26 two mutations caught by 8 tests; 3.21 one defect found by a test (scan limit) and fixed. Other rules not mutation-checked.
Builds: `dotnet build` of the unit test project succeeded each time (baseline warnings only, none from the new files that I saw; the warning stream is very large and was not scanned in full, so "no new warnings" is NOT VERIFIED).
PostgreSQL (owner-run `run-oneshot.sh`, reported by the owner, subset): **53 total, 53 passed, 0 failed, 0 skipped; test duration 158 s; wall clock 285.038 s; 0 leftover sessions; cleanup ok; exit 4 expected for a subset.** Classes: the EXISTING `BankReconciliationTests`, `RecurringRunLedgerTests`, `PrintTemplateTests`. This verifies the pre-existing services and schemas 0073 to 0075, NOT the new LW-M3 engine/manager/lifecycle/adapters, and is not a full-suite verification.
Integration tests written afterwards for the new code: 16 (`RecurringRunEngineIntegrationTests` 6, `ReconciliationSessionManagerIntegrationTests` 5, `PrintTemplateLifecycleIntegrationTests` 5); built, discovered, skipped locally (gate closed): **0 executed against PostgreSQL**.
Owner-run 2 (reported): the 16 new integration tests: **15 passed, 1 failed, 0 skipped (dotnet 27 s)**; the failure was a test defect (window back-fill counted in an assertion), fixed in the test, re-run pending. First PostgreSQL evidence for the new engine, manager and lifecycle (not the full suite).
Owner-run 3 (reported): `RecurringRunEngineIntegrationTests` after the test fix: **6/6 passed, 0 failed, 0 skipped, 27 s (script 33 s), 0 leftover sessions, cleanup ok, exit 4 (subset passed)**. All 16 new integration tests have now passed on PostgreSQL (10 + 5 in run 2, 6 in run 3), in separate runs; not a full-suite verification.
NOT RUN: the rest of the integration suite, frontend, tools tests, any load test.
Open questions for the lead: see `NEEDS.md` (N-321-1..4, N-320-1..7, N-326-1..7, plus the 5.1 requests in section 9 of the plan).
