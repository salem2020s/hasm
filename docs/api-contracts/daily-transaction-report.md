# Daily transaction report

Status: IMPLEMENTED as functions only (LW-M14 M-B). NOT WIRED, NOT OPERATIONAL. Requirement: `docs/REPORTING-REQUIREMENTS.md` item 6.

`GET /api/v1/company/document-reports/daily-transactions` (read-only; company only from the session; `Cache-Control: no-store`).

## What it lists
The documents of the four types `sales_invoice`, `supplier_invoice` (purchase invoice), `sales_return`, `purchase_return` whose DOCUMENT DATE (never the creation time) is in `[from, to]` inclusive, ordered by document date, then official number (documents without one last), then id. Production registers only `purchase_order` today: in production the list is empty until the concrete types are registered; the HTTP layer is tested with a composition that registers them.

## Parameters (unknown, malformed or repeated single-valued = `400 validation_failed` with the field)
`from`, `to` (required, `yyyy-MM-dd`, at most 5 years), `partyId` (customer or supplier), `representativeId`, `warehouseId` (repeatable, at most 50; line warehouse), `branchId`, `docType` (one of the four), `status=approved|draft|submitted|rejected|cancelled|all` (default `approved`), `offset`, `limit` (default 200, max 1000), `format=json|csv|xlsx|pdf`, `columns` and `lang=en|ar` (only with an export format).
Representative: the column `SalesDocumentHeader.RepresentativeId` exactly as the 3.16 S1 service defines it (the broader representative model - user, employee or party - is not decided here). It applies to sales documents only: with a purchase `docType` it is `400 validation_failed` field `representativeId`; with no `docType` it selects sales documents only (D-048 assumption).

## Status semantics
`approved` documents carry their sealed, VERIFIED totals (same verification as the movement report: tax snapshot as `TaxReportService`, header totals equal to the snapshot, each line's pricing snapshot, line net equal to the tax snapshot's). A document failing verification is not listed or counted; it is named in `unverifiedDocumentIds` and `complete` is `false`.
Any other status is listed only when the status filter asks for it (`draft|submitted|rejected|cancelled|all`), with `status` (label), `provisional: true` and `net/tax/gross: null` (a draft has no sealed snapshot; totals are never computed; for the other non-approved statuses the totals are null too, fail closed D-048). A provisional document NEVER contributes to the period `summary`; `provisionalDocuments` counts them.

## Response (json)
`{ from, to, periodBasis: "document_date", status, complete, unverifiedDocumentIds[], provisionalDocuments, total, offset, limit, documents[], summary[] }`.
Document: `documentId, docType, family, officialNumber, documentDate, branchId, partyId, currency, status, provisional, net, tax, gross` (exact decimal strings or null). `summary` (whole filtered result, not the page): one row per (family, docType, currency): `documents, net, tax, gross`, equal to the sum of the listed approved documents. Currencies are never added; returns are separate rows (never netted).
`409 report_too_large` above 50,000 matching documents.

## Authorization
Same as the movement report: `company.commercialdocs.view` per branch AND `company.sales.view` / `company.purchasing.view` per branch, applied inside the SQL before totals. A purchase-only or sales-only holder sees only that family (a requested type of the other family is `403`). No grant = `403`; no session `401`; no company selected `409`.

## Export
`format=csv|xlsx|pdf` through the shared `ReportExportService` (complete filtered result, `export_too_large`, audit events 1110-1112, `ExportGate`). TEMPORARY FAIL-CLOSED BOUNDARY: no export code exists, so the export needs the same view permissions (not a permanent authorization). Definition: `DailyTransactionReportDefinitions.Daily` (separate list).

## Wiring (Cloud)
`builder.Services.AddHasmDailyTransactionReport();` / `app.MapDailyTransactionEndpoints();`
