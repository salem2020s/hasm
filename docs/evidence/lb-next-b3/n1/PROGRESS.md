# P-REC progress (LOCAL EVIDENCE)

- M-REC-03 DONE: `RecurringDraftPolicy` (single decision via `RecurringDocumentEligibility`) wired into `RecurringTemplateService.CreateAsync` (optional ctor arg, default unchanged) and `EligibleRecurringDocumentFactory`. Tests: MasterRecurringDraftWorkflowTests (10).
- M-REC-04 DONE: `MasterRecurringReadService` (history + forecast; template binding before paging; forecast excludes runs and skipped cycles; company-local date). Tests: MasterRecurringReadServiceTests (6).
- M-REC-05 PARTIAL (unit): `PlanEditAsync` / company-aware `UpdateAsync` use `RecurringTemplateChangePlanner` under the template lock; payload edits refused while a Claimed/Failed cycle is open, end date before a claimed cycle refused. Atomic replace inside the lock needs Cloud: N-3. Tests: MasterRecurringEditClaimTests (7).
- M-REC-06 DONE (unit): snapshot replay guard + `RecurringAlertObserver` (dedup by existing DedupKey, detail dropped). Durable linkage: N-2.
- M-REC-07 DONE (unit composition only; PG part blocked N-1): MasterRecurringLifecycleTests (7).
- M-REC-01/02: blocked N-1 (0079 not authorized on the development base).
- Recurring namespace total after this slice: 233 passed, 0 skipped.
