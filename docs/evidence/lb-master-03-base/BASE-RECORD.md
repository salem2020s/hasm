# LB-MASTER-03 launch base record (2026-12-16)

Branch `claude/lb-master-03-base` (not a PR, not a launch ref). Parent base: `origin/main` e1da1797 (e1da178973991a8bea7467e3de24829a9cf6ba94). Author: Cloud subagent (Sonnet 5.5). Only file copies; no merge, no cherry-pick, no migration, no schema tool, no .github, no protected patch.

## 1. Exact SHAs
* Code tip (last prerequisite or code commit, the pin candidate for ChatGPT): `b83fc1f6c8d79fff322954a01633900af378f6b1`, tree `0edfeed8fc05e8e7e33cbca85869305cba7a9ca1`. Diff against main: 3 source files and 1 test file added, nothing else.
* This record is the single commit on top of it (the tip of the branch); a file cannot contain its own commit id, so the branch tip is read with `git rev-parse origin/claude/lb-master-03-base` and equals the code tip plus this one docs-only commit (tree differs only by this file).

## 2. Prerequisite files (all byte-identical; verified `git hash-object` equals the source blob)
Source commit for all: `c605ffea216a8e9a4ff816b9e72f38f2a21bcb1d` (origin/claude/cloud-night-data-3; the same blobs are on origin/feature/batch-1-2-cloud 17232b504).

| Group | Path | Blob | Introduced by | Review evidence |
|---|---|---|---|---|
| A | src/backend/Hasm.Infrastructure/Reporting/AggregationReportDocuments.cs | 2736a4e447e4e68465f146b5b5202d06515cdbd1 | 867a86135, last changed 7ddac3f6f | reviewed: `cloud-night-fin2-data-review-2026-12-16` ("all src files read" of the 38-file DATA diff; request changes, findings M-1/M-2 do not concern this file); `cloud-night-data3-m2-delta-review-2026-12-16` (approve, c605ffea2) names "the AggregationReportDocuments title ... at the head (unchanged by the delta)". |
| B | src/backend/Hasm.Infrastructure/Reporting/ReportDefinitionCatalog.cs | 8a054431213e41d26c9d2c9047b68d4224221bde | 867a86135 (907ef997d) | WEAK: only the generic fin2 sentence "all src files read" (38-file DATA diff); no record names the file; no finding raised. Blob identical from 867a86135 to head. |
| B | tests/unit/Hasm.Infrastructure.Tests/ReportData/ReportCatalogAndAggregationTests.cs | 2b753501a40f744838763499343a958e414d7808 | 867a86135 (907ef997d, 7ddac3f6f) | "tests read for the touched areas" (fin2); not named. 6 tests pass here. |
| C | src/backend/Hasm.Infrastructure/Receivables/Reports/OpenItemsReportDocuments.cs | 7d8d720baef56ff288f580d7a6a4bace3cd3f43c | eb928238e (LW-M17), fixed 05192cb54 | reviewed: `local-lw-batch1-intake-review` read it in full (approve, M-1 asOf found); `local-v2-intake-opus-2026-12-15` states the M-1 fix closed ("Current at" header); `local-v3-delivery-d4813953c-review-2026-12-15` ran its 10 tests (136/136 pass). |

Note: ChatGPT's wording "OpenItemsReportDocuments.cs absent on main" is confirmed; its path is Receivables/Reports/ (not Reporting/). Dependencies of A, B, C on main: all present (the seven definition families, AggregationView, ReportRangeText, ReportNotice, OpenItem, OpenItemRules, ReceivablesReadService). No further transitive missing file.

Deliberately NOT included: OpenItemsExportService.cs (blob fb6f6cbec016, reviewed in the intake record; not needed by B-1..B-6; an attempt to include only OpenItemsReportDocumentsTests failed to compile without it, so that test was dropped: commit "drop OpenItemsReportDocumentsTests.cs"). If ChatGPT wants the 10 tests, add OpenItemsExportService.cs (33 lines, deps on main) and Lw17/OpenItemsReportDocumentsTests.cs (blob 31110b8f2b91c127f399d2c4efb437df9773fd8f) as one more group.

