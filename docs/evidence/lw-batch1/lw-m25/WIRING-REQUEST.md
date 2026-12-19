# LW-M25 M-A wiring request (T-PRT-002, named amendment: ports only)

Delivered (inert, nothing wired): `src/backend/Hasm.Infrastructure/Recurring/Scheduler/RecurringScheduler.cs` — `IRecurringLeaseStore` port, `InMemoryRecurringLeaseStore` (tests and single-process only) and `RecurringScheduler.SweepAsync` over the existing `RecurringRunEngine`. Tests: `tests/unit/Hasm.Infrastructure.Tests/Lw25/RecurringSchedulerTests` (9 passed).

For Cloud:
1. A hosted service that calls `SweepAsync` per company is Cloud's (no `BackgroundService` exists here, pinned by a test). It needs the template list (template table 0078 is NOT authorized: no schema was written) and a registered `IRecurringDocumentFactory` (production has none: the engine claims nothing).
2. The production lease store must be a database lease (Q-CDF-012); the in-memory one gives no cross-process exclusion. Correctness never depends on the lease: the ledger's unique (template, cycle) claim stops a double run (tested with parallel engine passes).
3. The retry ROUTE stays 501; only the engine's bounded automatic attempts (`RecurringRunPolicy.MaxAttempts`) exist.
4. M-B, M-C, M-D of LW-M25: not started (see NEEDS.md).
