# Reservation posting guard: design and full-enumeration test spec (D-647; SPEC ONLY, no code, no protected file changed)

Basis: contract section 6 item 3 and section 10; Q-R7 design `RESERVATION-REVERSAL-CONFLICT-DESIGN.md`. Enumerated by grep on `feature/batch-1-2-cloud` (line numbers of `InventoryCostingService.cs` unless noted); runtime reachability NOT VERIFIED.

## 1. Single guard point
`AppendEntryAsync` (line 255) is the only writer of cost entries. Direct callers (every one must be in the reviewed list, the test fails otherwise):
| # | Caller | Line | Direction | Guard expected |
|---|---|---|---|---|
| 1 | `ReceiveAsync` | 363 | inflow | none |
| 2 | `IssueAsync` (`EnsureIssue...`) | 384 | outflow | `stock_reserved` |
| 3 | `IssueAsync` second path | 393 | outflow | `stock_reserved` |
| 4 | `TransferAsync` (in leg) | 448 | inflow | none |
| 5 | `TransferAsync` (out leg, via the helper at 384/393 path) | n/a | outflow | `stock_reserved` |
| 6 | `ReverseAsync` inflow-undo | 510 | inflow | none |
| 7 | `ReverseAsync` outflow-undo | 536 | outflow of a receipt reversal | `stock_reserved` unless an explicit resolution (Q-R7) |
| 8 | `AppendEpochEntryAsync` (Epoch.cs:29) | | either | `stock_reserved` for outflows; refuse or resolve per review |
| 9 | `WriteEpochOperationAsync` (Epoch.cs:107) | | either | as 8 |
Row 5 needs re-reading (the transfer out leg reuses the issue helper; confirm at implementation).

## 2. Document callers (all reach row 2, 3, 5 or 7)
`StockPosting.cs:363,375` (issue; `:375` is the covered part under the negative-stock exception), `:387` (transfer), `StockPosting.Reversal.cs:98`, `StockAdjustment.cs:321` (shortage issue), `:449,:451` (adjustment reversal legs), stocktake shortages via the adjustment path (`StocktakeService`, NOT VERIFIED), `TrackingReassignment` (no costing call, no guard; test asserts it).

## 3. Test spec (unit source scan plus PostgreSQL facts; counts for the guard slice)
* T1 source-scan test (unit, like the S3h scan): every occurrence of `AppendEntryAsync(` and `AppendEpochEntryAsync(` outside the reviewed table above fails; a new occurrence requires adding a row and a guard decision. Expected 1 fact.
* T2 per-path PostgreSQL facts, one per row 2, 3, 5, 7, 8, 9 and each document caller (issue, transfer, adjustment shortage, stocktake shortage, document reversal, adjustment reversal): with an active reservation covering the quantity the path is refused `stock_reserved`, with an expired or released one it succeeds; tracked items unaffected. Expected 12 facts.
* T3 negative-stock exception: a posting approved under it does not widen: the covered part is guarded, the uncovered remainder never overrides a reservation. 2 facts.
* T4 Q-R7: reversal with a valid resolution succeeds and R1 holds, with a stale or insufficient resolution is refused with no change, without the release code is refused. 4 facts.
* T5 race: reservation create racing issue on one position, never both succeed (two sessions). 1 fact.
* T6 gate OFF and no table: guard is a no-op and the existing costing tests are unchanged. 1 fact (existing suite).
Total new: 1 unit + 20 PostgreSQL facts, NOT RUN; counts pinned in the registry when implemented.
