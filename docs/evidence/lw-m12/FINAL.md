# LW-M12 FINAL

Base `origin/main` 152851e2; branch `local/LW-M12`. Commits are per phase (`local(LW-M12/<M-X>/<phase>)`), none spans two milestones.

| Milestone | Status | New tests | Evidence |
|---|---|---|---|
| M-A print engine API (LW-M8) | DONE (NEEDS: N-326-1/3/7/8 assumptions, QR not built, PNGs not human-reviewed) | 203 unit (`~Print`) + PG DocumentPrintServiceTests 9, PrintEndpointTests 7 | `M-A/` |
| M-B reconciliation (no close) and recurring API (LW-M9) | DONE (NEEDS: close, N-320-2..5, V-37, 0074, N-321-1 untouched; MIGRATION-REQUEST-1) | 9 unit + PG 9, 6, 4, 3 | `M-B/` |
| M-C stage-3 load harness (LW-M10) | DONE (NEEDS: no hardware run, thresholds proposals, O1-O4/C3/W3/W5, CI-REQUEST) | 49 node | `M-C/` |
| M-D installer executors, bundle data source, alert worker (LW-M11) | DONE (NEEDS: Windows adapters, Admin/host wiring) | 58 unit + PG 5 | `M-D/` |

Final comprehensive validation (all seen, after the last commit's code): `Hasm.Infrastructure.Tests` 5377 passed / 0 failed / 0 skipped; `Hasm.Api.Tests` 441 passed; node tests (perf, smoke, soak, stage3 x6) 96 passed; PostgreSQL via `local-pg-test.sh`, each class executed == expected, skipped 0, failed 0: DocumentPrintServiceTests 9, PrintEndpointTests 7, BankReconciliationEndpointTests 9, RecurringEndpointTests 6, ReconciliationIsolationTests 4, RecurringIsolationTests 3, SupportBundleDataSourceDatabaseTests 5.
Cloud-owned files were not edited; requests are in each milestone folder (CATALOG, PG-REGISTRY, WIRING, ERRORCODES notes, CI-REQUEST, MIGRATION-REQUEST).
NOT VERIFIED (package level): visual quality of PDFs, every performance statement, everything Windows-specific, the hand-written Admin patch, real SMTP/host behaviour, runtime-role least-privilege tests for the bundle reader.
