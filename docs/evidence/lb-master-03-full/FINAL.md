# FINAL - lb-master-03-full

Base pin 9b9a8a9ba (source base b83fc1f6c). Code commits: 386a838a3 (P-B-1), 133123a32 (P-B-2), bde622043 (P-B-4), f5cff16cb (P-B-3), 9e7b9ebda (P-B-6). This record is committed after them; the exact head is the commit that contains this file (`git rev-parse HEAD`).

## Result per phase
| phase | status | what was tested (actual) |
|---|---|---|
| P-B-1 | DELIVERED-VALIDATED | ExtraReportDefinitionsTests 10 passed |
| P-B-2 | DELIVERED-VALIDATED | ReportDiscoveryServiceTests 9 passed; ReportDiscoveryPgTests 1/1 via `bash scripts/test-pg/local-pg-test.sh --class ReportDiscoveryPgTests --expect ReportDiscoveryPgTests=1` (restricted system runtime role, ledger family equals LedgerReportManagementService.DefinitionsAsync for 5 callers, company isolation) |
| P-B-3 | DELIVERED-VALIDATED | PrintPreviewServiceTests 16 passed (every page of the produced PDFs carries the mark, EN/AR, A4/A5/thermal 80+58, deterministic, hostile input refused with codes) |
| P-B-4 | DELIVERED-VALIDATED | ChequePrintSourceTests 12 passed; ChequePrintSourcePgTests 1/1 via the wrapper (per-company runtime role, exact decimal, one null answer for every refusal) |
| P-B-6 | BLOCKED-PARTIAL (N-1) | OperationalAlertEvaluatorTests 13 + OperationalAlertSnapshotsTests 6 passed; the licence adapter over LicenceStatusProjection is NOT delivered (pinned scans) |

Full regression: `dotnet test tests/unit/Hasm.Infrastructure.Tests --no-restore --no-build` -> 5974 passed, 0 failed, 0 skipped (after all slices). An earlier run with a licence adapter failed 2 existing scans (recorded in PROGRESS.md; resolved by removing the adapter, not by bypassing).

NOT RUN: API tests, Hasm.Api tests, E2E, UI, npm (out of scope / not applicable: no route, DI or UI was touched); the 10 historical open-items export tests (absent from the base); visual pixel inspection of the preview PDF; cost-centre grants in the discovery PG equivalence.

## Locally tested components vs production wiring
Everything above is inert code and tests. NOTHING is registered, routed, injected, activated or persisted: no catalog family, no endpoint, no DI, no print-source registration, no new permission/audit code, no migration, no existing file edited (17 new paths + evidence only).

## Cloud requests (not local blockers, not done here)
1. Catalog family registration: B-1 lists (`ReceivablesReportDefinitions.All`, `StockReportDefinitions.All`, `ChequeAndAggregationReportDefinitions.All`) are NOT in `ReportDefinitionCatalog.Families`. Only the stock entry satisfies the catalog lint. Cheque register and receivables ageing have no export permission code (lint `export_permission_unknown`); aggregation has no view and no export code (`view_permission_unknown`, `export_permission_unknown`; export 501 until DP-01). A permission-code decision (view/export for aggregation, export for cheque and receivables) is needed before registering them. Statements (501 until a source is registered) and open items (no route) are intentionally not listable.
2. Discovery route and DI for `ReportDiscoveryService` (constructor over `AccessService`).
3. Cheque print source registration (`ChequePrintSource`, type string "cheque", not in the shared type lists), finality decision (IsFinal is false), print contract update.
4. Two PG expected-count registry entries: `ReportDiscoveryPgTests=1`, `ChequePrintSourcePgTests=1` (the wrapper accepted them with explicit `--expect`; "no per-class registry check" was printed).
5. Print preview: contract update / endpoint decision for `PrintPreviewService` (service only).
6. N-1: licence adapter placement / scan allow-list decision (see NEEDS.md).
7. Aggregation company id label unchanged; no name lookup invented.

## Unresolved dependencies
Only N-1 (Cloud). Everything else admitted is done.
