# METRICS (S1 checkpoint) - LOCAL EVIDENCE

| metric | value |
|---|---|
| Part A items done | A1-A9 + wiring request (code head before docs 2e33b9218612377891b06f111bf5ff29941b1d67) |
| Full unit project | `dotnet test tests/unit/Hasm.Infrastructure.Tests --no-restore`: Total 7821, Passed 7821, Failed 0, Skipped 0 |
| PostgreSQL (local-pg-test.sh, strict) | MasterRecurringTemplateSqlTests 11/11, MasterRecurringLifecyclePgTests 7/7, MasterRecurringPersistenceInvariantTests 4/4, skipped 0 |
| New unit tests | store contract 3, tracking pins 2, clearing wrapper 1, return null 1, portable import 3 (2 replaced), dedup 8 |
| Mutation proofs | caught and reverted: A1 (6/11 fail), A4, A6 (2 fail), A8 (2 fail), A9 (3 fail); not run: A2/A3 (N-12) |
| Part B | not started (N-13) |
| Cost | not visible to Local; owner console only |
