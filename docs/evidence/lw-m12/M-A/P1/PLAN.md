# M-A P1 PLAN: page layout and PDF engine

Goal: lay the validated template node tree out on A4, A5 and thermal pages and write a deterministic PDF. New files only, under `PrintTemplates/Layout/`.

Tasks
1. `PrintLayoutModel.cs`: paper geometry, options (language/direction, thermal width, limits), drawing-op model (text, line, rect, bars), `PrintLayoutResult`.
2. `PrintTextMetrics.cs`: shaping, measure, draw and wrap over `BidiRuns`, `PdfFonts`, SkiaSharp.HarfBuzz (calls only).
3. `PrintLayoutEngine.cs`: re-validates the body (`PrintTemplateValidator`), expands `each` and `{{path}}` with the existing sanitising rules (control characters and U+202A..U+202E stripped, missing value is an error), builds blocks (paragraph, rule, table, list, barcode), paginates: repeating table header, rows never split, page numbers (footer, two pass), thermal continuous page, page and node limits.
4. `PrintPdfRenderer.cs`: draws the laid-out pages through Skia PDF with fixed metadata (deterministic), no image, no external fetch.
5. Tests (`Print*.cs` in the unit project): geometry, pagination, header repeat, no orphan row, determinism (byte-identical), RTL/LTR, limits, thermal narrow wrap.

Barcode carrying (N-326-8): the validator refuses any placeholder that is not a dictionary path, so a barcode travels as a dictionary scalar whose path starts with `barcode_code128.` or `barcode_ean13.`; a text node that is exactly that one placeholder is drawn as bars (P2).

Done criteria: build 0 errors; unit tests green; same input gives identical bytes; hostile limits refused with named codes.
Risks: Skia PDF embeds a creation date/ID (fixed through metadata, verified by test); visual quality NOT VERIFIED.
