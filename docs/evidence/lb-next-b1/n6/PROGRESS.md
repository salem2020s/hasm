# P-SAL progress (LOCAL EVIDENCE)

## Result
- Unit filter `Tests.Sales|SalesReturn|CreditLimit`: 73 passed, 0 failed, 0 skipped (35 new in SalesTrackedLineTests, SalesReturnLineagePropertyTests, CreditLimitSeamCompletionTests).

## Technical decisions (not accounting rules)
- The existing tracking service is SQL-bound and internal, so the planners are pure and take read-only facts; the rules and refusal strings are those of the ledger (rows name existing identities, server never picks, lot sum over the document may not exceed the balance, serial in stock in the source warehouse and named once, expiry on the operative date with no override via the existing `TrackingExpiry`).
- Return planning reuses `SalesReturnEligibilityCheck` with the tracked flag cleared (that check refuses every tracked original and lives outside the admitted paths), then adds lineage: only lots/serials the original delivered, per-lot cap = delivered minus earlier returns, serial must currently be out of stock, rows add up to the returned quantity. Inflows only; no lot or serial is created.
- No cost, tax or revenue figure is carried (movement type has no such field; a source scan test also checks no posting/SQL call).

## Open, not invented
- Whether expired stock may re-enter by a sales return is not stated in the register; the return planner does not judge expiry. Recorded in REQUEST-cloud.md.
- N-2: D-595 citation for the credit-limit seam does not match (licence over-limit). Seam left unchanged.

## Mutation proofs (applied, caught, reverted)
- Lot quantity summed over rows replaced by first row only: SalesTrackedLineTests lot test failed.
- Serial-already-in-stock check disabled: SalesReturnLineagePropertyTests serial test failed.
- After revert: 73 passed.

## PENDING-CLOUD
- N6-T3 Receivables allocation seam (outside admitted paths); wiring, type registration, presets.