## 3. Symbols checked on main (present, no copy needed)
ReportDefinition and ReportModel types (ReportModel.cs), ReceivablesReportDocuments (ids receivables-ageing, payables-ageing, receivables-statement, payables-statement), ChequeReportDocuments (cheque-register), Inventory/StockValuationReport.cs and StockMovementDocument.cs, AggregationReport.cs, OperationalReportDefinitions and the six other family lists, IExtendedPrintSource and IPrintLabelResolver (Sources/PrintSourceContracts.cs), PrintDataDictionary (declared in PrintTemplates/PrintTemplateRendering.cs, not a separate file), IPrintDataDictionaryProvider and PrintTemplatePermissions (PrintTemplateLifecycle.cs, Design = company.printtemplates.design), PrintPdfRenderer.Render, PrintLayoutOptions/PrintLayoutResult/PrintLayoutEngine (Layout/), AlertChannel, AlertEvent, AlertSeverity (Alerts/AlertChannel.cs), ReplicaStatusReport (static class), LicenceStatusProjection (static class), UpdateLivePreflightReader, ChequeReadService, ChequeView, ChequeState.
Corrections to the preparation text: `ChequeReadService.GetAsync(userId, companyId, id, ct)` returns `ConfigResult<ChequeDetail>` (not ChequeView); `ChequeRegisterService.GetAsync(companyId, chequeId)` returns ChequeView and has no user check, so the user-scoped read service is the one to use. ChequeState = Portfolio, Deposited, UnderCollection, Collected, Returned, Cancelled, Endorsed (no draft): finality stays fail-closed until the business decision.

## 4. Build and tests (real)
* `flock heavy-build.lock nice -n 19 dotnet build tests/unit/Hasm.Infrastructure.Tests -m:1 -nodeReuse:false -p:UseSharedCompilation=false -v q --nologo` (builds src/backend/Hasm.Infrastructure as a dependency): 0 errors, 238 warnings (pre-existing CA1416 etc.). First attempt with the OpenItems test: 3 errors (missing OpenItemsExportService), fixed by dropping that test.
* `dotnet test tests/unit/Hasm.Infrastructure.Tests --no-build` with filter ReportCatalogAndAggregation | ReceivablesReportDocuments | ChequeReport | StockValuation | StockMovement | Cheque | Print | Alert | OperationalReport | ReplicaStatus | LicenceStatus: Passed 517, Failed 0, Skipped 0, Total 517 (ReportCatalogAndAggregationTests 6, ReceivablesReportDocumentsTests 8, ChequeReportDocumentsTests 4, StockValuationReportTests 5, StockMovementExportPermissionTests 4, OperationalReportDocumentsTests 5, PrintTemplateRenderingTests 126, PrintHostileInputTests 23, PrintDocumentServiceTests 15, PrintLayoutEngineTests 14, PrintRenderedPagesTests 6, PrintSourcesUnitTests 6, AlertChannelTests 16, AlertDispatchWorkerTests 12, SmtpAlertSenderTests 56, ChequeReceivablesReadUnitTests 12, ChequeStateMachineTests 8, others). No pre-existing failure observed in this filter.
* Hasm.Api.Tests, the whole unit suite, frontend, PostgreSQL: NOT RUN (no PostgreSQL tests on the Cloud VM by rule).

