# LW-M6 NEEDS (what Cloud / the owner must decide or do)

## N-0 (setup) rules file missing
`docs/local-worker/ASSIGNMENT-LW-M2.md` (referenced by TASK.md for "How to work" 1, 2, 4, 5) is not in this checkout. Worked from TASK.md + ASSIGNMENT-LW-M1.md. Cloud: confirm nothing in the M2 rules (evidence file names, never-lists, the final `ALL_TASKS_COMPLETE` line format) is missed.

## N-1 (P1) `ReportDefinitions.All` NOT extended
TASK.md asks for the three definitions in `ReportModel.cs` `ReportDefinitions.All`. Not done: merged tests assert `All` exactly (`ReportingFoundationTests` lines 122-130 list the Administrator's definitions: adding `branch-summary` with `company.ledgerreports.view` changes that list; `FinancialStatementTests` 409 likewise) and "existing tests unchanged" is binding. Instead the definitions are in the NEW `Reporting/OperationalReportDefinitions.cs` (`All`, and `Combined` = fixed + operational for the Report Designer). `ReportModel.cs` is untouched. Cloud: decide whether to append to `All` and update those two tests (one-line list change each) so `/reports/definitions` discovery also lists them; until then discovery of the three operational reports is by the contract only.

## N-2 (P1) tax export has no separate export permission
The tax engine (`TaxReportManagementService`) has only `company.tax.view` + document view codes; no `company.tax.export` exists. The export of the tax report is therefore authorized by the engine's own checks plus the shared export gate (rate limit, concurrency, row limits, audit), as the contract says "as the engine". Cloud / owner: decide whether a dedicated export code is wanted (a new permission code is Cloud-owned).

## N-3 (P1) Program.cs lines
One service line (`AddHasmReportEndpoints`) and one map line (`MapHasmReportEndpoints`) for the WHOLE package (all later groups register inside `Lw6ReportSetup`), instead of one line per group: smaller merge surface with PR #793.

## N-5 (P2) valuation route
`StockBalanceEndpoints.cs` is outside the write scope, so the file export is the NEW route `GET /stock-balances/valuation?format=` (not `format=` on `/stock-balances` as the earlier contract text intended). Cloud: if the single-route form is preferred, a 6-line hunk in `StockBalanceEndpoints.Balances` can delegate to `StockValuationEndpoints`; Codex must call the new route meanwhile (contract updated).

## N-6 (P3) no receivables export permission
No `company.receivables.export` code exists: the ageing and statement exports are authorized by `company.receivables.view` (branch-scoped, inside the service) plus the shared export gate. Cloud / owner: decide on a dedicated export code (Cloud-owned `PermissionCatalog.cs`).

## N-7 (P3) statement has no production entry source
`GET /receivables/statement` is built and tested but answers 501 `statement_source_not_registered` in production. Needed to activate: an `IStatementEntrySource` implementation (signed movements of approved documents + allocations of one party/currency up to `to`, branch-scoped authorization) which requires (a) the sign convention per receivable/payable document type (PHASE-3.17 Q-PT-4, owned by the 3.15/3.16 type registrations), (b) a reader of SETTLED documents (the current readers return open items only) and (c) dated allocations (R3, Q-PT-3). Not in this package's write scope (`Receivables/*` is another package's area) and an owner/Cloud rule, never guessed. Unblock: Cloud supplies the source once 3.15/3.16 register types; no change is needed in the endpoint, the documents or the contract.

## N-8 (P4) no cheque export permission
No `company.cheques.export` exists: the report is authorized by `company.cheques.view` (branch-scoped) plus the shared export gate. Cloud / owner: decide whether a dedicated code is wanted. Also: the report needs the whole result in memory (bounded at 100,000 cheques by the read service's offset ceiling); a streaming reader would need a change in `Cheques/*` (outside this package).

## N-9 (P5) design run authorizes with the base report's EXPORT permission
Every existing producer that returns a `ReportDocument` (trial balance, general ledger, cash movement, statements, branch/cost-centre summaries via `export:true`) authorizes with the base report's export permission; the view-typed results are not documents. So a design run needs the base EXPORT permission (stricter than the package text "view", never wider). A view-only run would need document producers that authorize on view: a change in `LedgerReportService.cs` / `FinancialStatements.cs` (outside this package). Cloud: decide whether that is wanted.

## N-10 (P5) rounding in formulas
No shared rounding helper exists (pricing, costing, tax each round privately, all `MidpointRounding.AwayFromZero`). `round(x, n)` rounds half away from zero and the contract says so. Cloud: confirm or name a policy.

## N-11 (P5) audit event ids and persistence
Design save/share/disable audit ids are NOT allocated (seam `IReportDesignAudit`; proposal 1114..1117 in MIGRATION-REQUEST-1.md). No production store or audit exists: the endpoints answer 501 until Cloud lands the migration and registers both. The permission codes are not in `PermissionCatalog.cs` (CATALOG-REQUEST.md), so the PostgreSQL tests use a test-only `IDesignerAccess` for the designer's own gate.

## N-12 (P5) not delivered / not verified
- Two-company isolation at HTTP level on PostgreSQL: NOT VERIFIED (the test harness switches one company database at a time); store and service company scoping is proven in unit tests only.
- Exports do not embed the chart (the renderers have no chart support, no new package allowed); the series data is in the run response.
- Designer UI (slice d) is Codex's.

## N-4 (P1) tax JSON lists excluded document ids
The JSON screen lists `excludedDocumentIds` (an authorized viewer of the documents already sees those ids; needed so an operator can find a tampered snapshot). Exports carry the COUNT only (contract). The contract file states this.
