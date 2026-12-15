# PostgreSQL expected-count registry request for the Q-R7 posting guard facts (DP-02 bookkeeping; NOT applied)

> RENUMBERED (D-668, 2026-12-15): company numbers in this document follow the dense numbering 0077 report designer (was 0078), 0078 stock reservations (was 0079), 0079 recurring template (was 0080), 0080 reversal dimension guard (was 0081), 0081 FX rate sources (was 0082), 0082 indexed audit evidence (was 0086). The scratch placeholders 0077/0083/0084/0085 named in older text are no longer needed (0076..0082 are contiguous). Hashes quoted here are the CURRENT ones of the r5 package; counts are unchanged.

`.github/workflows/backend.yml` is protected and is NOT edited here. Date 2026-12-15. Nothing was executed (PG NOT RUN: the authoring VM must not run PostgreSQL facts); counts come from source discovery and equal `dotnet test --list-tests` of the built integration project (19 discovered, 0 build errors).

## 1. Patch

`patches/pg-tests-qr7-guard.patch`, sha256 `aaef09edb4bf7c3291f9c8e207fe837b9978bd145d889da0e0d14cbaea24d953`: ONE new file `tests/integration/Hasm.Database.IntegrationTests/ReservationPostingGuardFacts.cs` (tests only, no SQL, no migration, no protected file). It applies (`git apply --check` verified) on the tree that carries, in order: the S6 patch, placeholders 0077/0083/0084/0085, the six chain patches 0077..0082 (0078 is REQUIRED: the facts read the reservation table and the runtime-privilege SELECT row), `integration-pins-0077-0082.patch` and `pg-tests-0077-0082.patch`. Base: `origin/feature/batch-1-2-cloud` at 8b5d5435c (reviewed head; the patch was revised after review qr7-guard-pgfacts-review-2026-12-15: H-1, M-1, L-1..L-4) (includes the merged guard `ReservationPostingGuard.cs`, `InternalsVisibleTo Hasm.Database.IntegrationTests` already present).

## 2. New classes and counts (source discovery of `[PostgresFact]` / `[PostgresRoleFact]`, no theories)

| Class | Facts | Kind | Harness |
|---|---|---|---|
| ReservationPostingGuardFacts | 17 | PostgresFact | NegativeStockTestBase (costing, document posting, reversal, adjustment, stocktake, negative stock) |
| ReservationPostingGuardCompensationFacts | 2 | PostgresRoleFact | CompensationPlanTestBase (real runtime role, executor grant, as CompensationPlanExecutorTests) |
| **Total** | **19** | | |

The abstract `ReservationGuardTestBase` and the static `ReservationGuardSql` have no facts.

## 3. Proposed registry lines (NOT applied; raise-only)

```
                # Q-R7 posting guard facts (patch pg-tests-qr7-guard.patch; PostgreSQL company chain 0078 required); counts by source discovery, NOT YET EXECUTED, the lead verifies with cloud-validate.sh and corrects a line if discovery or execution differs
                "ReservationPostingGuardFacts": 17, "ReservationPostingGuardCompensationFacts": 2,
```
Arithmetic from the actual base: `origin/feature/batch-1-2-cloud` header = 3634. The S6 patch raises it to 3747 (as recorded in PG-REGISTRY-REQUEST-0077-0082.md and read from the patched throwaway tree), the 0077-0082 request adds 34 (3781), this request adds 19: **3800**. If the Local V2 requests (+1 and +13 in section 5 of the 0077-0082 request, final 3795) are applied too, the header is 3795 + 19 = **3814**. Recompute from the actual base at apply time.

## 4. What each fact proves and the mapping to the spec (RESERVATION-POSTING-GUARD-SPEC.md section 3)

