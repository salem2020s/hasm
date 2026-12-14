# DS-01 Report screens (one shared report-viewer pattern + per-report parameters and columns)

Label: CONTRACT-DERIVED, BASELINE-DERIVED, NEEDS FIDELITY REVIEW. Tasks: T-UI-002 (11 units). Pattern source: existing `ReportCenter.tsx`, `FinancialStatements.tsx`, `LedgerReports.tsx`, `CashMovementReport.tsx`; v1.0 section 6 (reports); Rev 4/5 field sizing. Common rules: [DS-00](DS-00-COMMON-PATTERNS.md). Requirement trace: `docs/REPORTING-REQUIREMENTS.md` items; SRS section 13 and 19 (reports) via `docs/RELEASE1-TRACEABILITY.md`.

## 1. Purpose and pattern
One reusable viewer for every read-only report: parameter bar, result region, totals/notices strip, export menu. A report is a registry entry (id, title keys, parameter descriptors, column descriptors, permission, export formats); NO per-report screen code beyond the entry. Width policy `operational`.

## 2. Layout (regions top to bottom)
1 page header (title, company/branch context, as-of/period chip); 2 parameter bar (`.field-row`, wraps; Run primary, Reset, Export `ActionMenu` csv/xlsx/pdf; Save as design links to DS-09 when the report is designable); 3 notice strip (server `notices[]`, `complete:false`, `partialScope`, `itemGroupClassification:"live"`, `mixedUnits`; each with an icon and text); 4 result `DataTable` (sticky header, footer = totals row from server) with `Pagination` when the contract pages (`offset/limit` or `skip/take`); 5 drill-down: row link opens the owning document/ledger route in the same workspace (unsaved guard).
1920x1080: parameter bar one row, table full width. 1366x768: parameters wrap to <= 2 rows; calculator side-docked. 960x600: parameter bar collapses behind a "Parameters" disclosure showing a one-line summary; first 3 result rows and the export action visible.

## 3. Parameter field sizes
date `S`; date range `S`+`S`; branch/warehouse/party/item/group `L` (`SearchPicker`, server-paged; multi-warehouse chip list max 50); doc type, state, direction, kind `M` (`Combobox`); checkbox flags (`excludeClosing`, `openOnly`, `includeZero`) inline; `buckets` (ageing) `M` text, validated client-side only for shape (strictly ascending positive integers, <= 12), server authoritative; `lang` follows UI language, not a field. Required parameters marked and validated before Run; a missing one never produces a request.

## 4. Per-report registry (columns from the cited contract; money/quantity numeric, end-aligned)
| Report | Contract | Required params | Columns (default; rare ones in ColumnChooser) |
|---|---|---|---|
| Branch / cost-centre summary | `operational-reports.md` | from, to | branch or cost centre, debit, credit, net; `excludeClosing` |
| Tax report | same | from, to | doc type, family, net, tax, gross by tax code/class (server groups) |
| Stock valuation | `stock-valuation-export.md` | asOf | item code, name, warehouse, unit, quantity, average unit cost, value; screen = `GET /stock-balances?asOf` (exists), export = valuation route |
| Receivables/payables ageing | `cheques-receivables-read.md`, `receivables-statement.md` | kind, asOf | party, currency, one column per `bucketLabels[i]`, no-due-date, total; currency totals footer (never summed across currencies) |
| Receivables statement | `receivables-statement.md` | party, range | date, document, debit, credit, running balance |
| Cheque register report | `cheque-report.md` | none | state, direction, branch, party, bank, cheque no., currency, amount, issue, due; filters state/direction/due range/openOnly |
| Aggregation trial balance | `aggregation.md` | from, to | company, account, debit, credit; `isPartialScope` badge per company (must not be shown as a group total); no company filter exists |
| Document movement | `document-movement-report.md` | family, from, to | official no., date, doc type, branch, party, item, unit, warehouse, qty, net, tax, gross; groupBy switch; `unverifiedDocumentIds` drawer |
| Daily transactions | `daily-transaction-report.md` | day/range | per contract columns (read the contract at implementation) |
| Bank reconciliation report | `bank-reconciliation-report.md` | account, session | matched/unmatched lines, difference per currency |
| Tracking balances / expiry register / trace | `tracking-reports.md` | itemId or kind | item, warehouse, lot/serial, expiry, state (valid/expiring_soon/expired), qty; trace = ledger order movements |
| Numbering continuity | `numbering-register.md` | type, fiscal year | number, issued at, gap/duplicate flags |
| Document flow | `document-flow.md` | document id, depth 0..8 | graph rendered as an indented chain list (kinds fulfils/invoices/returns/amends), no canvas |
| Commercial reconciliation | `commercial-reconciliation.md` | asOf | per contract; read-only banner "not a posting" |
| Inter-branch clearing balance | `inter-branch-clearing-balance.md` | range | blocked by owner P11 (mapping): renders "mapping not configured" state |

## 5. States (beyond DS-00)
`501 report_designer_not_enabled`/`..._not_enabled` = gated panel; `429 export_busy|export_rate_limited` = export menu disabled with countdown from `Retry-After`; `409 export_too_large` = message asking to narrow filters; `complete:false` = persistent warning above table AND the same notice carried into the export (server does it).

## 6. Interaction and keyboard
`Ctrl+Enter` in the parameter bar runs; `Enter` on a result row opens drill-down; `Shift+F10`/context key opens the row action menu; column sort only where the contract defines ordering (otherwise no sort affordance).

## 7. Acceptance (measurable; plus DS-00 A1-A8)
Parameter bar <= 2 rows at 1366x768 and <= 1 summary row at 960x600; table shows >= 8 rows at 1366x768 without page scroll; totals footer visible; export menu reachable by keyboard; ageing bucket header text from catalogs for every `bucketLabels` value (test enumerates labels `current,1-30,...,over_90`); no sum across currencies is ever displayed; partial-scope total never labelled "total".
Test hints: one parameterised component test over the registry (both locales); geometry test for 3 reference reports (ageing, tax, movement).
