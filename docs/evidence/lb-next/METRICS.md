# Metrics (LOCAL EVIDENCE)

| date | scope | result |
|---|---|---|
| 2026-12-16 | PG: MasterRecurringTemplateSqlTests / LifecyclePgTests / PersistenceInvariantTests | 15/15, 7/7, 4/4 executed, 0 skipped, 0 failed (strict gate) |
| 2026-12-16 | Unit: full Hasm.Infrastructure.Tests, `dotnet test tests/unit/Hasm.Infrastructure.Tests --no-restore --no-build -v q` (after Stage 1) | Passed 7920, Failed 0, Skipped 0, Total 7920 (about 2 m 7 s; base 7821, about 99 new) |
| 2026-12-16 | PG: Master2ReportDesignerAuthorizationPgTests (`bash scripts/test-pg/local-pg-test.sh --class Master2ReportDesignerAuthorizationPgTests --expect Master2ReportDesignerAuthorizationPgTests=8`) | 8/8 executed, 0 skipped, 0 failed; wrapper run duration 25 s (test 21 s) after a 34 s build; one build attempt first failed to compile (my own naming errors), fixed. Console cost is not visible to Local |
