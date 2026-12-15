# n1b P-REC progress (LOCAL EVIDENCE)
Commit 037e79440. `Hasm.Infrastructure.Tests.Recurring` namespace: 202 passed, 0 skipped, 0 failed.

- REC-1 RecurringCycleSnapshot: fixed property order, UnsafeRelaxedJsonEscaping (first version emitted " and was fixed), lowercase hex SHA-256. Codes recurring_snapshot_template_invalid / _cycle_invalid / _content_invalid.
- REC-2 RecurringRunHistoryProjection: MaxLimit 200; a limit above the cap is refused, never clamped.
- REC-3 RecurringAlertBuilder: severity Failed=Warning, RetryExhausted=Critical, StaleClaimExpired=Warning, AwaitingApproval=Info (pinned by test); dedup key template:cycle:code; exception type name only.
- REC-4 RecurringDocumentEligibility: DraftOnly and SubmitIntoApproval allowed; auto-approve/auto-post always refused (OQ-B2-1); payment types and unknown types refused; grep-assert test shows no posting call.
- REC-5 RecurringForecast: cycles computed from Start (no drift), MaxCount 366, invalid_time_zone status reused.
- REC-6 RecurringTemplateChangePlanner: frozen documentType, unit, every, start, timeZoneId; mutable End and PayloadRef; applies from highest claimed + 1 (cycle 0 when none). Taken from the 0079 candidate, no invented rule.
