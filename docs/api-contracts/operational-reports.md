# Contract: operational reports (Phase 3.23 a, b; LW-M1/P2 documents, LW-M6/P1 endpoints)

Status: WIRED. Engines and their authorization are unchanged. Routes are read-only, non-posting, `Cache-Control: no-store`; the company comes ONLY from the session (a `companyId` parameter is refused).

| reportId | Engine | View permission | Export |
|---|---|---|---|
| `branch-summary` | `LedgerReportManagementService.BranchSummaryAsync` | `company.ledgerreports.view` | `company.ledgerreports.export` (separate) |
| `cost-center-summary` | `CostCenterSummaryAsync` | same | same |
| `tax-report` | `TaxReportManagementService.ReportAsync` | `company.tax.view` (company-wide) + `company.commercialdocs.view` (+ `company.purchasing.view` for purchase types) | no separate code exists: the same engine permissions plus the shared export gate (NEEDS N-2) |

A viewer limited to cost centres is refused the branch summary (403) and uses the cost-centre summary. Parents do not roll up descendants in the cost-centre summary.

## Routes
`GET /api/v1/company/reports/{branch-summary|cost-center-summary|tax-report}`

| Parameter | branch-summary | cost-center-summary | tax-report |
|---|---|---|---|
| `from`, `to` (`yyyy-MM-dd`, both required) | yes | yes | yes |
| `branchId` (guid) | yes | yes | yes |
| `costCenterId` (guid) | no | yes | no |
| `excludeClosing` (bool) | yes | yes | no |
| `docType` (`[a-z0-9_]{1,40}`) | no | no | yes |
| `format` (`csv`, `xlsx`, `pdf`; absent or `json` = screen), `columns` (comma list of column keys), `lang` (`ar`, `en`) | yes | yes | yes |

Order of checks: authentication (401) -> company selected (409 `company_not_selected`) -> permission held anywhere (403 `forbidden`, BEFORE any parameter is looked at) -> unknown or malformed parameter (400 `invalid_request` with `fields`, or `invalid_range`) -> the engine authorizes again with its own scope rules (403) and validates the range (400 `validation_failed`). Export admission (429 `export_busy` / `export_rate_limited`), `409 export_too_large`, `400 unsupported_format` / `invalid_columns` are the shared export service's.

## Screen JSON
Dimension reports: `{ dimension: "branch"|"costcenter", from, to, baseCurrency, totals: {opening, debit, credit, closing}, rows: [{ id, code, nameAr, nameEn, opening, debit, credit, closing }] }`. Amounts are exact decimal strings with four places; the rows sum to the totals.

Tax report: `{ from, to, includedDocuments, excludedDocumentIds: [guid], rows: [{ docType, currency, taxId, taxCode, treatment, ratePercent, documents, base, amount }], totals: [{ docType, currency, documents, net, tax, gross }] }`. Currencies are never added; returns are not netted. A snapshot that fails verification is never summed: its id is listed on the screen (the caller already sees the document), the export announces the COUNT only (notice `tax_snapshot_excluded`).

## Export files
Dimension columns: code, nameAr, nameEn, opening, debit, credit, closing (Money, base currency in the header); last row `Total`. Tax columns: docType, currency, taxCode, treatment, rate, documents, base, amount; detail rows then a `Subtotal` row per (docType, currency) carrying documents, net (base column) and tax (amount column). File names `branch-summary-<from>-<to>.<ext>` etc. One audit record per delivered file (`ReportAuditEvents.Exported`); a refusal is audited too.

## Definitions
`OperationalReportDefinitions.All` / `.Combined` (Reporting) hold the ids, titles, parameters and columns in the `ReportDefinition` shape. They are NOT in `ReportDefinitions.All`, so `/reports/definitions` does not list them yet (NEEDS N-1).

Blocked / not available: receivable and payable based reports (3.17), sales/purchase movement (3.16), profitability (3.13), bank (3.20).
