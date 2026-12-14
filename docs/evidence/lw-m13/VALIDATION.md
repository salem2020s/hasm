# LW-M13 final local validation (2026-12-14)

> RECONCILED by Cloud (review record aeeab58f, M-1) to the final state: final local head 6f11d606, code commit 826b7794; Infra 5327 passed, Api 443 passed, non-PG 204 passed, PG 29/29 LOCAL EVIDENCE only (uncommitted gate overlay; not a Cloud validation), foundation guards 24/24. Statements below marked SUPERSEDED describe an earlier state; git history is the truth for later edits.

Validated HEAD: 826b7794fc50ed1d9f120aef231a9c2e052e1fb8

LOCAL EVIDENCE only (not a Cloud validation). The working tree at validation time equals that commit plus the uncommitted, never-staged overlay `scripts/test-pg/local-pg-gate.js`.

## Defect found and fixed (root cause)
On the first run (HEAD `8e58ea7d`, before the fix) step 2 had 2 failures: `PurchaseFoundationUnitTests.Production_is_inert_...` and `SalesFoundationUnitTests.Production_composes_no_sales_service_...`. The guards require each allow-listed endpoint file to declare exactly ONE type (the static endpoint class) with exactly the two pinned extension methods, and forbid every type name declared in it from appearing in any other Api file. `PurchaseDocumentEndpoints.cs` / `SalesDocumentEndpoints.cs` also declared `StrictJson`, `Failure`, `BodyLimit` and a `*DocumentSetup` class (so a name like `Failure` appeared in nearly every file).
Fix (commit `826b7794`, production Api files only, no behaviour change): `StrictJson` (with `BodyLimit` as a public nested class) moved into `CommercialReconciliationEndpoints.cs`; `AddHasmPurchaseDocuments` / `AddHasmSalesDocuments` merged into the endpoint classes (same names, same signatures); the private `BodyLimit` replaced by `StrictJson.BodyLimit`. The two foundation guard tests were NOT edited. Wiring note for Cloud: the extension methods are now declared in `PurchaseDocumentEndpoints` / `SalesDocumentEndpoints` (call syntax `services.AddHasm...()` unchanged).

## Steps (all run after the fix, on the validated tree)
| # | Command | Result |
|---|---|---|
| 1 | `dotnet build src/backend/Hasm.slnx -c Release --no-restore` | 0 Error(s), 374 warnings (pre-existing analyzer warnings) |
| 2 | `dotnet test tests/unit/Hasm.Infrastructure.Tests --no-restore -c Release` | total 5327, passed 5327, failed 0, skipped 0 |
| 3 | `dotnet test tests/integration/Hasm.Api.Tests --no-restore -c Release` | total 443, passed 443, failed 0, skipped 0 |
| 4 | `dotnet test tests/integration/Hasm.Database.IntegrationTests --no-restore -c Release` | total 3403, passed 204, failed 0, skipped 3199 (PostgreSQL facts skip by design, covered by step 5) |
| 5 | ten Lw13 classes via `bash scripts/test-pg/local-pg-test.sh --class <C> --expect <C>=<N>` | see below, gate PASS for each |
| 6 | `dotnet test tests/unit/Hasm.Infrastructure.Tests --no-restore -c Release --no-build --filter FullyQualifiedName~FoundationUnitTests` | total 24, passed 24, failed 0, skipped 0 (includes the two guards) |

Step 5 (expected == executed == passed, 0 failed, 0 skipped, `LOCAL PG GATE: PASS`):
ClearingBalanceEndpointTests 6, CommercialReconciliationEndpointTests 4, Lw13RouteHardeningTests 1, MigrationTemplateEndpointTests 4, PurchaseAccountingEndpointTests 4, PurchaseAccountingIsolationTests 1, PurchaseDocumentEndpointTests 4, PurchaseDocumentIsolationTests 2, SalesDocumentEndpointTests 2, SalesDocumentIsolationTests 1. Total 29 of 29 passed.

## Not run / caveats
- Step 1 was run on the tree after the fix; the build was not repeated after the final `git commit` (no file changed by the commit).
- The PostgreSQL classes of earlier validation rounds beyond these ten were not rerun.
- Each class was run in its own `local-pg-test.sh` invocation (a single combined invocation was refused by the command allow-list).
