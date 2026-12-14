# LW-M13 validation after the corrective commits (local, 2026-12-14)

Commits on top of ce3508d9: fix-1 c932b56a, fix-2 4c2fa69c, fix-3 ed5ac88b, fix-4 84cc0c28 (HEAD at the time of the runs; the evidence files are committed afterwards).

| Suite | Command | Expected | Executed | Passed | Failed | Skipped |
|---|---|---|---|---|---|---|
| Hasm.Infrastructure.Tests (all) | `dotnet test tests/unit/Hasm.Infrastructure.Tests --no-restore -c Release` | 5325 | 5325 | 5323 | 2 | 0 |
| Hasm.Api.Tests (all) | `dotnet test tests/integration/Hasm.Api.Tests --no-restore -c Release` | 443 | 443 | 443 | 0 | 0 |
| Hasm.Database.IntegrationTests (non-PG, PG cases skipped by design without a database) | `dotnet test tests/integration/Hasm.Database.IntegrationTests --no-restore -c Release` | 204 runnable | 204 | 204 | 0 | 3199 (PG facts, run through the gate below) |
| LW-M13 PostgreSQL classes (10) | `bash scripts/test-pg/local-pg-test.sh --class <the ten classes>` | 29 | 29 | 29 | 0 | 0 |

The 2 failed unit tests are exactly `SalesFoundationUnitTests.Production_composes_no_sales_service_and_no_endpoint_names_the_sales_namespace` and `PurchaseFoundationUnitTests.Production_is_inert_...`: Cloud-owned activation guards that the new endpoint files trip by design; NOT edited, requested in CLOUD-REQUESTS.md item 1.

PostgreSQL classes and counts: CommercialReconciliationEndpointTests 4, MigrationTemplateEndpointTests 4, ClearingBalanceEndpointTests 6, PurchaseDocumentEndpointTests 4, PurchaseDocumentIsolationTests 2, PurchaseAccountingEndpointTests 4, PurchaseAccountingIsolationTests 1, SalesDocumentEndpointTests 2, SalesDocumentIsolationTests 1, Lw13RouteHardeningTests 1 (all expected == executed == passed). The gate is LOCAL EVIDENCE (the "SUBSET PASSED" line is the harness's own note that this is not the registry check).

Not run: a separate Release build of the whole backend solution (the test projects above build Hasm.Api and Hasm.Infrastructure in Release; no error).
