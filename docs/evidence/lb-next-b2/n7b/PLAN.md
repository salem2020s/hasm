# n7b P-QA plan (Batch 2)
Two PostgreSQL invariant classes under tests/integration/Hasm.Database.IntegrationTests/Invariants, run only through scripts/test-pg/local-pg-test.sh class-exact with explicit --expect (classes are not in the Cloud registry): RecurringClaimRaceInvariantTests (3 facts), StockLedgerReconcileInvariantTests (2 facts).
