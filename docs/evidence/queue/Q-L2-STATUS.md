# Q-L2 STATUS

- Work item: Q-L2 (recurring completion, T-PRT-002 remainder)
- Implementation owner: Claude Local (CLI)
- Responsible agent: Q-L2 implementer agent under the Local lead
- Working branch: local/q-l2-recurring-requeue
- Starting commit: 9251c12a212f1858dffc96963adb0c34e17c9a7a
- Start time UTC: 2026-12-16 (implementation began before this file; file published 2026-12-17T00:14Z)
- Status: DELIVERED (Cloud owns review, wiring, registry, integration)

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

## Executed (LOCAL EVIDENCE; real counts)
- Unit, `dotnet test tests/unit/Hasm.Infrastructure.Tests --no-restore --filter FullyQualifiedName~RecurringRunRequeueTests`: 17 passed, 0 failed, 0 skipped.
- Unit regression, filter RecurringRunEngineTests|RecurringSchedulerTests|RecurringCatchUpWindowTests|RecurringApiTests|RecurringRunRequeueTests: 88 passed, 0 failed (so 71 existing + 17 new).
- PG, `scripts/test-pg/local-pg-test.sh --class PgAdvisoryRecurringLeaseTests --class RecurringRequeuePgTests --expect PgAdvisoryRecurringLeaseTests=4 --expect RecurringRequeuePgTests=3`: LOCAL PG GATE PASS, 4/4 and 3/3, 0 skipped, 0 failed.
- PG regression, `--class MasterRecurringLifecyclePgTests --class RecurringRunLedgerTests` (registry 7 + 8): PASS 15/15.
- Offline restores from /home/salem/.nuget/packages (unit project, integration project, Hasm.slnx).

## Design notes
- Refusal codes are existing ones only: recurring_run_invalid, recurring_factory_not_registered, recurring_template_paused, recurring_run_not_found, revision_mismatch, recurring_run_not_failed, recurring_retry_exhausted (+ the ledger's recurring_run_state_conflict from a lost race).
- Race: the ledger's revision/state check lets exactly one of N parallel requeues win (unit 16 parallel, PG 8 parallel); attempts never exceed MaxAttempts (unit and PG tests).
- Lease: `pg_try_advisory_lock(bigint)` on SHA-256 key hash, one dedicated connection per lease; ttl advisory; takeover after `pg_terminate_backend` proven; runtime role proven.

## NOT RUN
Hosted CI, `dotnet build` of the whole solution outside the PG entry's own build (it built Hasm.slnx OK), Api tests (untouched), any DI/hosting (Cloud).

## H-1 correction (Cloud review REQUEST-CHANGES, queue row Q-L2)
Status: ACTIVE (2026-12-17T02:07:10Z, Local lead). Scope: commit the three test files that were run but never committed (`tests/unit/Hasm.Infrastructure.Tests/Recurring/RecurringRunRequeueTests.cs`, `tests/integration/Hasm.Database.IntegrationTests/Recurring/PgAdvisoryRecurringLeaseTests.cs`, `tests/integration/Hasm.Database.IntegrationTests/Recurring/RecurringRequeuePgTests.cs`) and re-run them on the committed content. M-1..M-3 are Cloud corrections: not touched by Local.
