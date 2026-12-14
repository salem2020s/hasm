# PG REGISTRY REQUEST

IMPORTANT: NONE of these classes was EXECUTED by Local (NEEDS N-1: the local PG gate does not discover classes under `Lw13/`). The counts are SOURCE-derived (`PostgresFact` occurrences per class). Cloud must run each class and confirm executed == expected before registering.

| Class | File (under `tests/integration/Hasm.Database.IntegrationTests/Lw13/`) | Expected |
|---|---|---|
| CommercialReconciliationEndpointTests | CommercialReconciliationEndpointTests.cs | 4 |
| MigrationTemplateEndpointTests | MigrationTemplateEndpointTests.cs | 4 |
| ClearingBalanceEndpointTests | ClearingBalanceEndpointTests.cs | 6 |
| PurchaseDocumentEndpointTests | PurchaseDocumentEndpointTests.cs | 4 |
| PurchaseDocumentIsolationTests | PurchaseDocumentEndpointTests.cs | 2 |
| PurchaseAccountingEndpointTests | PurchaseAccountingEndpointTests.cs | 4 |
| PurchaseAccountingIsolationTests | PurchaseAccountingEndpointTests.cs | 1 |
| SalesDocumentEndpointTests | SalesDocumentEndpointTests.cs | 2 |
| SalesDocumentIsolationTests | SalesDocumentEndpointTests.cs | 1 |
| Lw13RouteHardeningTests | Lw13RouteHardeningTests.cs | 1 |

Total 29 facts. The gate needs the classes in top-level `*.cs` files (or a recursive `discoverSource()`), and the namespace is `Hasm.Database.IntegrationTests`.

Plain (no database) classes executed by Local with `dotnet test --no-build --filter FullyQualifiedName~<Class>` (all passed when run): CommercialReconciliationBodyTests 3, Lw13RoutesNoDatabaseTests 2, MigrationTemplateEndpointBodyTests 23, MigrationTemplateRoutesNoDatabaseTests 9, ClearingBalanceBodyTests 3, ClearingBalanceRoutesNoDatabaseTests 1, PurchaseDocumentBodyTests 31, PurchaseDocumentRoutesNoDatabaseTests 1, PurchaseAccountingBodyTests 18, PurchaseAccountingRoutesNoDatabaseTests 1, SalesDocumentBodyTests 11, SalesDocumentRoutesNoDatabaseTests 1, Lw13RouteHardeningNoDatabaseTests 2. Unit project `Lw13/`: MigrationTemplateDownloadTests 14, ClearingBalanceTests 8.
