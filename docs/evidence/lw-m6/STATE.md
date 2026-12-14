# LW-M6 STATE (branch local/LW-M6, base 1ecefbaa)

Setup re-verification (2026-12-13): HEAD = origin/main `1ecefbaa` (not re-fetched: network is refused to Local; the base equals the one the package states). `docs/COORDINATION.md` (l)/(n): the Reporting rows are the closed LW-M1 reservation; no track reserves `LedgerReportEndpoints.cs`, `StockBalanceEndpoints.cs`, `ReportModel.cs` or `Program.cs` regions. `docs/local-worker/ASSIGNMENT-LW-M2.md` ("How to work" rules) is NOT in this checkout: rules taken from TASK.md and ASSIGNMENT-LW-M1.md (NOT VERIFIED against M2 text, see NEEDS.md N-0).

| Phase | State |
|---|---|
| P1 operational reports endpoints | DONE (8 PostgreSQL tests green, see P1/RESULTS.md) |
| P2 stock valuation | DONE (5 PostgreSQL tests green, see P2/RESULTS.md) |
| P3 receivables statement + exports | DONE with limitation: ageing export live; statement route fail-closed 501 (no production entry source, NEEDS N-7) |
| P4 cheque register export | DONE (4 PostgreSQL + 4 unit tests green, see P4/RESULTS.md) |
| P5 report designer backend (a-c) | DONE (see P5/RESULTS.md); persistence pending the owner-authorized company migration; routes answer 501 until a store is registered |
| P6 V-7 scenarios | DONE (specs written, NOT RUN; preferences spec renumbered E2E-019 at Cloud integration) |


Refresh (Cloud integration 2026-12-14): the table above reflects the delivered head `761a6341`; the Cloud integration changes are listed in `CLOUD-INTEGRATION-NOTES.md`.
