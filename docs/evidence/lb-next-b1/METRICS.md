# LB-NEXT METRICS (LOCAL EVIDENCE; measured on this branch, nothing deployed)

| metric | value | how measured |
|---|---|---|
| Whole unit project | 6986 passed, 0 failed, 0 skipped | dotnet test tests/unit/Hasm.Infrastructure.Tests --no-build |
| Recurring tests (new folder) | 123 | filter Tests.Recurring |
| Reservations tests (new folder) | 142 | filter Tests.Reservations |
| Reporting tests (new folder) | 79 | filter Tests.Reporting |
| FX (FxRates + Lw19 + FxContract) | 112 | filter |
| Purchasing (+ landed cost, expected tax) | 145 | filter |
| Sales (+ return, credit limit) | 73 | filter |
| PG RecurringRunLedgerInvariantTests | executed 5, passed 5, skipped 0 | local-pg-test.sh strict gate |
| ReservationResolutionInvariantTests | 5 passed on the in-memory store (not PostgreSQL) | local-pg-test.sh strict gate; PG run PENDING-CLOUD |
| Mutation proofs applied and caught | N1, N2, N3 (one each at least), N4 (2), N5 (2), N6 (2), N7 (1) | per phase PROGRESS.md |
| Commits on local/lb-next for this work | see `git log` (one per slice) | |
