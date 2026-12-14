# P5 plan: Report Designer backend (Phase 3.25 a-c, e; d = Codex UI, contract delivered)

Read before planning: `docs/PHASES-3.16-3.27-EXECUTION-PLAN.md` 3.25, `Reporting/ReportModel.cs`, `ReportExport.cs`, `ExportGate.cs`, `Company/LedgerReportEndpoints.cs`, `FinancialStatementEndpoints.cs`, `LedgerReportService.cs` (authorization of the producers).

## Facts that shape the design (verified on this checkout)
1. Every existing producer that returns a `ReportDocument` (`TrialBalanceDocumentAsync`, `GeneralLedgerDocumentAsync`, `CashMovementReportService.DocumentAsync`, `StatementDocumentAsync`, branch/cost-centre via `export:true`, `TaxReportManagementService`) authorizes with the base report's EXPORT permission (the view-typed results are not documents). A design run therefore needs the base report's export permission. This is stricter than the package text ("view permission") and never wider; recorded as NEEDS N-9.
2. `ReportDefinitions.All` holds six definitions; the three operational ones are in `OperationalReportDefinitions.Combined` (N-1). The designer's registry is `Combined`.
3. A document may carry fewer columns than its definition (statements drop comparison columns without comparison): a design referring to a column the produced document lacks fails closed `design_stale_definition`.
4. No shared rounding helper exists (pricing, costing, tax each round privately, all `MidpointRounding.AwayFromZero`): `round(x,n)` uses away-from-zero and is documented (NEEDS N-10).
5. Audit: the export audit record (1110-1112) exists in `ReportExportService`. Save/share/disable audit ids are NOT allocated here: an `IReportDesignAudit` seam is delivered; ids 1114..1117 are proposed in NEEDS N-11 (the real store needs the migration anyway).
6. Documents are streams with `RowCount` known first; the designer refuses `report_too_large` BEFORE reading rows (default 50,000, configurable).

## Layout (`src/backend/Hasm.Infrastructure/Reporting/Designer/`)
- `ReportDesignerPermissions.cs` (codes; Cloud adds them to the catalog, CATALOG-REQUEST.md)
- `ReportDesign.cs` (model, strict JSON codec, content hash)
- `Formula.cs` (lexer, parser, AST, type checker, evaluator; decimal only)
- `ReportDesignValidator.cs` (allow-list: columns, filters, formulas, grouping, sort, chart)
- `ReportDesignEngine.cs` (in-memory post-processing: select, sort, group, subtotal, formulas, chart series)
- `ReportProducers.cs` (`IReportProducer`, 9 adapters, registry, filter parsing)
- `ReportDesignStore.cs` (`IReportDesignStore`, `InMemoryReportDesignStore` tests only, `IReportDesignAudit`)
- `ReportDesignService.cs` (authorization, visibility, versions, run, export document)
- API: `Company/ReportDesignerEndpoints.cs`, registered by `Lw6ReportSetup`; 501 `report_designer_not_enabled` while no `IReportDesignStore` is registered.

## Security invariants and their tests
No SQL/IO/reflection surface (source scan); design never widens rights (producer authorizes the running user, each run); sharing shares the design only; foreign-company id invisible; stored design edited outside the allow-list refused at run; stale definition fails closed; hash mismatch refused; no `double`/`float` (source scan); formula hostile corpus.
