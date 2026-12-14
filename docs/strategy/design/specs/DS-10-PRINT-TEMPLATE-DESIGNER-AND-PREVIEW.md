# DS-10 Print template designer, template library and shared print preview

Label: CONTRACT-DERIVED (`print-templates.md`, `print-sources-commercial.md`, `print-sources-operations.md`), NEEDS FIDELITY REVIEW. Task: T-UI-003 (2 designer units + shared preview). Permissions `company.printtemplates.{design,publish,retire,print}` (publish and retire privileged). Sealed-version rule: a document keeps reproducing the template version sealed at its first print.

## 1. Library screen
`DataTable` of `GET /templates?documentType=`: code, document type, paper (a4, a5, thermal), names, active/retired, latest version. Actions: New (code `S`, type `Combobox`, paper `Combobox`, names AR `L`/EN `L`, at least one name), Open, Retire/Reactivate (needs `If-Match`; 412 message).

## 2. Designer screen
Template body is a closed JSON vocabulary (text with `{{path}}`, whitelisted elements `div span p h1-h3 strong em br hr table thead tbody tr th td ul ol li`, `each over lines`, barcodes), so the designer is a STRUCTURED editor, not free HTML: Tabs **Layout** (outline tree of nodes + node inspector: tag, class, `dir`, align, colspan), **Content** (text with placeholder picker from the document-type dictionary; `item.field` inside `each`), **Check** (calls `POST .../check`: issues list `code` + `where`, nothing stored), **Versions** (immutable list: number, created by/at, sha256; View). Sticky bar: Check, Publish new version (privileged; server validates; `print_template_body_invalid` shows field path), Cancel. A wysiwyg canvas is NOT specified (no approved design); a read-only paged preview (section 3) is the visual feedback.

## 3. Shared print preview (also used from document screens)
Right panel or dialog: document id/type, paper, language (ar/en), Print button. Result is a PDF attachment: preview = embedded viewer when the platform adapter allows, otherwise download (adapter: filesystem/print differs Web vs Tauri; business behaviour identical). Shows headers `X-Print-Template-Id/Version`, `X-Print-First` as "Sealed version n (first print)" text. Refusals mapped: `print_document_not_final` (draft), `print_template_not_found`, `print_template_ambiguous`, `print_layout_failed:<code>` (list in contract), `print_language_invalid`, `429 export_busy|export_rate_limited` with retry-after, reversed/voided document marker from `X-Print-Document-Status`.

## 4. Acceptance
Print never available for drafts; reprint reuses the sealed version (display only); RTL templates (`dir="rtl"`) render in preview as the PDF does (preview = server PDF, never a client re-render); both locales; keyboard-complete designer; no client template evaluation.
