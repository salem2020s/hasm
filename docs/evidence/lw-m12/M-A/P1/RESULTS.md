# M-A P1 RESULTS

Delivered: `PrintTemplates/Layout/{PrintLayoutModel,PrintTextMetrics,PrintLayoutEngine,PrintPdfRenderer}.cs`; tests `PrintLayoutEngineTests.cs` (14).

Commands and results (seen):
- `dotnet build --no-restore src/backend/Hasm.Infrastructure -v q`: Build succeeded, 0 errors.
- `dotnet test --no-restore --no-build tests/unit/Hasm.Infrastructure.Tests --filter FullyQualifiedName~PrintLayoutEngineTests`: Passed 14, Failed 0, Skipped 0.

Defects found by the tests and fixed in this phase: my own test helper joined JSON siblings without commas; a test used a culture-sensitive substring check on bidi controls (now ordinal).
Rules tested: A4/A5/thermal geometry, thermal 58/80 mm continuous roll, header repeat and page numbers, rows never leave the page nor repeat, byte-identical PDF (fixed metadata) and different data gives different bytes, AR/EN both directions, thermal wrap and long-word cut, bidi controls stripped and formula-like text plain, named refusal codes, page limit, row taller than a page.
NOT VERIFIED: visual quality (no human review); rowspan is parsed by the validator but laid out as 1 row; nested blocks inside a table cell are flattened to lines.
