# M-D DONE (with NEEDS N-1)

Delivered vs planned: P1 reads/header, P2 prices, P3 tests (plain executed, PG authored), P4 contract. Stop condition not triggered (no route creates/approves a document or computes a price on client input).
Open for Cloud: wiring (`AddHasmPurchaseDocuments()`, `MapPurchaseDocumentEndpoints()`); matrix rows; PG counts 4 + 2; confirm 412 vs 409 for stale; note M-E and M-F reuse `StrictJson` from this file (integrate M-D first or move `StrictJson`).
