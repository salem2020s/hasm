# M-A RESULTS (LW-M8: 3.26 print engine API)

Delivered vs planned: P1 layout and PDF engine (A4/A5/thermal, RTL/LTR, deterministic), P2 Code 128 and EAN-13 (QR not done, see NEEDS), P3 document print service (journal_entry, cash_voucher), sealed reprint, template and print endpoints, contract, P4 hostile-input and historic reproduction suite. All planned, inert and fail-closed (501 print_not_enabled until Cloud registers permissions and wiring).

Commits: 40484673 (P1), 0c1ff168 (P2), ddb269d1 and 8dd58a0c (P3), P4 commit follows.

Milestone regression (all seen):
- `dotnet test tests/unit/Hasm.Infrastructure.Tests`: 5310 passed, 0 failed, 0 skipped.
- `dotnet test tests/integration/Hasm.Api.Tests`: 441 passed, 0 failed.
- node `tools/loadtest/tests` (smoke.test.js, soak.test.js; the directory form is not accepted by node here): 38 passed.
- PG `DocumentPrintServiceTests`: executed 9, passed 9, skipped 0 (after P4 fixes).
- PG `PrintEndpointTests`: executed 7, passed 7, skipped 0.

Defects found and fixed in own files: ReadObject read a disposed JsonDocument; chunked bodies mis-detected as empty; quadratic wrap on huge words (MaxValueChars 20000); test-side issues listed in the phase RESULTS.

NOT VERIFIED: visual quality of PDFs (PNGs in `P4/png/`, not human-reviewed); QR barcode not implemented; behaviour once Cloud wires Program.cs and registers permissions (SessionPrintAccess path is not exercised end to end).
