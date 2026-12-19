# N1 REQUESTs to Cloud (none is a local blocker)

1. **SqlRecurringTemplateStore (N1-T3)** after 0079 is installed in a test base. `IRecurringTemplateStore` + `RecurringTemplateRules` list what the triggers enforce; the lock semantics are `WithTemplateLockAsync` (claim = FOR SHARE, skip = FOR NO KEY UPDATE).
2. **Wiring**: build the production `RecurringRunEngine` over `RecurringTemplateService.GuardedRunStore` (not the raw run store), otherwise pause/skip are only enforced by the 0079 triggers (which raise exceptions that the application must map to `recurring_template_paused` / `recurring_cycle_skipped`; review note L-1 of 0079).
3. **Permission codes** for template create/update/pause/resume/skip/claim/retry (protected catalogue, Cloud). The service takes only an actor id; no check is done here.
4. **API contract / `Api/LocalWork` endpoints (N1-T5)** are outside the admitted paths.
5. **Document type allow-list**: the validator only checks the 0079 pattern; which document types may recur is a registration decision (no type is registered here).
