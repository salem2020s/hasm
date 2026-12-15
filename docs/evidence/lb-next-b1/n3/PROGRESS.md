# P-RES (N3) progress (LOCAL EVIDENCE)

| slice | commit | unit tests |
|---|---|---|
| N3-T1 in-memory store + 0078 rules | 09151cb70 | ReservationStoreFakeTests 26 |
| N3-T2 / N3-T3 workflow gaps, atomic reversal port, failure injection | see git log (feat(reservations) N3-T2/T3) | Workflow 10, Atomicity 13; whole Reservations namespace 142 passed, 0 skipped |

Mutation proofs (each run on the Reservations namespace, then reverted):
- removing the 30-day maximum guard in `InMemoryReservationStore.InsertAsync` -> `Thirty_day_maximum_boundary` fails;
- changing `ReversalLockOrder` (no Distinct, item-then-warehouse) -> `Lock_order_is_warehouse_then_item_and_deduplicated` and `Happy_path_locks_all_positions_before_posting_in_engine_order` fail.
Result of the mutated run: 3 failed, 139 passed; after revert see the next run in git log.

Decision: production may not implement `IReservationReversalPoster` (existing guard test), so the D-667 sequence is a static `AtomicReversalSequence` and the interface adapter is a private test class.

PENDING-CLOUD: N3-T4 SQL store, real poster, R-CAT-1 (see REQUEST-cloud.md).
