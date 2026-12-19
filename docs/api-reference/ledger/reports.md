# Ledger reports (`/api/v1/company/reports`)

Status: WIRED (`MapLedgerReportEndpoints`, `src/backend/Hasm.Api/Company/LedgerReportEndpoints.cs:18-27`). Shared behaviour: [CONVENTIONS](../CONVENTIONS.md). Existing contract covering related reports: `docs/api-contracts/operational-reports.md`, `docs/api-contracts/bank-reconciliation-report.md`. Read-only; data come from the posted journal only (`LedgerReportEndpoints.cs:11-15`).

## Routes
| METHOD | Path | Permission and scope | Success | Errors | Notes |
|---|---|---|---|---|---|
| GET | /api/v1/company/reports/definitions | the `ViewPermission` of each report definition (list is filtered to reports the caller may view) | 200 `{reports[]{id,titleAr,titleEn,canExport,formats,supportsComparison,supportsGrouping,parameters[],columns[]}}` | 401 | `:66-81`; service `LedgerReportService.cs:486-492` |
| GET | /api/v1/company/reports/discovery | the view code of each listed report held for an exercisable scope (every entry of the discovery list whether or not it is in the report catalogue, including receivables-ageing, payables-ageing and cheque-register; empty list without a grant) | 200 `{reports[]{family,id,titleAr,titleEn,canExport,formats,parameters[],columns[]}}` | 401 | `ReportDiscoveryEndpoints.cs`; service `ReportDiscoveryService.cs`; no-store |
| GET | /api/v1/company/reports/period | any report-definition view permission (403 when none) | 200 `{current{from,to,fiscalYearId,fiscalPeriodId,label},comparative,comparativeUnavailable}` | 400 invalid_comparison, 403 | `:94-101`; service `:546-550` |
| GET | /api/v1/company/reports/trial-balance | `company.ledgerreports.view` (branch or cost-centre scoped); `company.ledgerreports.export` when `format` is not json | 200 JSON body, or a file for `format=csv\|xlsx\|pdf` | 400 invalid_comparison, 400 invalid_range, 403, 429 export_rate_limited, 429 export_busy | `:105-132`; export `:35-64`; service `:417-423` |
| GET | /api/v1/company/reports/general-ledger | `company.ledgerreports.view` (branch or cost-centre scoped); `company.ledgerreports.export` for export | 200 JSON body (lines with `runningBalance`), or a file | 400 invalid_range, 400 invalid_grouping, 403, 429 | `:141-168`; service `:459-464` |
| GET | /api/v1/company/reports/reconciliation | `company.ledgerreports.view` (branch or cost-centre scoped) | 200 `{from,to,baseCurrency,allPassed,checks[]}` | 400 invalid_range, 403 | `:208-224`; service `:537-542` |
| GET | /api/v1/company/reports/cash-movement | `company.cashaccounts.view` (account branch) and `company.ledgerreports.view`; export needs `company.ledgerreports.export` | 200 JSON with `cashAccount` (bank number masked) and `lines`, or a file; `Cache-Control: no-store` set | 400 invalid_cash_account, 400 invalid_range, 403, 404, 429 | `:174-206`; doc comment `:170-173` |

## Order of checks
Session and company, then parameter shape (`invalid_comparison`, `invalid_range`, `invalid_grouping`, `invalid_cash_account`), then the service evaluates the permission and the scope (`403`) and validates the range: `to` before `from` or a range above the service maximum is `400 invalid_range` through the service (`LedgerReportService.cs:409-415`). A branch filter outside the caller's branches is refused (403) for pure branch viewers (`:412-413`). The maximum range is `366 x MaxRangeYears` days (`LedgerReportService.cs:411`; `ReportPeriods.cs:48`); `MaxRangeYears` is a report option whose default is 100 years (`ReportModel.cs:18`), so a deployment may set a smaller value. Report options also carry the export limits `MaxExportRows` (default 500 000) and `MaxPdfRows` (default 50 000) (`ReportModel.cs:14-16`); the 5000-row general-ledger export cap quoted below is a separate service rule and the two were not reconciled here.
There is NO request body in this group: every input is a query parameter.

## Query parameters
- trial-balance: `from,to,fiscalYearId,fiscalPeriodId,comparison(none|previous_period|previous_year),branchId,costCenterId,includeZero,excludeClosing,maxLevel,sort,format,columns,lang`. At least one of range or fiscal year or period is required (`:111`).
- general-ledger: `accountId` (required), `from,to,fiscalYearId,fiscalPeriodId,branchId,costCenterId,limit(default 200),offset,excludeClosing,grouping(month|none),format,columns,lang` (`:141`). An export is never paged and is limited to 5000 rows by the service (`:464`).
- reconciliation: `from,to,fiscalYearId,fiscalPeriodId,branchId,costCenterId,excludeClosing` (`:208`).
- cash-movement: `cashAccountId` (required), the same range parameters, `limit(default 200),offset,excludeClosing,format,columns,lang` (`:174`).

## Export
`format` other than `json` (empty counts as json) selects the shared export service (`:32`); `lang=ar` selects Arabic (`:48`). Admission control refuses before any query: `429 export_rate_limited` or `429 export_busy`, with `Retry-After` (`:38-43`). The file is returned with `Cache-Control: no-store` and removed when the response ends (`:61-63`). Amounts are 4-decimal strings; rates 10 decimals; dates `yyyy-MM-dd` (`:29-30`, `:164`).

## Not included
Financial statements (see [statements](statements.md)); other operational reports (see the contracts linked above).

## Sources
- `src/backend/Hasm.Api/Company/LedgerReportEndpoints.cs:18-225`
- `src/backend/Hasm.Infrastructure/Ledger/LedgerReportService.cs:395-550`
- `src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs:301-302`, `:379`
