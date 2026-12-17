# Q-L2 STATUS

- Work item: Q-L2 (recurring completion, T-PRT-002 remainder)
- Implementation owner: Claude Local (CLI)
- Responsible agent: Q-L2 implementer agent under the Local lead
- Working branch: local/q-l2-recurring-requeue
- Starting commit: 9251c12a212f1858dffc96963adb0c34e17c9a7a
- Start time UTC: 2026-12-16 (implementation began before this file; file published 2026-12-17T00:14Z)
- Status: ACTIVE

## Functional scope
`RecurringRunEngine.RequeueAsync` (additive), `Recurring/RecurringRunRequeue.cs`, `Scheduler/PgAdvisoryRecurringLeaseStore.cs` (no migration), `Scheduler/RecurringTickDriver.cs`, unit + PG tests. The retry ROUTE stays 501 (RecurringApiSetup.cs / RecurringEndpoints.cs untouched). No DI registration (Cloud).

## Shared-file reservations
- `Recurring/RecurringRunEngine.cs`: additive edit only (one new public method inserted before `ProduceAsync`).
- `Recurring/Scheduler/*`: reserved to Q-L2. The `origin/local/LW-V3` `RecurringScheduler.cs` is older and would remove `TickAsync`; that LW-V3 delta must NOT be applied over this directory (Cloud hygiene row 1 selective recovery needs Opus review first).

## Duplicate check (evidence)
- `RecurringScheduler.TickAsync(actor, company, store, ct)` exists on the base (N1-T4): one company, stored templates, paused skipped, deferred-first fairness. It is NOT replaced or modified.
- `RecurringTickDriver` adds only what is missing: iterating a company enumerator and calling the existing `TickAsync` per company with per-company failure isolation, plus an injected-clock loop. It is a plain class, not a hosted service. No `TickAsync` logic is duplicated.
- grep for Requeue / pg_try_advisory in the recurring code of the base: none (hits are unrelated modules: backup, imports, company admin). `git log -- Recurring/`: only M2-REC work, no requeue/lease.
- Deviation noted: `RequeueAsync` takes the `RecurringTemplateState` (the store has no get-run-by-id; the template carries the paused flag and id).

## Executed so far
- `dotnet restore tests/unit/Hasm.Infrastructure.Tests --source /home/salem/.nuget/packages`: done.
- Unit `RecurringRunRequeueTests` (16 facts/theory cases authored): run in progress; result recorded below when finished.

## Expected PG counts (written before running)
- PgAdvisoryRecurringLeaseTests = 4
- RecurringRequeuePgTests = 3

## NOT RUN yet
PG classes, existing recurring unit classes regression.
