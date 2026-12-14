# Document movement report (customer and supplier invoice movement)

Status: IMPLEMENTED as functions only (LW-M14 M-A). NOT WIRED, NOT OPERATIONAL. Requirement: `docs/REPORTING-REQUIREMENTS.md` item 5.

`GET /api/v1/company/document-reports/movement` (read-only; company only from the server session; `Cache-Control: no-store`).

## Scope and honesty about production
The report reads APPROVED commercial documents (status approved, official number). Families are never mixed: `family=sales` reads `sales_invoice`, `sales_return` (and the other sales types if present); `family=purchase` reads `supplier_invoice`, `purchase_return` (and the other purchase types). Returns are never netted against invoices: every figure is a block per (document type, currency). Currencies are never added (no rate conversion).
Production registers only `purchase_order` today, so in production the purchase family lists purchase orders and the sales family is empty. The HTTP layer is tested with a composition that registers the sales and purchase families. This is a limitation of the registered types, not of the report.
Not part of this report: profitability / net profit (item 7 needs posted cost of sales).

## Parameters (every unknown, malformed or repeated single-valued parameter = `400 validation_failed` with the field)
`family` (required: `sales|purchase`), `docType` (must belong to the family), `partyId` (customer for sales, supplier for purchase), `itemId`, `itemGroupId`, `warehouseId` (repeatable, at most 50; line warehouse), `branchId`, `from`, `to` (required, `yyyy-MM-dd`, inclusive, at most 5 years), `groupBy=none|party|item|itemGroup|warehouse|branch` (exactly one dimension), `view=detail|summary`, `offset`, `limit` (default 200, max 1000), `format=json|csv|xlsx|pdf`, `columns` and `lang=en|ar` (only with an export format).
The reporting period is the DOCUMENT DATE (never the creation time).

## Values: sealed snapshots only
Net, tax, gross and quantities come only from the sealed snapshots of the document and its lines. Verification, fail closed: (1) the document tax snapshot exactly as `TaxReportService` (stored hash equals the snapshot content hash, then `TaxSnapshots.Verify`); (2) the stored header totals equal the snapshot totals; (3) every line's pricing snapshot is verified with the existing verification of its family (sales: stored hash equals `PricingSnapshot.ContentHash` and `PricingSnapshots.Verify`, and the stored line net equals the snapshot's; purchase: the SHA-256 of the sealed entered-price JSON equals the stored hash and the JSON's `LineNet` equals the stored line net) and the stored line net equals the net sealed for that line number in the tax snapshot. For purchase lines the full `PurchasePricingSnapshots.Verify` needs the purchase price table columns; the line pricing columns of the commercial line are verified by hash and net (recorded as a D-048 limitation).
A document failing any check is NOT counted; it is listed in `unverifiedDocumentIds` and the answer has `complete: false` (and exports carry a notice). Nothing is recomputed from today's prices, taxes or costs.
`itemGroupId` and `groupBy=itemGroup` use the LIVE group membership of the item (the snapshot holds no group); every such output is labelled live (`itemGroupClassification: "live"`, column "Item group (live)", notice `item_group_live`). It is a display classification, never a sealed value.
Quantities are in document units; `mixedUnits: true` flags a total or group that added lines of more than one unit.

## Authorization (before paging and totals)
`company.commercialdocs.view` per branch AND `company.purchasing.view` (purchase family) / `company.sales.view` (sales family) per branch, applied inside the SQL. A branch the caller cannot see contributes nothing to any row, total or unverified list. No grant for the requested family = `403 forbidden`. 401 without a session, `409 company_not_selected`.

## Response (json)
`{ family, docType, from, to, periodBasis: "document_date", groupBy, view, complete, unverifiedDocumentIds[], includedDocuments, itemGroupClassification: "live", total, offset, limit, rows[] | groups[], subtotals[]?, totals[] }`.
Row: `documentId, docType, officialNumber, documentDate, branchId, partyId, currency, lineNo, itemId, unitId, itemGroupId, warehouseId, quantity, net, tax, gross` (exact decimal strings; ids are the drill-down keys). Ordering is total: document date, official number, document id, line number. `detail` pages the lines, `summary` pages the groups; `totals` always cover the whole filtered result (one per document type and currency: `documents, lines, quantity, mixedUnits, net, tax, gross`).
`409 report_too_large` above 50,000 matching documents (never truncated).

## Export
`format=csv|xlsx|pdf` through the shared `ReportExportService` (complete filtered result regardless of paging, `export_too_large` as the shared limit, audited by the shared exporter as event 1110/1111/1112, admission control of `ExportGate`). TEMPORARY FAIL-CLOSED BOUNDARY: no export permission code exists for this report, so an export needs the same view permissions as the read. This is NOT a permanent authorization (see ACTIVATION BOUNDARY in the milestone evidence). Report definition: `DocumentMovementReportDefinitions.Movement` (a separate list; `ReportDefinitions.All` is untouched).

## Wiring (Cloud)
`builder.Services.AddHasmDocumentMovementReport();` and `app.MapDocumentMovementEndpoints();` (takes `IEndpointRouteBuilder`; needs `ReportExportService`/`ExportGate`/`CompanyConfigurationService` that Program.cs already registers).
