# API contract: print templates and document printing (phase 3.26)

Status: DELIVERED by LW-M12 M-A, WIRED by the Cloud intake (permissions registered in no preset role, so nobody can use it until a role is granted; see `docs/evidence/lw-m12/INTAKE.md`). Originally INERT: Not reachable until Cloud registers the four permissions and wires `AddHasmPrintApi` / `MapHasmPrintApi` (see `docs/evidence/lw-m12/M-A/WIRING-REQUEST.md`). Until then every route answers `501 {"error":"print_not_enabled"}`.

Common rules: base `/api/v1/company/print`; the company and the acting user come ONLY from the server session (never from the path, query or body: a `companyId`/`userId` property is refused); responses are `Cache-Control: no-store` with `X-Content-Type-Options: nosniff`; unknown query parameters or body properties, duplicate properties, malformed JSON are `400 {"error":"invalid_request","fields":[{"field":..,"code":..}]}`; permission failures are `403 {"error":"forbidden"}`; request header `X-Hasm-Request` and the cookie rules of the other company endpoints apply (global middleware).
Permissions (registered in no preset; `publish` and `retire` are privileged): `company.printtemplates.design`, `.publish`, `.retire`, `.print`. Reading templates needs any one of the four.

## Templates
| Method and path | Permission | Notes |
|---|---|---|
| `GET /templates?documentType=` | any | `{items:[template]}` |
| `POST /templates` | design | body `{code, documentType, paper:"a4"\|"a5"\|"thermal", nameAr?, nameEn?}` (at least one name); `201` + `Location`; `409 print_template_code_in_use` |
| `GET /templates/{id}` | any | template or `404 print_template_not_found` |
| `GET /templates/{id}/versions/{n}` | any | `{templateId, version, body, bodySha256, createdBy, createdAtUtc}`; `body` is the stored JSON object |
| `POST /templates/{id}/check` | design | body `{body:{...}}`; draft check, NOTHING is stored; `{valid, issues:[{code, where}]}` |
| `POST /templates/{id}/versions` | publish | body `{body:{...}}`; validated against the template's document type dictionary, then stored as the next immutable version; `201` + `Location`; `400 print_template_body_invalid` with `fields[0] = {field:"body", code:<issue code>}` (single stable code, CT-4 L4); `409 print_template_inactive`; versions can never be edited or deleted |
| `POST /templates/{id}/retire` | retire | header `If-Match: "<revision>"` required (`428` without, `412 revision_conflict` when stale); no body; retired = no new version, no new seal; already sealed documents keep reproducing their version |
| `POST /templates/{id}/reactivate` | retire | same rules |

Template: `{id, code, documentType, paper, nameAr, nameEn, isActive, revision, latestVersion}`. `body` travels as a JSON OBJECT inside `{ "body": ... }`; the exact serialized text of that object is what is validated, hashed (SHA-256, lowercase hex) and stored.

