# P-REC progress (LOCAL EVIDENCE)

- M-REC-03 DONE: `RecurringDraftPolicy` (single decision via `RecurringDocumentEligibility`) wired into `RecurringTemplateService.CreateAsync` (optional ctor arg, default unchanged) and `EligibleRecurringDocumentFactory`. Tests: MasterRecurringDraftWorkflowTests.
- M-REC-06 DONE (unit): snapshot replay guard + `RecurringAlertObserver` (dedup by existing DedupKey, detail dropped). Durable linkage: N-2.
- MasterRecurringDraftWorkflowTests: 10 passed, 0 skipped.
