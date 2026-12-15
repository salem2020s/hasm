# P-REC (N1) plan

Rules source: 0079 candidate (docs/strategy/mig/final/company/0079_company_recurring_template.sql.candidate), D-634 D4, D-637, D-663 (catch-up 0 days default, company-configurable to 31; stale claim 30 minutes; bounded retry). Nothing invented: every rule below cites a CHECK, trigger or header line of 0079.

| task | scope | status |
|---|---|---|
| N1-T1 | `RecurringTemplateModel.cs` (frozen vs mutable columns), `RecurringTemplateValidator.cs` (CHECK rules), `IRecurringTemplateStore.cs`, `InMemoryRecurringTemplateStore.cs` (0079 triggers) | DONE (unit) |
| N1-T2 | `RecurringTemplateService.cs`: create, update (mutable columns only), pause, resume, skip, claim, retry, guarded run store (pause/skip obey the 0079 run-table triggers) | DONE (unit) |
| N1-T4 | `RecurringScheduler.TickAsync` (stored templates, paused not offered, in-process deferral order) and catch-up/stale-claim tests | DONE (unit) |
| N1-T3 | SqlRecurringTemplateStore on 0079 | PENDING-CLOUD (schema not installed) |
| N1-T5 | inert API contract / `Api/LocalWork` endpoints | PENDING-CLOUD (outside admitted paths) |
