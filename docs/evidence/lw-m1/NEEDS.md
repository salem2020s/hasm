# NEEDS (LW-M1)

| Id | Phase | Task | Needed | Done instead | How Cloud can unblock |
|---|---|---|---|---|---|
| N-1 | P1 3.8E | Endpoint for the valuation export | Wiring in `StockBalanceEndpoints.cs` / DI (`StockValuationReportService` registration) is outside the allowed paths | Service + document + contract delivered, inert | Register the service in DI and add `format=` handling to the balances endpoint per docs/api-contracts/stock-valuation-export.md; register PostgreSQL class `StockValuationReportTests` (4 tests) |
| N-2 | P1 3.8E | Informational price columns (selling price, moving average, last purchase price) | OR-21/P1-14 decision and additive data (no price validity history) | Not implemented | Owner decision + migration |
| N-3 | P1 3.8E | Cost-of-sales statement activation | Posted inventory data (3.14 behind D-214); the statement (trading account) already exists | Nothing added; no accounting definition invented | After 3.14 posting |
| N-4 | P1 3.8E | Preset for the export permission | RBAC policy (who receives `company.stockbalance.export`) | Reused the existing preset-free code | Owner RBAC decision |
