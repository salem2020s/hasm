# P-PUR progress (LOCAL EVIDENCE)

## Result
- Unit filter `Purchas|LandedCost|ExpectedTax`: 145 passed, 0 failed, 0 skipped (40 of them new: PurchaseReturnPlannerCompletionTests, LandedCostAllocationPropertyTests, ExpectedTaxSourceSeamTests; the rest are the existing planner, lineage, allocator and tax tests, all still green).

## Changes to production code
- `ExpectedTaxSource.cs` only: new refusal `expected_tax_source_answer_unusable`. `ExpectedTaxGate.Check` now refuses when a source throws, returns nothing, returns a negative tax, or returns a resolved answer without an evidence reference (E-2: an answer the immutable snapshot cannot evidence is not an authority). Existing behaviour is unchanged for sources that answer properly.
- `PurchaseReturnPlanner.cs`, `PurchaseReturnLineage.cs`, `LandedCostAllocation.cs`: no change needed (the existing logic already meets the acceptance; the new tests are the completion proof).

## Rule citations
- Allocation rule (floor per line on |C| in minor units, missing units to the largest fractions, lower line number first on a tie, sign restored, a reduction may not take a line below zero): landed-cost contract section 6; D-258 LQ-3. Base `Quantity` needs a single base unit; base `Explicit` shares must sum to the charge. Foreign-currency (LQ-11), late (LQ-4/LQ-8), multi-receipt (LQ-17), settling negative stock (LQ-18) charges are refused.
- Return series: S8 plan row, D-203/D-204 (one rounding, residual on the final return), D-256 CQ-10, D-336 section 3, E-1/D-601 (explicit lineage, ambiguity refused).
- Expected tax: E-2/D-602, V-18, OR-19 (no regime configured; `UnconfiguredExpectedTaxSource` is the only implementation).

## Finding about "configurable rounding rule"
The register and the contract record ONE allocation rounding rule (largest remainder, above). The currency minor units (0..6) are its only parameter. No second rule is approved, so none is offered; adding one is an owner question if the owner wants it (not a blocker for this acceptance).

## Mutation proofs (applied, caught, reverted)
- Tie-break reversed (lower line number first to higher first): 3 tests failed (new property test plus two existing allocator tests).
- Evidence-reference check removed from the tax gate: 1 test failed (new seam test).
- After revert: 145 passed.

## PENDING-CLOUD
- N5-T1 PostgreSQL part (0076 not installed); REQUEST items in REQUEST-cloud.md.
