# LW-M14 VALIDATION (LOCAL EVIDENCE; date 2026-12-14)

Base SHA (branch start): 5cfffc8e9b26583a62456dde45eb87a9ff1ce502 (merge of PR 813). `git fetch` is denied in this environment (NEEDS N-0): origin/main and origin/local/LW-M13 overlap were NOT re-checked.

Validated HEAD: 419c6d73c510dd659599d1a684b3bae0a4375e97

PUSH-PENDING: no console `push` command was used; the owner delivers with `git push origin HEAD:refs/heads/local/LW-M14` (procedure `docs/LOCAL-WORKER-DIRECT-PUSH.md`). Only evidence files change after the validated HEAD.

| Step | Command | Result (as seen) |
|---|---|---|
| 1 | `dotnet build src/backend/Hasm.slnx --no-restore -c Release -v m` | Build succeeded, 0 Warning(s), 0 Error(s) on the last (incremental) run; the first full run printed pre-existing warnings in files outside this package (CS9107 in Cash, CS8604 in SystemSchema); a per-file warning count for my files was NOT separately extracted (NOT VERIFIED) |
| 2 | `dotnet test tests/unit/Hasm.Infrastructure.Tests --no-restore --no-build -c Release` | Passed 5492, Failed 0, Skipped 0, Total 5492 |
| 3 | `dotnet test tests/integration/Hasm.Api.Tests --no-restore --no-build -c Release` | Passed 444, Failed 0, Skipped 0, Total 444 |
| 4 | `dotnet test tests/integration/Hasm.Database.IntegrationTests --no-restore --no-build -c Release` (no cluster) | Passed 100, Failed 0, Skipped 3268, Total 3368. The only skip producers in the project are `PostgresFactAttribute` and `PostgresRoleSupport` (grep of `Skip =`); none of my files uses another skip mechanism |
| 5 | `bash scripts/test-pg/local-pg-test.sh` with all 18 classes and `--expect` each | total 53, executed 53, passed 53, failed 0, skipped 0; verdict PASS (strict gate; "SUBSET PASSED" label is the harness's note for multi-class runs) |
| 6 | frontend | frontend untouched |

PG classes (expected == executed == passed): DocumentMovementEndpointTests 7, DocumentMovementIsolationTests 2, DailyTransactionEndpointTests 6, DailyTransactionIsolationTests 2, PrintSourcesEndpointTests 6, CommercialPrintSourceTests 5, StandardTemplateEndpointTests 2, ReconciliationReportEndpointTests 3, ReconciliationReportIsolationTests 1, AllocationReadEndpointTests 5, AllocationReadIsolationTests 1, TrackingReportEndpointTests 5, TrackingReportIsolationTests 1, NumberingRegisterEndpointTests 2, NumberingRegisterIsolationTests 1, DocumentFlowEndpointTests 2, DocumentFlowIsolationTests 1, Lw14RouteHardeningTests 1.

Unit classes of this package (all inside step 2): DocumentMovementUnitTests 8, DailyTransactionUnitTests 4, PrintSourcesUnitTests 6, StandardPrintTemplatesTests 40, BankReconciliationReportUnitTests 3, AllocationReadUnitTests 3, TrackingReportUnitTests 2, NumberingRegisterUnitTests 3, DocumentFlowUnitTests 4.

Not run: any comparison with a clean `origin/main` (no failure occurred, so none was needed).
