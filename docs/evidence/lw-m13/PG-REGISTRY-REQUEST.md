# PG REGISTRY REQUEST

> RECONCILED by Cloud (review record aeeab58f, M-1) to the final state: final local head 6f11d606, code commit 826b7794; Infra 5327 passed, Api 443 passed, non-PG 204 passed, PG 29/29 LOCAL EVIDENCE only (uncommitted gate overlay; not a Cloud validation), foundation guards 24/24. Statements below marked SUPERSEDED describe an earlier state; git history is the truth for later edits.

STATUS: APPLIED by the Cloud commit `protected(registry):` of PR 815 (10 classes, +29, total 3426). Local later executed all 29 (29 of 29 passed, LOCAL EVIDENCE only); the Cloud validation via `cloud-validate.sh` is still to be run.

SUPERSEDED (see VALIDATION.md: executed 29/29 later). At the time of writing NONE of these classes was EXECUTED by Local (NEEDS N-1: the local PG gate does not discover classes under `Lw13/`). The counts are SOURCE-derived (`PostgresFact` occurrences per class). Cloud must run each class and confirm executed == expected before registering.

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
