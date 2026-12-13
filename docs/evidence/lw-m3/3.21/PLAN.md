# Phase 3.21 PLAN (recurring run engine over the 0073 ledger; inert)

Constraint found: schema 0073 holds only `recurring_run` (Claimed/Produced/Failed). There is no template table and no
"skipped"/"paused" column, so pause state and skipped-cycle records are seams or in-result reports, not persisted (see NEEDS.md).

Tasks
1. `RecurringRunEngine.cs`: seams (`IRecurringRunStore`, `IRecurringDocumentFactory`, `IRecurringRunObserver`), policy
   (`RecurringRunPolicy`: catch-up window default 0 days, per-pass cap, max attempts, stale-claim lease), template state
   with pause/resume, company-local date from an injected `TimeProvider` + `TimeZoneInfo`.
2. `RecurringRunLedgerStore.cs`: adapter of the existing ledger service to the store seam (no change to the service).
3. Tests (new file `RecurringRunEngineTests.cs`): due computation incl. DST/leap/month-end/timezone date flip, window,
   idempotency, concurrency simulation, failure/retry bounds, stale claim, pause/resume, factory unregistered = no claim,
   factory exception, observer hooks.
4. Build, run tests, commit, DONE note.
