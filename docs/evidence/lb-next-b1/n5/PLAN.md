# P-PUR plan (N5-T2, T3, T4)

Sources: docs/PHASE-3.15-LANDED-COST-CONTRACT.md section 6 and LQ-1..19 (D-258/D-313), E-1/D-601 (return lineage), E-2/D-602 (expected tax), D-203, D-256 CQ-10, D-336.

- T2 return planner and lineage: existing PurchaseReturnPlanner.cs and PurchaseReturnLineage.cs are plan-only and unchanged; completion is proven by whole-series tests (PurchaseReturnPlannerCompletionTests).
- T3 landed cost: LandedCostAllocation.cs already implements the contract rule; proven by seeded property tests (LandedCostAllocationPropertyTests).
- T4 expected tax: ExpectedTaxSource.cs hardened to fail closed on an unusable source answer (ExpectedTaxSourceSeamTests).
- Out of scope: N5-T1 (0076 PG part), posting, type registration, permission codes.
