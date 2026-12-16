# PROGRESS

## P-B-1 Report metadata
- Created ReceivablesReportDefinitions.cs (also holds ExtraReportEntry / ReportUnavailableReason), StockReportDefinitions.cs, ChequeAndAggregationReportDefinitions.cs, ExtraReportDefinitionsTests.cs.
- Permissions verified from routes/engines: receivables = company.receivables.view (no export code), stock valuation = stockbalance.view + stockbalance.export, cheque register = company.cheques.view (no export code), aggregation = no code of its own (per-company ledger authorization not substituted; no export route, 501 until DP-01).
- Statement entries: SourceNotRegistered (501). Open items: NoRoute (inert builder; today's date, caller-filtered rows).
- Command: `dotnet test tests/unit/Hasm.Infrastructure.Tests --no-restore --filter FullyQualifiedName~ExtraReportDefinitionsTests` -> Passed 10, Failed 0, Skipped 0.
- Old open-items export tests (10) NOT RUN here (absent from base); only scoped builder assertions added.
