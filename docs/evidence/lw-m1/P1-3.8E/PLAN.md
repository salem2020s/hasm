# P1 Phase 3.8E plan (LW-M1)

Finding (readiness note 2026-12-12 plus code review): stock valuation as of a date (`StockBalanceService.BalancesAsync`), the movement report RR-1 with export (`MovementAsync`, `StockMovementDocument`) and the trading account / cost-of-sales statement (`Statements.cs`, `ReportDefinitions.TradingAccount`) already exist. A second valuation endpoint would duplicate. Real remaining deliverable: the export of the valuation (the readiness note lists it as blocked on a new permission; `company.stockbalance.export` now exists, preset-free).

| # | Task | Files | Tests | Done criteria | Risks |
|---|---|---|---|---|---|
| T1 | Valuation export document (neutral `ReportDocument`, exact decimals, value-only total) | Inventory/StockValuationReport.cs | StockValuationReportTests (5) | builds, tests pass | none |
| T2 | Authorized export service (view AND export per warehouse, inside the query, paged streaming) | same file | covered by PostgreSQL tests (not run) | fail-closed when no warehouse allowed | page consistency with back-dated posting (documented) |
| T3 | API contract for the UI | docs/api-contracts/stock-valuation-export.md | n/a | contract states permissions, limits, errors | endpoint is not wired (needs host edit: NEEDS.md) |
| T4 | PostgreSQL tests written, not run | tests/integration/Hasm.Database.IntegrationTests/StockValuationReportTests.cs | 4 written | compiles | uses harness conventions; verify by Cloud |

Not delivered (recorded in NEEDS.md): informational price columns, cost-of-sales activation, endpoint wiring (outside allowed paths for Program/DI), new accounting rules.
