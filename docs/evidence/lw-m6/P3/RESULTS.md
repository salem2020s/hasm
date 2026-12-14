# P3 results: receivables statement and ageing export (3.17 R2 / 3.23 d)

Delivered: `Reporting/ReceivablesReportDocuments.cs` (ageing + statement documents, `IStatementEntrySource`, `NoStatementEntrySource`), `Hasm.Api/Company/ReceivablesStatementEndpoints.cs` (`GET /receivables/statement`, `GET /receivables/ageing/export`), registration in `Lw6ReportSetup`, unit class `ReceivablesReportDocumentsTests` (8), PG class `ReceivablesStatementEndpointTests` (3), contract `receivables-statement.md`. `ReceivablesReadEndpoints.cs` not touched; the wired ageing/open-items readers are reused.

Unit: `dotnet test ... --filter ReceivablesReportDocumentsTests` = 8 passed, 0 failed.
PostgreSQL: `ReceivablesStatementEndpointTests` 3/3 passed, 0 failed, 0 skipped. First run: 2 passed, 1 failed because of a TEST miscount (the final audit total ignored two later exports: expected before+3, actual before+5, both exports were legitimately audited); test corrected, rerun green. No production defect.

Honest limitation (NEEDS N-6, N-7): the STATEMENT cannot be activated in production by this package: no source of signed movements exists (Q-PT-4: sign convention undecided, receivable types not registered, readers expose open items only, allocations undated Q-PT-3) and writing such SQL is outside the write scope. The statement therefore answers `501 statement_source_not_registered` (fail closed) and is exercised end to end with a TEST-only source (builder equality, one currency, JSON/CSV/XLSX/PDF, audit). The AGEING export is fully live over the wired reader (equality with the screen, branch scope, view required, audit).
Accounting references: PHASE-3.17 Q-R7 (due-date basis, buckets are display), Q-R1 option 1; no rule invented.
