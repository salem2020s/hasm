# F-182: Every ledger report call (and every General Ledger page) rescans the full posted ledger and aggregates all journal allocations

- **Finding ID:** F-182
- **Severity:** Medium
- **Classification:** Suspected issue (SQL structure read; no EXPLAIN/benchmark run)
- **Area:** 5 Performance / scalability
- **Source commit:** 3dfb0f15bc244dc202b387bff3e3d8ab585c56a0

## Affected components
- `src/backend/Hasm.Infrastructure/Ledger/LedgerReportService.cs:80-103` (`LinesCte`: `cc_tree`, `alloc`, `alloc_v`, `scoped`)
- `src/backend/Hasm.Infrastructure/Ledger/LedgerReportService.cs:188-210` (`GeneralLedgerAsync`: `ranked` window + `LIMIT @l OFFSET @o`)
- `src/backend/Hasm.Infrastructure/Ledger/LedgerReportService.cs:212-239` (`GlHeaderAsync`: second full pass for totals and count)
- `src/backend/Hasm.Infrastructure/Ledger/LedgerReportService.cs:121-127` (`TrialBalanceCoreAsync`)

## Evidence
```
// LinesCte (every report): all allocations of the company are grouped regardless of the request
alloc AS (SELECT ja.{JA.Line} AS line, SUM(ja.{JA.Base}) AS base_sum FROM {JA.Table} ja
          WHERE ja.{JA.CC} IN (SELECT id FROM cc_tree) GROUP BY ja.{JA.Line}),
// cc_tree with no cost-center filter = every cost center:  WHERE @cc::uuid IS NULL OR c.id = @cc
... LEFT JOIN alloc a ON a.line = l.{JL.Id}
WHERE e.{JE.Status} IN (4, 5) AND e.{JE.Date} <= @to   -- no lower bound (needed for opening balance)

// GeneralLedgerAsync: each page re-ranks ALL lines of the account(s) from @from, then OFFSETs
ranked AS (SELECT ..., SUM(s.bd - s.bc) OVER (ORDER BY s.d, s.number, s.line_no ROWS BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW) AS running
           FROM scoped s WHERE s.account = ANY(@accounts) AND s.d >= @from)
... ORDER BY r.d, r.number, r.line_no LIMIT @l OFFSET @o
// plus GlHeaderAsync runs LinesCte again for opening/totals/count on every page request
```
`alloc` is an aggregate subquery: a join predicate (`a.line = l.id`) cannot be pushed into a `GROUP BY` subquery, so the hash aggregation over the whole allocation table is expected even for requests with no cost-center filter, where the result is unused (the `CASE` uses `a.base_sum` only when `@cc IS NOT NULL`). Paging a General Ledger of N lines for an account costs two O(N) passes per page (O(N^2/pageSize) to read it all), and the window function has to be computed for every row before OFFSET applies. Opening balances inherently need history before `From`, so the trial balance scan itself is expected; the avoidable parts are the unconditional allocation aggregate, the double pass, and per-page re-ranking. Limits in force: page limit is clamped to 5000 (`Math.Clamp(limit, 1, 5000)`), allowed range up to 100 years (`ReportModel.cs:18`).

## Impact
Report latency grows with total ledger size rather than with the requested page/period; on a mature company with large allocation tables each trial balance, statement or GL page click performs full-table aggregation under a REPEATABLE READ transaction (held snapshot, long-running reads delay vacuum). The 30 s `CommandTimeout` bounds a request, so the visible failure mode would be report timeouts for big companies.

## Recommended action
(1) Build the `alloc`/`alloc_v` CTEs only when `@cc`/`@vcc` is set (separate SQL variants). (2) For the GL page, compute the running balance from `opening + SUM` over a keyset (`(d, number, line_no)` after-cursor) or compute `running` only for the requested window with a pre-aggregated offset; return `count` from the same pass. (3) Capture EXPLAIN (ANALYZE) on a seeded 1M-line ledger on the isolated 5433 cluster before and after. Any new index would be a migration (owner approval class per the migration rules).

## Owner approval required
No for SQL-only changes (no schema, no accounting-rule change; results must stay identical, which the existing report tests/reconciliation checks can prove). Yes if an index migration is chosen.

## Confidence
Medium (structure verified in code; planner behaviour and absolute timings not measured).

## Proposed verification tests
- Seed 1M journal lines + 2M allocations on 5433; assert trial balance and GL page 1 and page 200 timings within a budget, and identical figures before/after the change.
- Golden-result tests: same TB/GL output with and without allocation CTEs when no cost center is requested.

## Duplicate check
Searched DECISIONS, INTEGRATION-STATUS, RESTART-HANDOFF, ROADMAP, OWNER-DECISION-PACKAGE-2026-12-05 for report performance / GL paging / allocation aggregate: nothing found (RESTART-HANDOFF only notes an unindexed column in migration 0043, unrelated). Not covered by other findings in the directory.
