# Phase 3.23 Operational reports (B7)

Status: slice (a) backend implemented (no migration, read model only). Slice (b) tax report over sealed snapshots, (c)-(g) NOT started (dependencies per docs/PHASES-3.16-3.27-EXECUTION-PLAN.md).

## Slice (a): branch and cost-centre summaries
- `LedgerReportService.BranchSummaryAsync` / `CostCenterSummaryAsync` and the authorized wrappers `LedgerReportManagementService.BranchSummaryAsync` / `CostCenterSummaryAsync` (permission `company.ledgerreports.view` / `.export`, branch and cost-centre restriction applied inside the queries, same posted/closing/carryforward rules as the trial balance).
- Branch summary rows sum to the trial balance totals of the same scope. Cost-centre summary counts only the allocated base share per cost centre (unallocated lines are outside the dimension); descendants are not rolled up.
- Tests: `DimensionSummaryTests` (PostgreSQL, isolated 5433).
- NOT done: HTTP endpoint, report definition registration, export document, screens (UI slice for the UI track; needs the shared DataTable/export engine and screenshot evidence).

## Open questions
- Should the cost-centre summary roll descendants up into parent rows (the filtered trial balance does)? Default implemented: own allocations only.
