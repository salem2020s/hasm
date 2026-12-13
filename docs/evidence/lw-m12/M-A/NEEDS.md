# M-A NEEDS (assumptions and blockers)

| ID | Phase/task | Item | What was done instead | How Cloud can unblock |
|---|---|---|---|---|
| N-326-1 (D-048 assumption) | P1 | node vocabulary unchanged (`text`, `el`, `each`, `{{path}}`) | layout engine consumes the closed vocabulary; body format documented in the contract | confirm or extend the vocabulary in a later slice |
| N-326-3 (assumption) | P3 | values are strings formatted BEFORE rendering | `DocumentPrintService` formats with `PdfReportRenderer.FormatMoney/FormatValue` (invariant digits, real minus U+2212) | confirm locale-aware numerals policy (Arabic-Indic digits are NOT used) |
| N-326-7 (assumption) | P1 | bidi controls U+202A..U+202E stripped, isolates kept | same sanitising rule as `PrintTemplateRenderer` inside the layout layer | confirm |
| N-326-8 | P2 | barcode node needs the vocabulary | barcode = a text node that is exactly one placeholder whose dictionary path starts with `barcode_code128.` or `barcode_ean13.`; value is the data to encode; the vocabulary file is untouched | decide whether a first-class `barcode` node is wanted |
| QR | P2 | QR encoder | NOT built: Reed-Solomon tables and mask selection cannot be verified here against published vectors with confidence; Code 128 and EAN-13 only | provide vectors or a reviewed QR slice |
| rowspan | P1 | rowspan attribute | accepted by the validator, laid out as 1 row | later slice |
| Cloud-owned files | P3 | permissions, wiring, registry | `CATALOG-REQUEST.md`, `WIRING-REQUEST.md`, `PG-REGISTRY-REQUEST.md`, `ERRORCODES-REQUEST.md` | Cloud applies |
