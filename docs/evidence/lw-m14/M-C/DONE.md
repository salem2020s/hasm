# M-C DONE: print sources I (stock document, stocktake, cash transfer)

## Statuses
- IMPLEMENTED: yes (code and tests, counts below).
- WIRED: not wired (Cloud calls `AddHasmPrintSources()` after `AddHasmPrintApi()`).
- OPERATIONAL: no (not claimed by Local).

## Delivered
- `PrintTemplates/Sources/PrintSourceContracts.cs`: `ExtendedPrintDocumentTypes`, `IExtendedPrintSource`, `IPrintLabelResolver`, `PrintEntityKind`, `NullPrintLabelResolver`, `CompositePrintDocumentSource`, `CompositePrintDataDictionaryProvider`.
- `PrintTemplates/Sources/OperationsPrintSources.cs`: `StockDocumentPrintSource`, `StocktakePrintSource`, `CashTransferPrintSource` (all take an `IPrintLabelResolver`, default Null).
- `Hasm.Api/Company/PrintSourcesSetup.cs`: `AddHasmPrintSources()` (decorator, idempotent) and public `Decorate<T>`.
- Contract `docs/api-contracts/print-sources-operations.md`.

## Tests (executed, seen)
- Unit `PrintSourcesUnitTests`: 6/6 passed (composite routing, duplicates refused, dictionary provider, dictionary shape, null resolver, status/kind texts).
- PostgreSQL `PrintSourcesEndpointTests`: 6/6 executed, passed, 0 failed, 0 skipped (`local-pg-test.sh --expect PrintSourcesEndpointTests=6`): approved stock document prints `%PDF`; approved stocktake prints; draft/submitted refused `409 print_document_not_final` with nothing sealed; 403 without print permission; wrong warehouse / no view = same 404 as missing; sealed reprint keeps version 1; cash transfer unknown id 404; journal/voucher still delegated (404 for unknown); unregistered type 400; placeholder outside the new dictionary refused; setup idempotent (3 extended sources after two calls).

## Notes / decisions (D-048)
- Cash transfers are never approved while posting is closed (D-214): printing them is covered only by the not-found and the final-only logic (unit-tested statuses); no PostgreSQL test can create an approved transfer.
- The stock document view holds no cost, so no cost is printed (the brief said "cost as the view holds it").
- Item and unit print as the codes the view carries; warehouse, branch and account go through the label resolver (ids by default).
- The two decorator unit tests could not live in the unit project (it does not reference Hasm.Api); the decorator is covered by the PostgreSQL class.

## ACTIVATION BOUNDARY
Permission used now: `company.printtemplates.print` (company) plus each family's own view permission and scope. This is a TEMPORARY fail-closed boundary, not a permanent authorization.
Proposed for Cloud/owner review: optionally a print code per family (e.g. `company.stockdocs.print`, `company.stocktake.print`, `company.cashtransfers.print`; warehouse/warehouse/branch scope; not privileged) if the owner wants separate control. Routes: no route added; the existing print route is already mapped only when Cloud wires `MapHasmPrintApi`; the new types are inert until `AddHasmPrintSources()` is called.

## NOT VERIFIED
Visual quality of the PDFs; behaviour with the real session-based `SessionPrintAccess` (fake access in tests, as the merged print tests do); the earlier-milestone regression run (done at M-J).
