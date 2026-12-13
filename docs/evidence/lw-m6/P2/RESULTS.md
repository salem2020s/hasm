# P2 results: stock valuation endpoint (3.8E)

Delivered: `Hasm.Api/Company/StockValuationEndpoints.cs` (route `GET /stock-balances/valuation`), registration of `StockValuationReportService` in `Lw6ReportSetup` (OperationalReportEndpoints.cs), PG class `StockValuationEndpointTests` (5), contract update. `StockBalanceEndpoints.cs` NOT edited (outside write scope): hence the new route instead of `format=` on `/stock-balances` (NEEDS N-5). Informational price columns stay out.

PostgreSQL (real HTTP, real costing entries): `StockValuationEndpointTests` 5/5 passed, 0 failed, 0 skipped. First run green; no production defect found.
Rules asserted: 401 / 409 / 403 before 400 for nothing, view-only, export-only and the Administrator preset; 400 for unknown parameter, malformed asOf/id/bool/lang/search, missing or unsupported format, unknown column; export equals the screen figure by figure; Total = sum of rows = screen totalValue; per-warehouse restriction (export on W1 only) and a hidden warehouse filter yields only a zero total; as-of history; row limit refused before any file (409, refusal audited, no export record); one audited export per delivered file.
Hunks in shared files: `Program.cs` unchanged in P2 (the group is registered inside `Lw6ReportSetup`).
