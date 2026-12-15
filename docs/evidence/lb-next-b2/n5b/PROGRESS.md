# n5b P-PUR progress (LOCAL EVIDENCE)
Commit e63c31de5. `Hasm.Infrastructure.Tests.Purchasing` namespace: 116 passed, 0 skipped, 0 failed.

- PUR-1 LandedCostContractVersions (in memory, append-only; approval is a separate record): landed_cost_contract_missing, landed_cost_contract_self_approval, _already_approved, _invalid, _version_not_found, landed_cost_allocation_base_not_permitted; reuses charge_type_not_capitalisable; nothing seeded.
- PUR-2 LandedCostChargeRegister: charge_source_duplicate, charge_exceeds_source_document, charge_register_row_invalid, _not_found, _already_cleared; 16-task concurrency test gives one winner; Open to Cleared only. TECHNICAL DECISION: I added charge_source_total_mismatch as a guard against one source being stated with two different totals; it is not a register rule from the contract and Cloud should confirm or drop it.
- PUR-3 LandedCostClearingReconciliation (K13): signed per-type comparison; a ledger-side type unknown to the register is reported (UnknownToRegister).
- PUR-4 GrniCloseProbe: grni_identity_broken, purchase_accounting_pending, both reported together; uses GrniRegister.Reconcile.
- PUR-5 SupplierInvoiceClearingState: Uncleared, PartiallyCleared, Cleared, FinalResidualCleared; inconsistencies come from the existing GrniInconsistencyCodes via GrniRegister.Build. The PostgreSQL register (0076) stays PENDING-CLOUD.
- PUR-6 GrniOpenItemQuery: MaxLimit 200; totals independent of the page; no aging buckets.
- PUR-7 PurchasingNoPostingScanTests: forbidden-token scan with an allow-list of 5 reviewed files, each with a reason: PurchaseDocumentService, PurchaseDocumentManagementService, SupplierInvoiceClearingService, PurchaseSealedPrices, PurchaseReturnPlanner. Mutation proof included. A new file must not extend the allow-list without a reason here.
