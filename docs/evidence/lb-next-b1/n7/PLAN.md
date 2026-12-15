# P-QA plan (N7-T4)

- RecurringRunLedgerInvariantTests: PostgreSQL invariants over the existing 0073 recurring run ledger, run through scripts/test-pg/local-pg-test.sh (class not in the Cloud registry yet, so `--expect` is explicit).
- ReservationResolutionInvariantTests: reservation invariants written as a store contract (in-memory fake now; Cloud overrides the single `CreateStore` factory with the SQL store once 0078 is installed). PostgreSQL run PENDING-CLOUD.
- Mutation proofs and unit counts of every phase recorded in n7/PROGRESS.md.
- N7-T1..T3 deferred (need installed schemas), PENDING-CLOUD.
