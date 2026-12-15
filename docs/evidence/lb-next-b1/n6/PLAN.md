# P-SAL plan (N6-T1, T2; T3 deferred)

- T1: SalesTrackedLinePlanner.cs (delivery plan over named lots/serials, rules copied from the existing 3.8C ledger `TrackingLedger.WriteOutflowAsync` and its codes) and Returns/SalesReturnLineagePlanner.cs (tracked return lineage: only identities the original delivered, per-lot cap, serial must be out). Pure, no posting, no cost.
- T2: CreditLimitSeam.cs unchanged (already complete under D-530/Q-R6); pinned by CreditLimitSeamCompletionTests. Citation mismatch recorded as NEEDS N-2.
- N6-T3 Receivables allocation seam: outside the admitted paths, PENDING-CLOUD. N6-T4 statement source: excluded (OA-23).
