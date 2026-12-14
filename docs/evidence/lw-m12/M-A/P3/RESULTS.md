# M-A P3 RESULTS

Delivered as planned (see PLAN.md). Results seen:
- `dotnet test ... --filter FullyQualifiedName~PrintDocumentServiceTests`: Passed 9, Failed 0.
- `local-pg-test.sh --class DocumentPrintServiceTests --expect DocumentPrintServiceTests=9`: executed 9, passed 9 (after one test correction, see PG-RUNS.md).
- `local-pg-test.sh --class PrintEndpointTests --expect PrintEndpointTests=7`: first run executed 7, passed 5, failed 2; second run executed 7, passed 7, failed 0, skipped 0.
Defects found by the real runs in MY production code and fixed: (1) `PrintGate.ReadObject` read a property name from a disposed `JsonDocument` when refusing an unknown or duplicate property (500 instead of 400); (2) "no request body" was decided by `Content-Length`, which is absent on chunked requests: replaced by a 1-byte body probe (`PrintGate.HasBody`).
NOT VERIFIED: `SessionPrintAccess` over real sessions (needs the wiring); printed output on cash vouchers over PostgreSQL (only the pure data builder and the unit fakes cover `cash_voucher`; approving a voucher is inert behind D-214); visual quality.