Draft stubs 20 became 19 real facts plus 1 documented gap.
- T2 (12 in the spec): authored 11 (FIFO row 2, average row 3, transfer out leg, adjustment shortage, stocktake shortage with a surplus line refused as a whole, stock document issue, document reversal of a receipt row 6, adjustment reversal of a receipt type, expired or released does not block incl. the exact expiry boundary by the production predicate, tracked items and isolation, inflows never guarded). Each refusal asserts `stock_reserved`, that the costing ledger (entries, operations, layers, consumptions, positions, audit), document counts and the position are unchanged, and, where the path allows, that the same posting succeeds after the ORDINARY release (until the D-662 resolution workflow exists).
- T3 (2): covered part guarded; reserved equals on hand, the exception issue is refused whole (no obligation, journal, stock change) and posts after the release.
- T4 (2 of the spec's 4; see section 5 item 7): engine-level reversal refusal names both reservation ids and `after=0 reserved=7`, changes nothing; partial release still refused, full release lets the retry succeed.
- T5 (1): two orders of a position-lock race, creator and issue never both succeed (H-1 fixed: the test-local creator is a raw owner transaction taking the same `FOR UPDATE` position-row lock, no audited transaction; order 1 now uses the ENGINE's own issue holding the lock uncommitted (L-1), order 2 is the discriminating half; the store does not exist yet, so this proves the ENGINE side of the protocol, not a store).
- T7 (1): table present, issue refused; the gate assertion only pins the DEFAULT of `ReservationGate` (L-2): the engine is built without any gate, so no wiring is tested.
- M-2 (2, role facts): back-dated receipt with a reservation on the transfer destination succeeds (the storno dips W2 from 5 to 0 mid-plan, end-of-plan 5 covers the reservation 5); a reservation of 6 against the 5 the plan ends with is refused `stock_reserved` and the footprint (row counts, positions digest, entries digest, plan status) is byte-identical.

## 5. Documented stubs, gaps and deviations from the draft (honest list)

1. L-4 (`T2_adjustment_reversal_order_L4_conservative_refusal`): NOT authored. It needs one adjustment with a receipt-back AND an issue-back on the SAME position; a stocktake refuses a duplicate item (`duplicate_item`, StocktakeModel), and an adjustment has one warehouse, so the situation cannot be built. No rule was invented. The nearest observable property (a refused reversal of an adjustment with mixed lines is atomic) is covered by the stocktake-with-surplus fact (posting side) and the adjustment-reversal fact. If the owner wants L-4 as written, a design change (two lines per item) would be needed first.
2. `T2_tracked_items_unaffected` was renamed `T2_tracked_items_cannot_hold_reservations_and_other_positions_are_unaffected`: the engine refuses a tracked item (`tracked_item_not_supported_yet`) before any reservation read, and the 0078 insert guard refuses a reservation of a tracked item; the fact asserts those two and the isolation by item and warehouse. A tracked issue that "succeeds regardless of reservations" does not exist yet.
3. `T2_stocktake_shortage_refused_through_the_adjustment_path` and `T2_adjustment_shortage_refused` are the same code path (adjustments are only generated from stocktakes); the second was authored as a mixed shortage plus surplus posting to make it a distinct fact.
4. `M2_back_dated_issue_leaving_reserved_stock_uncovered_is_refused_and_rolls_back_the_plan` was renamed `M2_plan_ending_with_a_position_below_its_reservations_is_refused_and_rolls_back_the_plan`: the cost-only replay scenario of the executor tests does not change quantities, so the end-of-plan refusal is exercised with an over-reservation (6 against the final 5), not with a back-dated issue; a quantity-changing plan (an Issue event) was not authored because that executor scenario has no existing harness to copy and was not verifiable here.
5. The expired-reservation fixtures switch the 0078 insert row trigger off and on again inside one owner transaction (the insert guard refuses an already expired reservation, review L-4); the boundary probe rolls its row back.
6. NOT VERIFIED: execution of every fact (expected SQLSTATE-free assertions were derived by reading the engine, the 0078 candidate and the existing harness); the runtime-role facts need the role-capable cluster and the 0078 runtime SELECT privilege row (otherwise the guard fails closed with `reservation_check_unavailable`, QR7-GUARD-FOLLOWUPS M-1); the T5 timing uses a 500 ms queueing delay and 60 s limits (correctness does not depend on the delay, only the "waits for the lock" assertion does); error-detail format `after=0 reserved=7` is the guard's own `Detail` string.
7. (M-1) D-662 REQUIRES a maker-checker resolution workflow (stored resolution record, stale check; 0078 carries the tables and the release-kind-2 trigger); it is NOT built in application code. The spec's T4 had 4 facts (valid resolution succeeds with R1; stale or insufficient resolution refused with no change; without the release code refused); only the 2 current-behaviour facts (refusal naming the reservations, ordinary release then retry) are authored. TRACKER ROW: item T4-resolution | the 3 resolution facts (success with R1, stale/insufficient refused, no release code refused) | owner slice: the D-662 resolution service slice (application code over 0078) | status OPEN until that service exists.
8. (L-3) TRACKER ROW: item T2-document-transfer | no fact for the stock-document transfer caller (StockPosting.cs:387; same engine out leg as `T2_transfer_out_leg_refused_through_the_helper`) | owner slice: next revision of this patch | OPEN. TRACKER ROW: item M2-back-dated-issue | a quantity-changing back-dated issue plan refused at end of plan | owner slice: executor harness with an Issue event | OPEN.
9. (L-4) Two facts use over-reservation fixtures (5 reserved on an empty W2; 6 reserved against 5); the 0078 insert trigger permits them; a later database coverage rule would require reworking them (noted in the class comment).
