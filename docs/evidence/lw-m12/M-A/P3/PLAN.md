# M-A P3 PLAN: document print service and endpoints

Files: `PrintTemplates/Documents/{PrintDocumentModel,PrintDocumentDictionaries,DocumentPrintService}.cs`; `Hasm.Api/Company/{PrintSetup,PrintTemplateEndpoints,PrintEndpoints}.cs`; tests `PrintDocumentServiceTests.cs` (unit, fakes), `DocumentPrintServiceTests.cs` and `PrintEndpointTests.cs` (PostgreSQL); contract `docs/api-contracts/print-templates.md`; requests CATALOG/WIRING/PG-REGISTRY/ERRORCODES.
Design: first print seals through `PrintTemplateLifecycle.SealAsync`, reprint gate through `RenderSealedAsync` (hash re-check), PDF through `PrintPdfRenderer`; concurrent seal race resolved by reading the winner's seal; only final documents; dictionaries for `journal_entry` and `cash_voucher`; endpoints behind `IPrintAccess` (501 until the four permissions are registered).
Done criteria: unit tests green, DocumentPrintServiceTests and PrintEndpointTests green via local-pg-test.sh, contract written.
