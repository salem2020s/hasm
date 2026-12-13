# P1 Phase 3.8E DONE

Scope delivered vs planned: the valuation as-of screen and RR-1 movement and the cost-of-sales statement already existed on main; delivered the missing piece, the stock valuation EXPORT (document + authorized streaming service, existing preset-free `company.stockbalance.export`), API contract, tests. Not delivered: see NEEDS N-1..N-4.

Files: `Inventory/StockValuationReport.cs`, `tests/unit/.../StockValuationReportTests.cs` (5), `tests/integration/Hasm.Database.IntegrationTests/StockValuationReportTests.cs` (4 PostgreSQL tests, compiled, NOT RUN), `docs/api-contracts/stock-valuation-export.md`.

Tests run: `StockValuationReportTests` 5/5 passed; whole `Hasm.Infrastructure.Tests` 4807/4807 passed. Integration project builds with 0 errors.

NOT VERIFIED: PostgreSQL tests; concurrent posting during an export (since fixed: one repeatable-read snapshot, test StockValuationSnapshotTests written, not run).
Defects fixed: none found. Open questions: N-4.
