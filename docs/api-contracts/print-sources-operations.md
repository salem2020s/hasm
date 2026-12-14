# Print sources I: stock documents, stocktakes, cash transfers (LW-M14 M-C)

Status: IMPLEMENTED as functions; NOT WIRED (Cloud calls `AddHasmPrintSources()` right after `AddHasmPrintApi()`); not operational. No route is added: the existing
`POST /api/v1/company/print/documents/{documentType}/{documentId}/print?paper=&language=` serves every registered type, and the template routes
(`/api/v1/company/print/templates`) accept templates for the new types because the decorated dictionary provider knows them.

## Types (constants in `ExtendedPrintDocumentTypes`; `PrintDocumentTypes` is untouched)
| documentType | source | loads through | final when |
|---|---|---|---|
| `stock_document` | `StockDocumentPrintSource` | `StockDocumentManagementService.GetAsync` | status approved and an official number |
| `stocktake` | `StocktakePrintSource` | `StocktakeManagementService.GetAsync` | status approved and an official number |
| `cash_transfer` | `CashTransferPrintSource` | `CashTransferManagementService.GetAsync` | an approval with an official number exists |

Only FINAL documents print (assumption N-326-9): a draft, submitted, rejected or cancelled document answers `409 print_document_not_final`.
A cash transfer has no approval while financial posting is closed (D-214), so in production every transfer answers `409 print_document_not_final`; the source is ready for the day approval is opened.

## Who may print
Both are needed: the print permission `company.printtemplates.print` (company scope, checked by the print API) AND the family's own view permission with its own scope
(stock documents and stocktakes: warehouse scope; cash transfers: branch scope). A user who lacks the second gets the SAME `404 print_document_not_found` as for a missing document (no existence leak).

## Dictionaries (field allow-lists; every printed figure is a formatted string of the source decimal, never recomputed)
- `stock_document` scalars: `doc.number doc.kind doc.date doc.branch doc.source_warehouse doc.target_warehouse doc.reference doc.note doc.status barcode_code128.number`; list `lines`: `line_no item unit quantity base_quantity base_unit notes`.
  `item` and `unit` are the CODES the document view carries. The view holds no cost, so none is printed.
- `stocktake` scalars: `doc.number doc.date doc.branch doc.warehouse doc.reference doc.note doc.status barcode_code128.number`; `lines`: `line_no item unit counted_quantity book_quantity variance base_unit reason` (counted and variance are empty while a line is not counted).
- `cash_transfer` scalars: `doc.number doc.date doc.branch doc.from_account doc.to_account doc.currency doc.amount doc.reference doc.note doc.status barcode_code128.number`; `lines`: `line_no account debit credit` (the two sides of the transfer: target debited, source credited).
Numbers use `PdfReportRenderer.FormatMoney(d, 2)` (grouped, at least 2 decimals, never rounded). Bidi embedding/override controls and control characters are stripped by the existing renderer.

Warehouse, branch and account fields go through `IPrintLabelResolver`; the default `NullPrintLabelResolver` prints the entity id only (no master-data names). The permission-aware resolver is M-D.

## Composition
`CompositePrintDocumentSource` and `CompositePrintDataDictionaryProvider` wrap the previously registered production source and provider (journal and voucher are delegated unchanged) and route the
`IExtendedPrintSource` registrations by `DocumentType`; any other type answers null / unknown. A duplicate or merged type among the extended sources fails at construction.
`AddHasmPrintSources()` is idempotent and throws if `AddHasmPrintApi()` was not called first.

## Safety
Printing never changes a document (the only write is the existing seal row of the print API on first print). Nothing is posted. No migration, no new permission code.

## NOT VERIFIED
Visual quality of printed PDFs by a human.
