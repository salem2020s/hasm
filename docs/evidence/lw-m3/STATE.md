# LW-M3 STATE (read first after any recovery)

Branch: local/LW-M3. Base: main 0ac1236a.
ALL FOUR PHASES DONE: P1 3.21, P2 3.20, P3 3.26 (unit 5038 green), P4 5.1 stage 3 plan (docs only). Final commit made. Nothing left to do except Cloud review; do not start new work.
PostgreSQL: owner-run subset of the EXISTING 0073/0074/0075 classes = 53/53 passed (see PG-EXECUTION.md). 16 new integration tests for the new code: owner run 2 = 15 passed, 1 failed (test defect in A_stale_claim_in_the_database_is_expired_and_retried_by_the_engine, fixed in the test, compiled). Run 3: RecurringRunEngineIntegrationTests 6/6 passed (exit 4, subset). All 16 new integration tests have passed on PostgreSQL (run 2 + run 3). Nothing pending for LW-M3 except Cloud review/registry/merge. Not a full-suite verification.
Files: DONE.md, NEEDS.md, METRICS.md, per-phase PLAN.md, 5.1-stage3-plan.md in docs/evidence/lw-m3/.