## 5. Final proposed slice list (new files only; each path verified ABSENT on this base, on origin/main, on origin/feature/batch-1-2-cloud, on claude/m2-cloud-fixes, phase-3.13-owner, phase-3.8D-owner, phase-4.1-owner, pg-fixes-1, and on every local/*, launch/*, claude/*, codex, feature/* remote ref checked)
Sixteen paths excluding the evidence folder (the admission template's own 21-entry scope minus QA-03, DOC x4, LNX-02 and the three B-3/B-4 items kept, plus the two B-6 adapter paths):
* B-1: Reporting/ReceivablesReportDefinitions.cs, Reporting/StockReportDefinitions.cs, Reporting/ChequeAndAggregationReportDefinitions.cs, tests/unit/.../ReportData/ExtraReportDefinitionsTests.cs (4; aggregation definition: view code only, export 501 until DP-01).
* B-2: Reporting/ReportDiscoveryService.cs, tests/unit/.../ReportData/ReportDiscoveryServiceTests.cs, tests/integration/Hasm.Database.IntegrationTests/Reporting/ReportDiscoveryPgTests.cs (3; the PG fact is run only through local-pg-test.sh by Local, or Cloud wrapper).
* B-3 (service only, synthetic, non-sealing; no endpoint class, no real-document mode): PrintTemplates/Preview/PrintSampleData.cs, PrintTemplates/Preview/PrintPreviewService.cs, tests/unit/.../PrintPreviewServiceTests.cs (3).
* B-4 (read-only source; IsFinal fail-closed until a business decision): PrintTemplates/CommercialSources/ChequePrintSource.cs, tests/unit/.../ChequePrintSourceTests.cs, tests/integration/.../ChequePrintSourcePgTests.cs (3).
* B-6 evaluator plus adapters: Alerts/OperationalAlertEvaluator.cs, Alerts/OperationalAlertSnapshots.cs, tests/unit/.../OperationalAlertEvaluatorTests.cs, tests/unit/.../OperationalAlertSnapshotsTests.cs (4; the last two are my additions for the adapters, absent everywhere).
All paths are under src/backend/Hasm.Infrastructure/ or tests/ as in the admission template; no overlap between slices. Total new product and test paths: 17; with docs/evidence/lb-master-03-full/** as the 18th entry.
Excluded: QA-03, LNX-02, DOC-01/02, B-5, UI, E2E (see 8), every previously delivered item.
Existing-file edits: none by Local. Cloud WIRING-REQUESTs: add the new family to ReportDefinitionCatalog.Families; DI and route for ReportDiscoveryService; print source registration (PrintSetup.cs) for the cheque source; PostgreSQL registry lines for the two PG classes; docs/api-contracts/print-templates.md.

Permission codes (reuse only; none invented): company.cheques.view (ChequesView, B-4, enforced by ChequeReadService), company.receivables.view (ReceivablesView; receivables/open-items families), company.stockbalance.view / company.stockbalance.export (stock families, existing), company.ledgerreports.* (ledger family, equivalence oracle), company.printtemplates.design (PrintTemplatePermissions.Design, B-3). Cheque-register and aggregation view/export codes must be read from their handlers; if an export code is missing, list a view-only family (aggregation export is 501, no export code exists). B-6 uses no permission.

## 6. Reservations that apply
* COORDINATION rows (l) for 3.8E (Reporting/*, "RELEASED 2026-12-13") and LW-M6 (Reporting/* new files, "DELIVERED and integrated") are Local's own and released: no conflict.
* NC-S1..S3 reserves Inbox/ (not touched). LW-BATCH1 reserves deploy/linux, scripts/linux, docs/runbooks/linux (not touched). claude/m2-cloud-fixes edits Reporting/Designer/*, Purchasing, Sales, Recurring, CompanyDatabase (not touched; it does not contain any of the 18 paths). phase-3.13/3.8D/4.1-owner and pg-fixes-1 contain none of the 18 paths.
* Do not mention LogRedactor in the evaluator (pinned source-scan test); do not edit the catalog or ReportDefinitions.All.

## 7. Blockers and decisions for the lead
* Catalog review is weak (generic sentence only); the lead may accept it or have a one-line confirmation recorded.
* B-4 finality: business decision pending; ship fail-closed.
* The prerequisites are WIP-labelled commits on a non-PR branch; the lead can squash nothing (no history rewrite), so ChatGPT pins the code tip above.

## 8. E2E-1/2 and NOT VERIFIED
* E2E-1/2 NOT included: this subagent did not verify the Local runner (Chromium, PostgreSQL 5433, real backend); the reconciliation also marks it NOT VERIFIED. Not added to the slice list.
* NOT VERIFIED: Hasm.Api.Tests and the full unit suite on this base; any PostgreSQL fact; hosted CI (no PR); the reservations beyond COORDINATION text on origin/feature/batch-1-2-cloud and the five named branches.
