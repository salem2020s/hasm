# Print sources II: commercial documents, label resolver, standard templates (LW-M14 M-D)

Status: IMPLEMENTED as functions; NOT WIRED (Cloud calls the helpers and the map); not operational. Depends softly on M-C (`print-sources-operations.md`): it uses the same `IExtendedPrintSource` and `IPrintLabelResolver`.

## Wiring (Cloud)
```
builder.Services.AddHasmPrintApi();
builder.Services.AddHasmPrintSources();            // M-C
builder.Services.AddHasmCommercialPrintSource();   // M-D: commercial source + the permission-aware label resolver (replaces the id-only default)
app.MapPrintStandardTemplateEndpoints();           // M-D: standard template catalogue (read only)
```

## commercial_document (print type)
- Loaded through `CommercialDocumentManagementService.GetAsync` AS THE USER: the type gates (purchase / sales view per branch) and branch scope apply; a document the caller may not see is answered `404 print_document_not_found`, like a missing one.
- Final only: approved with an official number. A draft/submitted/cancelled document answers `409 print_document_not_final`.
- Production registers only `purchase_order`, so in production only purchase orders print; tests use the sales and purchase families.
- Dictionary: scalars `doc.number doc.type doc.date doc.party doc.branch doc.currency doc.status doc.note doc.total_net doc.total_tax doc.total_gross barcode_code128.number`; list `lines`: `line_no item unit quantity warehouse line_net`.
  Totals and `line_net` are the SEALED values of the document view (never recomputed); formatted with the shared money formatter (at least 2 decimals, never rounded).

## Label rules (answers N-326-10; decided default, flagged for Cloud security review)
The printed text of an entity referenced by id is the id only, unless the CALLER holds the master-data view permission and scope for that kind:
account `company.accounts.view` (company), party `company.parties.view` (company), item `company.items.view` (company), unit `company.units.view` (company), warehouse `company.warehouses.view` (warehouse scope), branch `company.branches.view` (branch scope).
The document's own view permission and the print permission never reveal names. Reads are bounded to the ids of the one document being printed (one read per id, no listing, no search). A missing, inactive, not permitted or failing lookup prints the id and never fails the print. Label text: `CODE - name` in the print language (Arabic name for `ar`, else English), falling back to the other language, then to the code alone.
Implementation: `PermissionAwarePrintLabelResolver` calls the master-data MANAGEMENT services (their own permission and scope apply); the unit read checks `company.units.view` then reads the one unit.
Note: the same resolver also applies to the M-C sources (branch, warehouse, cash account ids). Cash transfers carry CASH account ids; the resolver only resolves GL accounts, so a cash account always prints its id.

## Standard templates
`StandardPrintTemplates` holds ready layouts (closed vocabulary: `el`, `text`, `each`, placeholders, `barcode_code128.number`) for every printable type (`journal_entry`, `cash_voucher`, `stock_document`, `stocktake`, `cash_transfer`, `commercial_document`) x paper (`a4`, `a5`, `thermal`) x language (`en`, `ar`, Arabic = RTL root `dir`): 36 templates, version 1. Thermal layouts carry fewer columns.
- `GET /api/v1/company/print/standard-templates` -> `{ items: [{ documentType, paper, language, version }] }`.
- `GET /api/v1/company/print/standard-templates/{documentType}/{paper}/{language}` -> `{ documentType, paper, language, version, body }`; unknown type/paper/language `404 standard_template_not_found`; a malformed type value `400 invalid_request`.
- Permission `company.printtemplates.design` (existing); 401 without a session, 403 without it, 501 `print_not_enabled` while the print permissions are unregistered; any query parameter is `400`; `no-store`.
- Nothing is created, saved, published or activated by these routes. A company adopts a template by saving the returned `body` through the EXISTING `POST /api/v1/company/print/templates` (code, documentType, paper) and `POST .../{id}/versions`. The language is chosen per print request (`?language=`); the template text language is the one adopted.
Typography/layout choices are D-048 defaults (labels, column sets, `num` right/left alignment per direction).

## Safety
No posting, no migration, no new permission code. Printing never changes a document.

## NOT VERIFIED
Visual quality of the PDFs by a human (tests assert validity against the engine's own report, determinism, non-empty `%PDF` output and absence of layout failure only).
