# P-QA progress (LOCAL EVIDENCE)

## PostgreSQL runs (strict wrapper, TRX gate: executed equals expected, skipped 0, failed 0)
- `bash scripts/test-pg/local-pg-test.sh --class RecurringRunLedgerInvariantTests --expect RecurringRunLedgerInvariantTests=5`: PASS 5/5 (executed 5, skipped 0). Invariants: random 90-step claim/fail/retry/complete sequence reconciles (one run per template+cycle, produced runs own distinct documents, only produced runs have a document, attempts equal retries, audit events equal transitions, revisions match); a produced run is final in the database; one document cannot belong to two runs by direct SQL; state-skipping updates refused; racing completions produce one document and one event.
- `... --class ReservationResolutionInvariantTests --expect ReservationResolutionInvariantTests=5`: PASS 5/5 against the in-memory store. This is NOT a PostgreSQL result: 0078 is not installed and its schema constants exist only as a candidate. PostgreSQL run: PENDING-CLOUD (Cloud derives a class overriding `CreateStore` with the SQL store).

## Mutation proofs
- Reservation invariants: counting released rows in the active sum was caught by `Racing_releases_..._free_the_quantity_once` (1 failed), reverted, 5/5 again.
- Recurring run ledger invariants: no mutation applied. The invariants are enforced by the installed 0073 triggers and the ledger service; mutating either needs a migration or a file outside the admitted scope. The tests assert the database refusals themselves (a missing guard would fail them), which is the available proof.
- Phase mutation proofs: n1 (recurring), n2 (report designer), n3 (reservations), n4, n5, n6 progress files each list theirs.

## Unit counts (Hasm.Infrastructure.Tests, all passed, 0 skipped)
| scope | filter | passed |
|---|---|---|
| whole unit project | none | 6986 |
| P-REC new tests | Tests.Recurring | 123 |
| P-RES new tests | Tests.Reservations | 142 |
| P-RPT new tests | Tests.Reporting | 79 |
| P-FXS | FxRates, Lw19, FxContract | 112 |
| P-PUR | Purchas, LandedCost, ExpectedTax | 145 |
| P-SAL | Tests.Sales, SalesReturn, CreditLimit | 73 |

## PENDING-CLOUD
- N7-T1..T3 (need installed schemas); PostgreSQL run of ReservationResolutionInvariantTests after 0078.
