# LW-M6 DONE (branch `local/LW-M6`, base `origin/main` 1ecefbaa)

Everything below was seen in command output in this supervised session unless it is under NOT VERIFIED.

## Delivered (read-only, non-posting, no migration, no accounting rule, no new permission code in the catalog)
| Phase | What | Where |
|---|---|---|
| P1 | `GET /api/v1/company/reports/branch-summary`, `cost-center-summary`, `tax-report` (+ csv/xlsx/pdf export through the shared exporter) | `Company/OperationalReportEndpoints.cs`, `Reporting/OperationalReportDefinitions.cs` |
| P2 | `GET /api/v1/company/stock-balances/valuation?format=` over `StockValuationReportService` | `Company/StockValuationEndpoints.cs` |
| P3 | `GET /receivables/ageing/export` (live) and `GET /receivables/statement` (fail-closed 501 while no entry source is registered, NEEDS N-7) | `Company/ReceivablesStatementEndpoints.cs`, `Reporting/ReceivablesReportDocuments.cs` |
| P4 | `GET /api/v1/company/cheques/report?format=` | `Company/ChequeReportEndpoints.cs`, `Reporting/ChequeReportDocuments.cs` |
| P5 | Report designer backend (3.25 a, b, c, e): strict design model, validator, closed formula grammar (decimal only), grouping/subtotals/chart series engine, nine producer adapters, service with ownership/sharing/versioning rules, export document, nine endpoints answering 501 until a real store exists | `Reporting/Designer/*`, `Company/ReportDesignerEndpoints.cs`, contract `docs/api-contracts/report-designer.md` |
| P6 | e2e specs E2E-019 (preferences; renumbered from E2E-017 at integration, the number was taken by the cheques and receivables spec) and E2E-018 (session company) + FINDING | `src/frontend/e2e-fullstack/specs/*`, `docs/E2E-FULLSTACK.md` |

Contracts for Codex: `operational-reports.md`, `stock-valuation-export.md`, `receivables-statement.md`, `cheque-report.md`, `report-designer.md`.

## Shared-file hunks (all listed)
- `src/backend/Hasm.Api/Program.cs`: +2 lines in total: `builder.Services.AddHasmReportEndpoints();` (after `AddHasmInbox`) and `app.MapHasmReportEndpoints();` (after `MapInboxEndpoints`). All five endpoint groups register inside `Lw6ReportSetup` (`OperationalReportEndpoints.cs`), so PR #793's `Program.cs` line merges trivially.
- `src/backend/Hasm.Infrastructure/Reporting/ReportModel.cs`: UNCHANGED. The three operational definitions live in `OperationalReportDefinitions.All`/`Combined` because merged tests enumerate `ReportDefinitions.All` exactly (NEEDS N-1).
- No existing source file, existing test or protected file was modified.

## Results seen
- Unit `tests/unit/Hasm.Infrastructure.Tests`: 4965 passed, 0 failed, 0 skipped (includes `ReportDesignerFormulaTests` 24, `ReportDesignerServiceTests` 29, `ReceivablesReportDocumentsTests` 8, `ChequeReportDocumentsTests` 4, `OperationalReportDocumentsTests` of LW-M1).
- `tests/integration/Hasm.Api.Tests`: 441 passed, 0 failed. The existing `RequestSizeLimitTests` found a real defect in my first designer routes (no explicit size limit; then a limit above the action limit for small bodies); fixed (design bodies 64 KiB + envelope, every other designer body 16 KiB via `RequestLimits.Action`, bodies declared with `Accepts<JsonElement>`) and the whole project rerun green.
- Real PostgreSQL through `scripts/test-pg/local-pg-test.sh`, final regression run of all seven classes in one run: 31/31 passed, 0 failed, 0 skipped, executed equals expected: OperationalReportEndpointTests 5, OperationalTaxReportEndpointTests 3, StockValuationEndpointTests 5, ReceivablesStatementEndpointTests 3, ChequeReportEndpointTests 4, ReportDesignerRunTests 6, ReportDesignerIsolationTests 5. Per-class history in `PG-RUNS.md`; registry lines requested in `PG-REGISTRY-REQUEST.md` (backend.yml untouched).
- Mutation checks: P1 (403-before-400 pre-check forced true: exactly the two ordering tests failed) and P5 (grand-total exemption removed: exactly the grouping test failed); both reverted.
- Accounting references: figures are those the audited engines already compute; books per `docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md` L-1; ageing basis (due date, buckets a display setting) per `docs/PHASE-3.17.md` Q-R7. No entry defines a report layout; none invented. Nothing posts (D-214 untouched).

## NOT VERIFIED / not delivered (details in NEEDS.md)
- `scripts/e2e-fullstack/run.sh` and `npm run typecheck`: NOT RUN (npm is not on the PATH of this session, `src/frontend/node_modules` is absent, the script is outside the allowed commands). E2E-017/018 are written against the code but never executed (FINDING.md lists the two assumptions to check on first run). Switching between two own companies is not covered (the harness can seed memberships in company A only).
- Designer persistence: no table, so no production store: all designer routes answer 501 `report_designer_not_enabled` until Cloud lands `MIGRATION-REQUEST-1.md` and registers a store and audit (N-11). The designer's own permission codes are not in `PermissionCatalog.cs` (`CATALOG-REQUEST.md`); the PostgreSQL designer tests use a test-only `IDesignerAccess`, everything else (producers, scope, export gate, ledger) is real.
- Two-company isolation of the designer over HTTP on PostgreSQL: not verified (N-12); proven company-scoped in unit tests only.
- A design run needs the base report's EXPORT permission (the document producers authorize that way, N-9); `round()` rounds half away from zero (no shared helper, N-10); exports carry the result rows, not a drawn chart (N-12).
- P3 party statement cannot be activated in production (no source of signed movements, N-7); no cheque or tax export permission exists (N-8, N-2).
- The ASSIGNMENT-LW-M2.md "How to work" file is not in this checkout (N-0): evidence files follow this package's text.
- `ERRORCODES-REQUEST.md`, `CATALOG-REQUEST.md`, `PG-REGISTRY-REQUEST.md`, `MIGRATION-REQUEST-1.md` are requests only; no Cloud-owned file was edited.

## Commits
1750a03a P1, 1ada19e6 P2, 4a6f4b30 P3, d3767fcc P4, f52a17bf P5 code and unit tests, 19bce9dd P5 PostgreSQL tests and contract, f2565442 P6, plus the final size-limit fix and this file.