## Printing
`POST /documents/{documentType}/{documentId}/print?paper=a4|a5|thermal&language=ar|en&thermalWidthMm=58|80` (permission print; no body).
- Document types registered: `journal_entry` (only POSTED or REVERSED entries) and `cash_voucher` (only APPROVED vouchers with an official number). Drafts: `409 print_document_not_final` (assumption N-326-9, fail closed). Other types: `400 document_type_not_registered`.
- First print: exactly one ACTIVE template of that document type and paper (default `a4`) must exist (`404 print_template_not_found`, `409 print_template_ambiguous`); its latest version is SEALED to the document once. Every later print uses the sealed version (the requested `paper` is then ignored: the sealed template's paper is used), after the stored body hash is re-verified (`409 sealed_body_integrity_failed`); the template may be retired in between.
- Answer `200 application/pdf` as an ATTACHMENT (`Content-Disposition: attachment; filename="journal_entry-<number>.pdf"`), headers `X-Print-Template-Id`, `X-Print-Template-Version`, `X-Print-First: true|false`. The PDF is deterministic: same sealed version and same data = identical bytes.
- Other refusals: `400 print_language_invalid`, `400 print_request_invalid`, `404 print_document_not_found`, `400 print_layout_failed:<code>` (for example `print_too_many_pages`, `print_row_too_tall`, `barcode_too_wide`, `placeholder_value_missing`).

### Intake corrections (Cloud review of LW-M12, binding)
- **Document authorization (H-1):** printing loads the document THROUGH THE USER'S OWN VIEW PERMISSION: `company.journal.view` for a journal entry (branch coverage as the journal read path) and `company.cashvouchers.view` WITH the voucher's branch scope for a cash voucher, in addition to `company.printtemplates.print`. A user who may not view the document gets `404 print_document_not_found` (no existence leak) and nothing is sealed.
- **Seal only after a successful layout (M-1):** the candidate version is laid out BEFORE it is sealed; a layout refusal (`print_layout_failed:<code>`) leaves no seal, so a corrected template can still be used for that document.
- **Export admission and audit (M-2):** the print route takes an `ExportGate` slot like every report export (`429 export_busy` / `export_rate_limited`, `Retry-After`), and every DELIVERED PDF (first print and reprint) appends audit event 2724 (`DocumentPrinted`); a failed audit refuses delivery (`409 print_audit_failed`).
- **Status in the dictionaries (M-4):** both dictionaries expose `doc.status` (journal: `Posted`/`REVERSED`; voucher: `Approved`/`VOID`/`REVERSED`, localized) so a template can mark a reversed or voided document; the response carries `X-Print-Document-Status`. A template that does not print `doc.status` prints a reversed document like a valid one: template authors should include it.

## Template body format (N-326-1: the vocabulary is the existing closed one)
`{"v":1,"nodes":[ node, ... ]}` with nodes
- `{"t":"text","text":"Invoice {{doc.number}}"}`: text with `{{path}}` placeholders only (no expressions, filters or helpers);
- `{"t":"el","tag":T,"attrs":{...},"nodes":[...]}`: `T` in `div span p h1 h2 h3 strong em br hr table thead tbody tr th td ul ol li`; attributes `class`, `dir` (`ltr|rtl`), `colspan`, `rowspan` (accepted, laid out as 1), `align` (`left|right|center`); class `num` marks a numeric cell/paragraph (left-to-right isolate, aligned to the end);
- `{"t":"each","over":"lines","nodes":[...]}`: repeats its children for each item of a list; inside, `{{item.field}}`.
Limits: body 1 MiB, 5000 nodes, depth 16, at most 2000 repeated items, at most 200 pages, at most 20 000 table rows, 24 table columns. No images, no links, no style, no script, no external fetch. Values are strings formatted by the server (money grouped with at least 2 decimals, never rounded; dates `yyyy-MM-dd`; a real minus sign U+2212); bidi override characters U+202A..U+202E are removed, isolates kept.
Layout: A4 595x842 pt, A5 420x595 pt, thermal roll 58 mm (164 pt) or 80 mm (227 pt) of continuous height (a page ends at 14 400 pt). Tables: header rows (`thead`, or leading all-`th` rows) repeat on each page, a row is never split (a row taller than a page is refused), "Page x of y" footer (none on a one-page thermal roll). Direction defaults to the request `language` (`ar` = right to left) and is overridden by `dir`.

### Barcodes (N-326-8)
A barcode is a `text` node whose ENTIRE text is one placeholder whose dictionary path starts with `barcode_code128.` or `barcode_ean13.`; the value of that path is encoded. Both document types expose `barcode_code128.number` (the official document number). Code 128 accepts printable ASCII, up to 48 characters (`barcode_char_unsupported`, `barcode_too_long`, `barcode_empty`); EAN-13 needs 13 digits with a valid GS1 check digit (`barcode_invalid_length_or_digits`, `barcode_invalid_check_digit`); a symbol that cannot be drawn legibly in the page width is `barcode_too_wide`. QR codes are not offered.

## Dictionaries (placeholders a template may use)
`journal_entry`: scalars `doc.number doc.date doc.description doc.currency doc.total doc.debit_total doc.credit_total barcode_code128.number`; list `lines` with `line_no account description currency debit credit rate base_debit base_credit` (`account` is the account id: account code and name are not yet available to the printer).
`cash_voucher`: scalars `doc.number doc.kind doc.date doc.currency doc.account doc.party doc.reference doc.note doc.total barcode_code128.number`; list `lines` with `line_no account description amount`.
