# DS-01 Report registry (delta of pattern PP-4; one registry entry per report, no per-report screen code)

Label: CONTRACT-DERIVED, derived, needs fidelity review. Pattern: PP-4 in [../PAGE-PATTERNS.md](../PAGE-PATTERNS.md) (layout, states, keyboard, export refusals, 960x600 behaviour via `CollapsibleFilters` all live there and in [DS-00](DS-00-COMMON-PATTERNS.md); not repeated). Task T-UI-002 (11 units); width `operational`. Instances to copy: `ReportCenter.tsx`, `FinancialStatements.tsx`, `LedgerReports.tsx`, `CashMovementReport.tsx`. Requirement trace: `docs/REPORTING-REQUIREMENTS.md`; SRS 13 and 19 via `docs/RELEASE1-TRACEABILITY.md`.

A report is a registry entry: id, title keys, parameter descriptors, column descriptors, permission, export formats; the report-designer "Save as design" link (DS-09) appears only when the report is designable.

## 1. Parameter descriptor field sizes (the only parameter rules specific to reports)
date `S`; date range `S`+`S`; branch/warehouse/party/item/group `L` (`SearchPicker`, server-paged; multi-warehouse list max 50 = MultiSelectPicker request, DS-00 section 2, fallback removable `DataTable` list); doc type, state, direction, kind `M` (`Combobox`); flags (`excludeClosing`, `openOnly`, `includeZero`) inline; `buckets` (ageing) `M` text, shape-validated only (strictly ascending positive integers, at most 12), server authoritative. `lang` = the UI language (not a field) until the Revision 6 output render context slice lands (`revision-6/IMPLEMENTATION-TRACKER.md` section 2 item 8, open); the output-language selector with requested/effective notice is a DEFERRED requirement (inventory row 26). A missing required parameter never produces a request.

## 2. Per-report registry (columns from the cited contract; money and quantity numeric, end-aligned)
| Report | Contract | Required params | Columns (default; rare ones in ColumnChooser) | Route status (WIRED / NOT WIRED / PROPOSED) |
|---|---|---|---|---|
| Branch / cost-centre summary | `operational-reports.md` | from, to | branch or cost centre, debit, credit, net; `excludeClosing` | WIRED |
| Tax report | same | from, to | doc type, family, net, tax, gross by tax code/class (server groups) | WIRED |
| Stock valuation | `stock-valuation-export.md` | asOf | item code, name, warehouse, unit, quantity, average unit cost, value; screen = `GET /stock-balances?asOf` (exists), export = valuation route | WIRED (screen route `stock-balances` exists) |
| Receivables/payables ageing | `cheques-receivables-read.md`, `receivables-statement.md` | kind, asOf | party, currency, one column per `bucketLabels[i]`, no-due-date, total; currency totals footer (never summed across currencies) | status line not stated in the contracts: UNCONFIRMED, treat as NOT WIRED until confirmed |
| Receivables statement | `receivables-statement.md` | party, range | date, document, debit, credit, running balance | status line not stated: UNCONFIRMED |
| Cheque register report | `cheque-report.md` | none | state, direction, branch, party, bank, cheque no., currency, amount, issue, due; filters state/direction/due range/openOnly | status line not stated: UNCONFIRMED |
| Aggregation trial balance | `aggregation.md` | from, to | company, account, debit, credit; `isPartialScope` badge per company (must not be shown as a group total); no company filter exists | NOT WIRED to any UI (contract line 25); route status UNCONFIRMED |
| Document movement | `document-movement-report.md` | family, from, to | official no., date, doc type, branch, party, item, unit, warehouse, qty, net, tax, gross; groupBy switch; `unverifiedDocumentIds` drawer | NOT WIRED |
| Daily transactions | `daily-transaction-report.md` | day/range | document id link, doc type, family, official number, document date, branch, party, currency, status, provisional flag, net, tax, gross (exact strings or null); summary footer per (family, docType, currency) from the server; params from, to (<= 5 years), partyId, representativeId, warehouseId (<= 50), branchId, docType, status (default approved), offset/limit (default 200, max 1000); `unverifiedDocumentIds` drawer; `409 report_too_large` | NOT WIRED |
| Bank reconciliation report | `bank-reconciliation-report.md` | account, session | matched/unmatched lines, difference per currency | NOT WIRED |
| Tracking balances / expiry register / trace | `tracking-reports.md` | itemId or kind | item, warehouse, lot/serial, expiry, state (valid/expiring_soon/expired), qty; trace = ledger order movements | NOT WIRED |
| Numbering continuity | `numbering-register.md` | type, fiscal year | number, issued at, gap/duplicate flags | NOT WIRED |
| Document flow | `document-flow.md` | document id, depth 0..8 | graph rendered as an indented chain list (kinds fulfils/invoices/returns/amends), no canvas | NOT WIRED |
| Commercial reconciliation | `commercial-reconciliation.md` | asOf | sections `stock_valuation`, `physical_track`, `commercial_accounting` each with implemented flag, `unavailableReason`, isEmpty and findings (check, count, sample ids); report-level `complete` and `clean` badges (text + icon; incomplete is never shown clean); read-only banner "not a posting"; `company.reconciliation.view` at company scope | NOT WIRED |
| Inter-branch clearing balance | `inter-branch-clearing-balance.md` | range | blocked by owner P11 (mapping): renders "mapping not configured" state | NOT WIRED (and owner P11) |

## 3. Report-specific states and acceptance
`501 report_designer_not_enabled`/`..._not_enabled` = gated panel; `complete:false` = persistent warning above the table (the server carries the same notice into the export). Ageing: bucket header text from the catalogs for every `bucketLabels` value (test enumerates `current,1-30,...,over_90`); no sum across currencies; a partial-scope total is never labelled "total". Table sort affordance only where the contract defines ordering. Test: one parameterised component test over the registry (both locales); geometry test for three reference reports (ageing, tax, movement); parameter bar at most 2 rows at 1366x768 and the summary line at 960x600.

