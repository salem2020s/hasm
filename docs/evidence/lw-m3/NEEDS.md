# LW-M3 NEEDS (questions and blockers for Cloud / owner)

## 3.21
- N-321-1 Pause state and skipped-cycle records are not persisted: schema 0073 has only `recurring_run` (Claimed/Produced/Failed, no template table, no "skipped" status). The engine takes pause as a value on `RecurringTemplateState` and reports cycles older than the catch-up window as `SkippedBeyondWindow` in the pass result and the observer only. A durable template/pause/skip record needs a migration REQUEST (Local would write it on instruction; not requested here because 0073 is authorized as is).
- N-321-2 Default catch-up window is 0 days (no back-fill) because the brief says "default no back-fill beyond a configured window"; the production default value is a lead/owner choice.
- N-321-3 Stale-claim expiry (default 30 min, then `Fail("claim_expired")` and bounded retry) is an engine policy of mine, not in a decision row; confirm or change. A crashed worker's document may already exist: the factory MUST honour `RecurringDocumentRequest.IdempotencyKey`.
- N-321-4 Document factory, actor identity and authorization are seams only (the ledger service has no authorization by design); nothing is wired.
