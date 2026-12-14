# DS-01 Report screens (one shared report-viewer pattern + per-report parameters and columns)

Label: CONTRACT-DERIVED, BASELINE-DERIVED, derived, needs fidelity review. Nearest approved analogue (G1, DS-00 section 7): production `ReportCenter` / `FinancialStatements` evidence and the v1.0 section 6 table pattern; regions with no analogue (per-report columns, notice strip) stay G1 OPEN. Tasks: T-UI-002 (11 units). Pattern source: existing `ReportCenter.tsx`, `FinancialStatements.tsx`, `LedgerReports.tsx`, `CashMovementReport.tsx`; v1.0 section 6 (reports); Rev 4/5 field sizing. Common rules: [DS-00](DS-00-COMMON-PATTERNS.md). Requirement trace: `docs/REPORTING-REQUIREMENTS.md` items; SRS section 13 and 19 (reports) via `docs/RELEASE1-TRACEABILITY.md`.

## 1. Purpose and pattern
One reusable viewer for every read-only report: parameter bar, result region, totals/notices strip, export menu. A report is a registry entry (id, title keys, parameter descriptors, column descriptors, permission, export formats); NO per-report screen code beyond the entry. Width policy `operational`.

## 2. Layout (regions top to bottom)
1 page header (title, company/branch context, as-of/period chip); 2 parameter bar (`.field-row`, wraps; Run primary, Reset, Export `ActionMenu` csv/xlsx/pdf; Save as design links to DS-09 when the report is designable); 3 notice strip (server `notices[]`, `complete:false`, `partialScope`, `itemGroupClassification:"live"`, `mixedUnits`; each with an icon and text); 4 result `DataTable` (sticky header, footer = totals row from server) with `Pagination` when the contract pages (`offset/limit` or `skip/take`); 5 drill-down: row link opens the owning document/ledger route in the same workspace (unsaved guard).
1920x1080: parameter bar one row, table full width. 1366x768: parameters wrap to <= 2 rows; calculator side-docked. 960x600: parameter bar collapses behind a "Parameters" disclosure showing a one-line summary (disclosure = NEW SHARED COMPONENT REQUEST (Cloud-owned, packages/ui): Disclosure; fallback = a toggle button showing/hiding the existing parameter `.field-row`); first 3 result rows and the export action visible.

## 3. Parameter field sizes
date `S`; date range `S`+`S`; branch/warehouse/party/item/group `L` (`SearchPicker`, server-paged; multi-warehouse list max 50 = NEW SHARED COMPONENT REQUEST (Cloud-owned, packages/ui): MultiSelectPicker; fallback = `SearchPicker` adding to a removable `DataTable` list); doc type, state, direction, kind `M` (`Combobox`); checkbox flags (`excludeClosing`, `openOnly`, `includeZero`) inline; `buckets` (ageing) `M` text, validated client-side only for shape (strictly ascending positive integers, <= 12), server authoritative; `lang`: until the Revision 6 output render context slice lands (tracker `revision-6/IMPLEMENTATION-TRACKER.md` section 2 item 8, still open), `lang` = the UI language and is not a field. The Revision 6 output-language selector with the requested/effective-language notice (`revision-6/Master-review.md` lines 83 and 124; lab `reports` page) is a DEFERRED requirement, not decided here: tracker row L6 item 8 / gap inventory row 26. Required parameters marked and validated before Run; a missing one never produces a request.

## 4. Per-report registry (columns from the cited contract; money/quantity numeric, end-aligned)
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

## 5. States (beyond DS-00)
`501 report_designer_not_enabled`/`..._not_enabled` = gated panel; `429 export_busy|export_rate_limited` = export menu disabled with countdown from `Retry-After`; `409 export_too_large` = message asking to narrow filters (all rendered with the shared `Banner`; the admission decision is made by the backend `ExportGate`, which is not a frontend component); `complete:false` = persistent warning above table AND the same notice carried into the export (server does it).

## 6. Interaction and keyboard
`Ctrl+Enter` in the parameter bar runs; `Enter` on a result row opens drill-down; `Shift+F10`/context key opens the row action menu; column sort only where the contract defines ordering (otherwise no sort affordance).

## 7. Acceptance (measurable; plus DS-00 A1-A8)
Parameter bar <= 2 rows at 1366x768 and <= 1 summary row at 960x600; table shows >= 8 rows at 1366x768 without page scroll; totals footer visible; export menu reachable by keyboard; ageing bucket header text from catalogs for every `bucketLabels` value (test enumerates labels `current,1-30,...,over_90`); no sum across currencies is ever displayed; partial-scope total never labelled "total".
Test hints: one parameterised component test over the registry (both locales); geometry test for 3 reference reports (ageing, tax, movement).
