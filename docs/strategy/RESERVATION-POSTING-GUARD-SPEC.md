# Reservation posting guard: design and full-enumeration test spec (D-647; SPEC ONLY, no code, no protected file changed)

Basis: contract section 6 item 3 and section 10; Q-R7 design `RESERVATION-REVERSAL-CONFLICT-DESIGN.md`. Enumerated by grep on `feature/batch-1-2-cloud` (line numbers of `InventoryCostingService.cs` unless noted); runtime reachability NOT VERIFIED.

## 1. Single guard point
`AppendEntryAsync` (line 255) is the only writer of cost entries (the INSERT and the position UPDATE at lines 272 and 283 are inside it; review grep found no other raw writer). Direct call sites (every one must be in the reviewed list, the scan fails otherwise):
| # | Call site | Line | Direction | Guard expected |
|---|---|---|---|---|
| 1 | `ReceiveAsync` | 363 | inflow | none |
| 2 | `OutflowAsync` helper, FIFO branch | 384 | outflow | `stock_reserved` |
| 3 | `OutflowAsync` helper, average branch | 393 | outflow | `stock_reserved` |
| 4 | `TransferAsync` in leg | 448 | inflow | none |
| 5 | `ReverseAsync` inflow-entry (reversing an outflow) | 510 | inflow | none |
| 6 | `ReverseAsync` outflow-entry (reversing an inflow: receipt, transfer destination, adjustment receipt-back) | 536 | outflow | `stock_reserved`, resolution per the Q-R7 design |
| 7 | `AppendEpochEntryAsync` (Epoch.cs:29): NO production caller (only `PlanExecutionEpochScopeTests`) | | either | guarded anyway (outflow) |
| 8 | `WriteEpochOperationAsync` (Epoch.cs:107), called in production only by `CompensationPlanExecutor.cs:266` (storno and rebook entries can be outflows) | | either | `stock_reserved` for outflows; refuse or resolve per review |
`OutflowAsync` (rows 2 and 3) serves BOTH `IssueAsync` (line 396) and the transfer out leg of `TransferAsync` (line 425), so the transfer out leg is not a separate call site (the earlier "row 5, needs re-reading" is closed).

## 2. Callers of the engine (all reach rows 1-8)
Outflow: `StockPosting.cs:363,375` (issue; 375 is the covered part under the negative-stock exception), `:387` (transfer), `StockAdjustment.cs:321` (shortage), stocktake shortages through the adjustment path (`StocktakeService`, NOT VERIFIED beyond that), commercial deliveries and returns reach `StockPosting` through stock documents (named explicitly: same guard). Inflow (listed so the reviewed list is complete, no guard): `StockPosting.cs:348`, `StockAdjustment.cs:327`. Reversals: `StockPosting.Reversal.cs:98`, `StockAdjustment.cs:449,451` (reversing an issue-type is an INFLOW and unguarded; reversing a receipt-type is row 6). Epoch: `CompensationPlanExecutor.cs:266`. `TrackingReassignment` has no costing call and no guard (the test asserts it).

## 3. Test spec (unit source scan plus PostgreSQL facts; counts for the guard slice)
* T1 source-scan test (unit, like the S3h scan): every occurrence of `AppendEntryAsync(`, `AppendEpochEntryAsync(` and `WriteEpochOperationAsync(` outside the reviewed table above fails, AND any `INSERT INTO` on the cost-entry table or `UPDATE` of the cost-position quantity outside `AppendEntryAsync` fails (a new raw writer must not bypass the guard unnoticed); a new occurrence requires adding a row and a guard decision. Expected 1 fact.
* T2 per-path PostgreSQL facts, one per row 2, 3, 6, 7, 8 (plus the transfer out leg through the helper) and each document caller (issue, transfer, adjustment shortage, stocktake shortage, document reversal, adjustment reversal): with an active reservation covering the quantity the path is refused `stock_reserved`, with an expired or released one it succeeds; tracked items unaffected. Expected 12 facts.
* T3 negative-stock exception: a posting approved under it does not widen: the covered part is guarded, the uncovered remainder never overrides a reservation. 2 facts.
* T4 Q-R7: reversal with a valid resolution succeeds and R1 holds, with a stale or insufficient resolution is refused with no change, without the release code is refused. 4 facts.
* T5 race: reservation create racing issue on one position, never both succeed (two sessions). 1 fact.
* T6 no table: guard is a no-op and the existing costing tests are unchanged (existing suite). T7 (review M-4) table exists and the API gate is OFF: an issue that would leave reserved quantity uncovered is still refused `stock_reserved`. 1 fact.
Total new: 1 unit + 20 PostgreSQL facts (T2 12 + T3 2 + T4 4 + T5 1 + T7 1), NOT RUN; counts pinned in the registry when implemented.
