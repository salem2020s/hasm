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


## Continuation 2 (claude/cloud-night-data, merged with the integration head 0990ef4f2 first; no conflicts)

| Slice | State | What changed |
|---|---|---|
| DATA-05 | WIRED | `Hasm.Api/Company/PrintSetup.cs` now passes the host's `IPrintLabelResolver` (the permission-aware one, registered by AddHasmCommercialPrintSource) into `ServicePrintDocumentSource`: journal accounts and the voucher party print code and name where the caller may read them, the id otherwise. Test: Hasm.Api.Tests PrintLabelWiringTests 1 passed. OPEN glossary question recorded ONCE: no approved Arabic term exists for the print type labels quotation, sales_order, delivery_note, goods_receipt: they keep the English/raw type text (pinned by PrintContractsTests); no Arabic accounting term was invented. |
| DATA-09 | COMPOSED, route NOT mapped | `Hasm.Api/Company/MigrationAnalysisSetup.cs` + one line in Program.cs: MigrationAnalysisRunner(enabled: false, calendar: CompanyMigrationCalendarReader) over ControlConfigurationReader, MigrationReferenceDataReader, CompanyMigrationContextReader (TryAdd: a test host wins). The analysis route stays unmapped (WIRING-REQUEST W-1: after the exact-hash authorization of system 0049; permission company.migration.analyze is in no preset). Tests: MigrationAnalysisCompositionTests 2 passed (runner answers migration_analysis_not_enabled with no database access; no analysis route in the endpoint table). |
| DATA-04 | EXPORT FAIL-CLOSED | `GET /api/v1/aggregation/trial-balance?format|columns|lang` answers 501 `aggregation_export_not_enabled` before any company is read (no export permission code exists; PermissionCatalog is protected). Request written ONCE: docs/evidence/cloud-night-1/PERMISSION-REQUEST-DATA04-AGGREGATION-EXPORT.md (code + audit-company decision). PG fact written, compiles, NOT RUN: AggregationExportGateTests (1 fact). |
| DATA-01/02/03 | VERIFIED, one consumer test added | movement, daily, tracking (balance/expiry/trace), numbering register and flow consumers are mapped in Program.cs (LW-M14, 14 GET routes pinned by Lw14ReconciliationScanTests). New FinanceReportConsumerTests (3 passed): finance report ids pinned and never colliding with the catalogue; open-items document totals per currency, never across currencies; fail closed on a broken item. No further missing consumer found in the issue text. |
| DATA-06/07 | VERIFIED | PrintContractsTests (21) unchanged and green in the full run below. |
| DATA-10/13/14 | BLOCKED, recorded once | candidate schema text EXISTS (docs/strategy/mig/final/tail1/generated/0083_company_migration_stage.sql.candidate and 0084_company_migration_evidence.sql.candidate) but 0083/0084 are NOT authorized (owner exact-hash authorization TAIL-1, protected MigrationGuard advisory-lock patch) and not installed: a SQL store written against them could not be executed (PostgreSQL is lead-only) nor merged; no adapter written. Dependency: owner authorization of TAIL-1. |
| DATA-15 | REFUSED (D-569) | unchanged |
| DATA-16 | CONFIRMED | CompanyMigrationCalendarReaderFacts (7 PostgresFact) compile (Hasm.Database.IntegrationTests 0 errors); request docs/strategy/mig/final/company/PG-REGISTRY-REQUEST-DATA16-CALENDAR-READER.md (not edited, backend.yml not edited). New unexecuted fact class: AggregationExportGateTests 1 (needs a registry line request too). |

### Mutation checks of the previously unchecked guards (12 mutants, source restored after each, `git status` clean afterwards)
Caught first time (8): OpeningPlan unit-not-base; Stage prepare permission; Stage stale revision (CAS); ReferenceHistory cutover boundary; ReferenceHistory repeat-vs-conflict hash; Evidence not-encrypted; Evidence store-hash mismatch; Evidence original-missing.
SURVIVED the existing tests (4), now handled: (1) OpeningPlan `analysis_not_passed` (redundant with the hash check): new fact, mutant now caught; (2) OpeningPlan duplicate source ref inside one kind: new fact, caught; (3) MigrationStageService company check when the store forgets the scope: new fact, caught; (4) OpeningPlan `analysis_files_mismatch` template-equality: EQUIVALENT mutant (the template kind check runs first and a file hash maps to exactly one template), left as is. New tests: DataMigration/MigrationGuardMutationTests (3).

Full runs on this branch head (after the merge of the integration head and every change above): Hasm.Infrastructure.Tests Passed 7665, Failed 0, Skipped 0; Hasm.Api.Tests Passed 477, Failed 0, Skipped 0. PostgreSQL facts NOT run (lead): CompanyMigrationCalendarReaderFacts 7, AggregationExportGateTests 1 (new class: registry line request needed), plus the 53 LW-M14 facts of DATA-08.

### Review fixes (data-3: M-1, L-1..L-3)
- M-1: `ITrialCounterGate` now has `ReleaseAsync` and a documented contract (ReserveAsync idempotent per stage; called only after the plan-hash check and the stage-machine decision, inside the apply unit; released when the unit does not commit). A refused or failed apply never consumes Trial transactions; a resume does not double count; `countedTransactions` is the number of counted transactions (one entry per transaction). Inert seam only (no implementation, no DI, no route).
- L-1: the plan-to-stage binding is pinned by a fact with a correctly rehashed plan of another analysis (mutation D4 now fails).
- L-2: Arabic title of the aggregation document is now "تجميع ميزان المراجعة (عملة أساسية واحدة)" (aggregation is not consolidation, D-217).
- L-3: DATA-04 501 gate pinned without a database (AggregationExportGateUnitTests; mutation D1 now fails).
- M-2 (delta review): `ITrialCounterGate.ReserveAsync` now returns a `CounterReservation` with a per-call hold token and `ReleaseAsync` takes that token; the stage's counted transactions are given back only when no hold remains, so a racing apply that lost the stage compare-and-set cannot release the winner's reservation (test: two racing applies, exactly 3 counted). L-4: the orchestrator summary now states that non-opening counted transactions come from the caller-supplied extraKinds today (follow-up: derive them from the plan/analysis).
