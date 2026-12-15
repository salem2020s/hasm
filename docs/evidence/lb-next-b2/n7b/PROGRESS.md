# n7b P-QA progress (LOCAL EVIDENCE)

## B2-QA-1 RecurringClaimRaceInvariantTests (commit a93247d1a)
`bash scripts/test-pg/local-pg-test.sh --class RecurringClaimRaceInvariantTests --expect RecurringClaimRaceInvariantTests=3` -> strict gate PASS: executed 3, passed 3, failed 0, skipped 0.
Facts: 16 concurrent claimants on one (template, cycle) give exactly one winner; Complete/Fail/Retry respect the revision fence and racing transitions have one winner; a stale claim is taken over exactly once and a fresh claim is left alone.
Mutation proof: a temporary run that dropped the unique constraint/index on the run ledger made the 16-claimant fact fail (PostgresException 42P10, ON CONFLICT (template_id, cycle_index) found no matching unique constraint), so the single-winner guarantee rests on that unique key. The mutation line was removed again and the final 3/3 run is the committed state.

## B2-QA-2 StockLedgerReconcileInvariantTests (commit c009c781a)
`bash scripts/test-pg/local-pg-test.sh --class StockLedgerReconcileInvariantTests --expect StockLedgerReconcileInvariantTests=2` -> strict gate PASS: executed 2, passed 2, failed 0, skipped 0.
Seed 20261215 (printed by the test). 60 seeded random receipts, issues and transfers via InventoryCostingService.ReceiveAsync/IssueAsync/TransferAsync across FIFO and average items in two warehouses; ReconcileAsync is empty; on-hand per item and warehouse equals the signed sum of cost entries, the position and an independent in-test model.
Mutation proof: corrupting the stored position quantity is refused by the company database (trigger P0001 "a cost position advances by exactly one entry at a time"), so the sum cannot drift behind the engine; the test asserts that refusal and that ReconcileAsync stays empty. (First attempt expected Reconcile to report the corruption; the database refuses earlier, a stronger guard.)
