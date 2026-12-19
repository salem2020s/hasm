# LW-BATCH1 VALIDATION

## Refreshed base a7bcfa4e, head a11807342 (2026-12-15)

| command | result (seen in this session) |
|---|---|
| `dotnet build src/backend/Hasm.slnx --no-restore -c Release -v q` | exit 0 (warnings only; output file too large to count) |
| `dotnet test tests/unit/Hasm.Infrastructure.Tests --no-restore --no-build -c Release -v m` | Passed 6113, Failed 0, Skipped 0 |
| `dotnet test tests/integration/Hasm.Api.Tests --no-restore -c Release -v m` | Passed 455, Failed 0, Skipped 0 |
| `bash scripts/test-pg/local-pg-test.sh --class MigrationReferenceDataReaderTests --expect MigrationReferenceDataReaderTests=3` | 3/3 passed, 0 skipped |
| frontend targeted vitest (Lw16 + contentLanguageGuard + messagesUnique) | 4 files, 39 tests passed |
| `npm --prefix src/frontend run typecheck` | clean |
| Not run: whole frontend suite on this base (known shared failures errorCodes.test.ts / messages.test.ts, see lw-m19/ERRORCODES-REQUEST.md and lw-m16/CLOUD-REQUESTS.md C-7), frontend build, Playwright, `scripts/linux/tests/test-linux-package.sh` (bash refused). | |

Whole frontend suite (`npm --prefix src/frontend test`, head ad72eb714 + bank report slice): web 2975 passed, 4 failed in 3 files; api-client 118/118; ui 445/445. The 4 failures: `messages.test.ts` (the lwb1.* keys await Cloud's merge into messages.ts, CLOUD-REQUESTS C-7), `errorCodes.test.ts` x2 (service codes await registration, lw-m19/ERRORCODES-REQUEST.md, plus pre-existing reopen/seal codes not mine), `numberPolicy.test.ts` property test timed out at 5000 ms (timing under load, not touched by Local). Frontend build and Playwright not run.

Final backend run on the refreshed base after the M21/M23/M25 additions (before the two PG seam test files): unit 6135 passed, 0 failed, 0 skipped; Api 458 passed, 0 failed, 0 skipped. PG wrapper (executed == expected, 0 skipped, local subset gate): NumberingRegisterEndpointTests 2, DailyTransactionEndpointTests 6, TrackingReportEndpointTests 5, AllocationWriteSeamTests 1, ChequeWriteSeamTests 1, MigrationReferenceDataReaderTests 3. The whole unit and Api projects were not re-run after the two PG seam test files were added (they live in the PG project).

Earlier sections below are historical (old base).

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
