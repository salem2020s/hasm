# P2 PLAN: Phase 3.8C S2.0

Finding (read first): the assignment describes S2.0 as to be built, but `origin/main` already contains it: the default-off opt-in `TrackedItemsAccepted` on `CostingReceiptRequest`, `CostingIssueRequest`, `CostingTransferRequest`, `CostingReversalRequest` and `LockPositionsInWorkAsync` (`Costing/CostingModel.cs`, `InventoryCostingService.cs`), the caller enumeration test `EngineCallerEnumerationTests` (CT27) and the PostgreSQL `TrackedEngineOptInTests`. S2a (0056), S2b (0057), S2c-S2e and S4/S5 parts also exist on main. Rebuilding would duplicate or conflict. S2a/S2b MIGRATION-REQUESTs are therefore unnecessary (the migrations exist).
Tasks:
- T1 gap analysis of S2.0 requirements vs main (plan section 5): opt-in on all entries and the lock helper (present); CT27 (present); PG tests (present); "byte-identical for untracked" (PG test `An_untracked_item_is_unaffected_by_the_flag_in_both_states` present).
- T2 add the one missing guard: a unit source scan of the INTERNAL call sites of the item check inside the engine (new file `TrackingOptInCallSiteScanTests.cs`), so a new engine entry point cannot omit or hard-code the opt-in.
- T3 DONE.md, status note in the plan document, NEEDS.md entry (assignment premise stale).
No existing costing file is touched.
