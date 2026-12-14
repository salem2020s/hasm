# M-A P2 RESULTS

Delivered: `Barcode/Code128.cs`, `Barcode/Ean13.cs`, layout hook (`BarBlock`, `PrintBarOp`), `BarcodeTests.cs` (32 test cases).
Result seen: `dotnet test --no-restore --no-build tests/unit/Hasm.Infrastructure.Tests --filter FullyQualifiedName~BarcodeTests`: Passed 32, Failed 0, Skipped 0. (PrintLayoutEngineTests re-run in the milestone regression.)
Defects found and fixed (all in my test code): decoder treated subset-C value 99 as a switch; a hand-typed L code for digit 2 was wrong in the expected EAN string (the table was right).
NOT VERIFIED: scanning of printed output with a real scanner; module width minimum 0.6 pt is a heuristic; QR not built.
