# M-A P4 PLAN: historic reproduction and hostile-input suite

Tests (unit, no PostgreSQL): `PrintHostileInputTests.cs` (script/link/resource tags, url and event attributes, path and expression placeholders, recursion and depth, Unicode controls, formula-like cells, huge tables, 10k-page documents via the page limit, huge values, Arabic shaping smoke through bitmap ink, historic reproduction for all papers and both directions, printed figures equal formatted source decimals for random exact decimals), `PrintRenderedPagesTests.cs` (renders AR/EN sample pages to PNG for human review).
The historic-reproduction rule over real PostgreSQL is already covered by `DocumentPrintServiceTests` (P3).
Done criteria: all green; any defect found in the engine is fixed in my own files.
