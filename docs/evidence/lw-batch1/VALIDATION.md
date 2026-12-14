# LW-BATCH1 VALIDATION

## LW-M15 (documentation and conformance tests; no PostgreSQL class, no UI: steps 4 and 5 not applicable)

Base SHA: c0f0b6facb042c3aa3a07bd2d130217794754334
Date: 2026-12-14 (clock command not available to the console; date taken from the session)

| step | command | result |
|---|---|---|
| 1 | `dotnet build src/backend/Hasm.slnx --no-restore -c Release -v q` | Build succeeded, 0 warnings, 0 errors (reported by the incremental re-run) |
| 2 | `dotnet test tests/unit/Hasm.Infrastructure.Tests --no-restore --no-build -c Release` | total 5933, passed 5933, failed 0, skipped 0 |
| 3 | `dotnet test tests/integration/Hasm.Api.Tests --no-restore --no-build -c Release` | total 449, passed 449, failed 0, skipped 0 |
| 4 | PostgreSQL | not applicable (documentation-only milestone) |
| 5 | frontend | not applicable |

Lw15 filtered runs: Hasm.Api.Tests `FullyQualifiedName~ReferenceConformance` 5 passed; Hasm.Infrastructure.Tests `FullyQualifiedName~Reference` 183 passed.

Validated HEAD: 494f99b2d9f819d9c7b737507f42b61b4044dd09

## LW-M17 (M-A..M-D; inert code, no PostgreSQL class authored: step 4 not applicable; no UI)

Date: 2026-12-14 (session date). Base SHA c0f0b6facb042c3aa3a07bd2d130217794754334.

| step | command | result |
|---|---|---|
| 1 | `dotnet build src/backend/Hasm.slnx --no-restore -c Release -v q` | Build succeeded (summary of the incremental re-run: 0 warnings, 0 errors; the first run printed only warnings in files outside this milestone) |
| 2 | `dotnet test tests/unit/Hasm.Infrastructure.Tests --no-restore --no-build -c Release` | total 5942, passed 5942, failed 0, skipped 0 (9 new: Lw17 OpenItemsReportDocumentsTests 5, NegativeStockObligationAlertSourceTests 4) |
| 3 | `dotnet test tests/integration/Hasm.Api.Tests --no-restore -c Release` | total 449, passed 449, failed 0, skipped 0 |
| 4 | PostgreSQL | not applicable: no class authored or touched (OpenItemsExportService has no PG test yet, listed as a gap) |

Gap: the SQL path of `OpenItemsExportService` (branch scope) is not covered by a PostgreSQL class.

Validated HEAD: 4140c0cbfbe675006eafb47a9ba1355d6559e0e2

## LW-M18 (M-A enumeration, M-C drills; tests and docs only, no production code changed, no PostgreSQL class, no UI)

| step | command | result |
|---|---|---|
| 1 | solution build | unchanged production sources since the LW-M17 build; the unit test project rebuilt with 0 warnings, 0 errors |
| 2 | `dotnet test tests/unit/Hasm.Infrastructure.Tests --no-restore --no-build -c Release` | total 5952, passed 5952, failed 0, skipped 0 (10 new: Lw18 KeyRotationDrillTests 3, PurgeEnablementTests 7) |
| 3 | Hasm.Api.Tests | not re-run: no file of that project or of Hasm.Api changed since the LW-M17 run (449 passed) |
| 4 | PostgreSQL | not applicable |

Validated HEAD: be6129b26 (full hash in git log; M-B and part of M-A remain open, see STATE.md)

## LW-M19

| step | command | result |
|---|---|---|
| 1 | incremental builds of Infrastructure, Api, unit and PG test projects | succeeded, 0 errors (pre-existing warnings only) |
| 2 | unit `Hasm.Infrastructure.Tests` full | total 5970, passed 5970, failed 0, skipped 0 (new Lw19: MigrationAnalysisRunnerTests 4, ClosingRateConfirmationTests 8, StockReservationTests 6) |
| 3 | `Hasm.Api.Tests` full | total 449, passed 449, failed 0, skipped 0 |
| 4 | PostgreSQL via `scripts/test-pg/local-pg-test.sh`: ControlConfigurationReaderTests 3/3, MigrationReferenceDataReaderTests 2/2 | gate PASS, 0 skipped, 0 failed (classes not yet in registry: see PG-REGISTRY-REQUEST.md) |
| 5 | M-B/M-C PG | not applicable: no schema (MIGRATION-REQUEST-1/2) |
