# DATA-PROGRESS (Agent B, claude/cloud-night-data)

Full Hasm.Infrastructure.Tests at the last build: Passed 6762, Failed 0, Skipped 0. Mutation checks run: tracked-item guard, counter-bypass guard, cutover-refusal (each made its tests fail, then reverted).

| Slice | State | Files | Tests (executed) | NOT VERIFIED / blocker |
|---|---|---|---|---|
| DATA-01 | PARTIAL | Reporting/ReportDefinitionCatalog.cs | ReportCatalogAndAggregationTests (4: id collision, structure, pinned ids, detector) | movement/daily consumers already delivered and wired (LW-M14); no new consumer found; export-code enforcement for tracking/allocation is a shared permission decision |
| DATA-02 | PARTIAL | same catalog (tracking, numbering ids pinned); flow already wired | same | no PG run |
| DATA-03 | PARTIAL | catalog pins ids; no new finance report (Agent A) | same | none found beyond the catalog |
| DATA-04 | DONE (document only) | Reporting/AggregationReportDocuments.cs | 3 tests (rows, total=sum, partial notice, CSV, empty) | endpoint export wiring + export permission code do not exist (shared, owner decision) |
| DATA-05 | DONE (code) | PrintTemplates/Documents/PrintDocumentDictionaries.cs (ServicePrintDocumentSource labels) | PrintLabelsRealSourceTests (3) | wiring in Hasm.Api PrintSetup.cs (shared); cash account of a voucher still an id |
| DATA-06 | NOT STARTED | - | - | existing 40+6 unit tests and sources reviewed, no defect found; no new work |
| DATA-07 | NOT STARTED | - | - | not reached |
| DATA-08 | DONE (source reconciliation) | tests ReportData/Lw14ReconciliationScanTests.cs | 5 tests: 9 Add + 8 Map once, order, 14 GET routes, 53 facts/18 classes in source, backend.yml registry equal | the 53 PG facts were NOT executed (lead: cloud-validate) |
| DATA-09 | DONE (code) | DataMigration/Reader/MigrationCalendarSource.cs, MigrationAnalysisRunner.cs, Providers/CompanyMigrationContextReader.cs | MigrationCalendarAndRunnerTests (8) | composition in Program.cs (shared); 0049 permission unauthorized; PG facts: DATA-16 |
| DATA-10 | PARTIAL | DataMigration/Apply/MigrationStageService.cs | MigrationStageServiceTests (9) | SQL store (0083) not authorized/installed; fakes only |
| DATA-11 | DONE (pure) | Apply/OpeningPlan.cs | OpeningPlanTests (open items) | apply/posting gated |
| DATA-12 | DONE (pure) | Apply/OpeningPlan.cs | OpeningPlanTests (stock) | valuation/costing interaction PENDING-EVIDENCE: undecided method refused |
| DATA-13 | PARTIAL | Apply/ReferenceHistoryImport.cs | ReferenceHistoryImportTests (6) | store SQL (M7) not authorized; no file template defined |
| DATA-14 | PARTIAL | Apply/EvidenceRetention.cs | MigrationEvidenceAndApplyTests (evidence 8) | adapter to AttachmentService and subject-kind registration are shared; 0084 not authorized |
| DATA-15 | PARTIAL | Apply/ApplyOrchestration.cs | MigrationEvidenceAndApplyTests (apply 6) | counter gate has no production implementation (D-569/LIC-003): refused |
| DATA-16 | DONE (authored, PG NOT RUN) | tests/integration/.../DataMigration/CompanyMigrationCalendarReaderFacts.cs (7 PostgresFact) | request docs/strategy/mig/final/company/PG-REGISTRY-REQUEST-DATA16-CALENDAR-READER.md | lead runs cloud-validate; builds, 0 errors |

| DATA-06/07 | VERIFIED (tests) | PrintData/PrintContractsTests.cs (21 tests) | source/dictionary parity (4 sources, scalars and line fields), template coverage and prefixes, AR/EN script, A4/A5/thermal geometry, 58/80 mm layout of all thermal templates, Check/Preview contract (design permission, escaping, missing value, unknown type); mutation (drop doc.note) caught | 4 commercial types (quotation, sales_order, delivery_note, goods_receipt) print the raw type: no approved Arabic term in the glossary; pinned, OPEN glossary question |
