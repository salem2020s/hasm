# M-A P2 PLAN: barcode

Files: `PrintTemplates/Barcode/Code128.cs` (+ `BarcodeSymbol`, `BarcodeResult`), `Ean13.cs`; layout hook in `PrintLayoutEngine.cs` (own file); tests `BarcodeTests.cs`.
Code 128: pattern table, subsets B and C with switching, mod-103 checksum, printable ASCII only, max 48 chars, quiet zone 10. EAN-13: L/G/R tables, parity table, check digit through `InventoryValidation.CheckDigitValid`, quiet zones 11/7.
Tests: table integrity, published vector (PJJ123C start A checksum 54), independent decoder round-trip incl. 500 random strings, refusals with named codes, max length, EAN-13 pattern for 5901234123457, layout quiet zones, too-wide refusal.
QR: not built (NEEDS). Barcode carried by value-placeholder convention (N-326-8).
