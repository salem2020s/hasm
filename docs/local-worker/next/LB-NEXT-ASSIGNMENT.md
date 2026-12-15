# LB-MASTER-01 - production application completion (Claude Local, after LB-NEXT Batch 2)

Status: ADMITTED FOR LAUNCH (lead reservation confirmed 2026-12-15, section 6). This is the first executable group of the owner-reserved LB-MASTER queue (issue #823). It is 46 concrete implementation/test slices, not new requirements or a replacement for Batch 2. Cloud-OPS-1 (issue #824) is transferred to Cloud and excluded.

## 1. Launch identity and unchanged mechanism

- Same existing task name `lb-next`, branch `local/lb-next`, Start-HasmLBNext.ps1, owner bridge, immutable admission, existing evidence layout and unlimited continuation. Do not change any tool, runtime, scheduler, test framework, protected file, or delivery policy.
- Preparation reference is Batch 2 launch a92a0b5c3782eb1bee59f2f4f1e455c271ad3129, containing Batch 1 delivery 64384f986e2cc33f653100b4a49f19b66c8d1e27. This preparation branch is NEVER a launch pin.
- At the ordinary next handoff the lead verifies actual reviewed Batch 2 delivery and current integration head, preserves previous evidence with the existing archive procedure, checks exact paths/reservations and assignment hash, and stamps the final admission at the fixed next/ paths. Do not launch before that. No concurrent worker or competing branch.
- B2 components are dependencies, not writable targets in this group. Read actual delivered code; never duplicate a missing/unreviewed B2 helper. Missing or rejected deliverables become a blocker for the dependent task, not a reason to stop the other phases.
- The master queue beyond these six module prefixes remains #823, using the existing LW-BATCH1 milestone specifications and supported admissions if applicable. This runtime cannot accept UI, other backend modules, installer or Tauri files; do not pretend that a prompt grants those permissions. No new runtime or widened guard.

## 2. Execution rules

Implement actual application-level workflows and durable stores, not another layer of disconnected calculators. Reuse existing code and ports; if a task is already implemented, prove it with exact source and tests instead of adding a duplicate. Each code path needs a real consumer in the admitted service/test composition, or a specific Cloud call-site request when the consumer is protected or outside scope. New components remain unregistered and unmapped. No production posting, activation, schema changes, generated dictionary edits, privilege/catalogue/preset changes or protected files.

The lead owns every migration and approval. SQL application stores may use only the authorized installed development schema, not copied candidate SQL or invented physical names. The exact development base must contain the relevant migration and dictionaries and be approved for development; otherwise mark only that DB-dependent task PENDING-CLOUD and do other eligible work. Do not apply a candidate or use a validation tree as a product base without the existing authorization. SQL store integration must use current company resolution, runtime role, transaction ownership, audit and isolation patterns. No unapproved tax rule, FXQ-6 code, residual treatment, credit-limit policy, automatic approval/posting, expiry-on-return rule or posting gate. The approved register and phase contracts override any proposed implementation detail here. Keep ambiguous behavior fail-closed and write one NEEDS row.

Begin with dependency-ready application work: REC-03/04/06, RPT-03..07, RES-05/07, FX-03/04 read-only eligible parts, PUR-03..07 and SAL-01..07, taking only those with actual reviewed prerequisites. Then prioritize installed store paths and real PostgreSQL invariants as they become eligible. The stated database dependencies are real; do not count a fake test as PostgreSQL. Do not stop a phase's other work merely because one store is blocked. No artificial task-count target; record partial eligibility honestly.

## 3. Implementation tasks and exact scope

The machine admission is the authoritative path list. File names for new files below are reserved implementation locations, not claims that classes already exist. Existing-file edits are limited to the exact edit_existing entries. All tasks may read existing code. Never add a file outside the manifest; request missing paths once.

### P-REC - Recurring documents: persistent templates and application workflows (7 slices)

**M-REC-01** - Implement SqlRecurringTemplateStore against installed, authorized 0079 and the existing IRecurringTemplateStore contract; full create/get/list and revision-fenced replacement.
- Source/dependency: 0079 installed and authorized; N1-T3.
- Acceptance: Store is scoped to the resolved company; exact schema dictionary; insert, read, revision conflict, frozen columns and isolation proven.
- Allowed files: `src/backend/Hasm.Infrastructure/Recurring/Template/SqlRecurringTemplateStore.cs`, `tests/unit/Hasm.Infrastructure.Tests/Recurring/MasterRecurringStoreContractTests.cs`, `tests/integration/Hasm.Database.IntegrationTests/Recurring/MasterRecurringTemplateSqlTests.cs`.

**M-REC-02** - Complete the same store's transaction-bound template lock, skip ledger and never-delete semantics, using the existing database transaction and runtime-role contract.
- Source/dependency: 0079 installed and authorized; N1-T3.
- Acceptance: Concurrent skip/claim cannot bypass the lock; duplicate skip stable; failed callback rolls back; no new grant or DDL.
- Allowed files: `src/backend/Hasm.Infrastructure/Recurring/Template/SqlRecurringTemplateStore.cs`, `tests/unit/Hasm.Infrastructure.Tests/Recurring/MasterRecurringStoreContractTests.cs`, `tests/integration/Hasm.Database.IntegrationTests/Recurring/MasterRecurringTemplateSqlTests.cs`.

**M-REC-03** - Connect B2-REC-4 eligibility to the template service and the draft-factory composition through its existing ports. Preserve the existing gate and unknown-type refusal.
- Source/dependency: B2-REC-4 reviewed; SRS 12, D-634, D-663.
- Acceptance: Default draft or approved submit-into-approval only; auto-approval/posting and unsupported payment/transfer types refused; no production registration.
- Allowed files: `src/backend/Hasm.Infrastructure/Recurring/Template/RecurringTemplateService.cs`, `src/backend/Hasm.Infrastructure/Recurring/MasterRecurringDraftWorkflow.cs`, `tests/unit/Hasm.Infrastructure.Tests/Recurring/MasterRecurringDraftWorkflowTests.cs`.

**M-REC-04** - Compose the B2 forecast and run-history projections with IRecurringRunStore and the template service's company-authorized read operations; no duplicate run engine.
- Source/dependency: B2-REC-2/5; SRS 12.
- Acceptance: Read actual history, company/template binding checked before paging, forecast excludes recorded cycles, bounded output and same local-date calculation.
- Allowed files: `src/backend/Hasm.Infrastructure/Recurring/MasterRecurringReadService.cs`, `tests/unit/Hasm.Infrastructure.Tests/Recurring/MasterRecurringReadServiceTests.cs`.

**M-REC-05** - Use the B2 template-change planner in the existing update path, checking the claimed-cycle boundary under the same template lock. Do not persist a cycle-effective field unless an authorized schema provides it.
- Source/dependency: B2-REC-6; SRS 12; 0079 contract.
- Acceptance: Claimed cycles are immutable; concurrent edit/claim cannot silently select a later snapshot; if the existing contract cannot guarantee this, refuse and request the missing persistence rather than simulate it.
- Allowed files: `src/backend/Hasm.Infrastructure/Recurring/Template/RecurringTemplateService.cs`, `src/backend/Hasm.Infrastructure/Recurring/Template/SqlRecurringTemplateStore.cs`, `tests/unit/Hasm.Infrastructure.Tests/Recurring/MasterRecurringEditClaimTests.cs`, `tests/integration/Hasm.Database.IntegrationTests/Recurring/MasterRecurringTemplateSqlTests.cs`.

**M-REC-06** - Compose cycle snapshot and outcome alert models from B2 with the existing scheduler/observer and real draft-request contract, keeping message delivery outside this module.
- Source/dependency: B2-REC-1/3; SRS 12.
- Acceptance: No replay can silently recreate a cycle with changed content; any missing durable snapshot/idempotent draft linkage is a Cloud request and fail-closed. Alerts deduplicate by existing cycle identity and contain no exception secrets.
- Allowed files: `src/backend/Hasm.Infrastructure/Recurring/MasterRecurringDraftWorkflow.cs`, `src/backend/Hasm.Infrastructure/Recurring/Scheduler/RecurringScheduler.cs`, `tests/unit/Hasm.Infrastructure.Tests/Recurring/MasterRecurringDraftWorkflowTests.cs`.

**M-REC-07** - Prove recurring lifecycle with the complete existing template service, run ledger and approved factory test composition (pause/resume/skip/retry/catch-up).
- Source/dependency: SRS 21.7; 0073 installed; B1/B2.
- Acceptance: Test real application calls, not isolated helpers; closed/unknown policy refuses, one cycle/one draft identity; PG only for installed authorized schema.
- Allowed files: `src/backend/Hasm.Infrastructure/Recurring/MasterRecurringDraftWorkflow.cs`, `tests/unit/Hasm.Infrastructure.Tests/Recurring/MasterRecurringLifecycleTests.cs`, `tests/integration/Hasm.Database.IntegrationTests/Recurring/MasterRecurringLifecyclePgTests.cs`.

### P-RPT - Report designer: real store and authorized designer workflows (7 slices)

**M-RPT-01** - Implement SqlReportDesignStore over authorized installed 0077: header, first immutable version, get/list and version history via IReportDesignStore.
- Source/dependency: 0077 installed and authorized; N2-T3.
- Acceptance: Header/version creation atomic; company-scoped reads; body/hash/version exactly match installed schema; no delete.
- Allowed files: `src/backend/Hasm.Infrastructure/Reporting/Designer/SqlReportDesignStore.cs`, `tests/unit/Hasm.Infrastructure.Tests/Reporting/MasterReportStoreContractTests.cs`, `tests/integration/Hasm.Database.IntegrationTests/Reporting/MasterReportDesignerSqlTests.cs`.

**M-RPT-02** - Implement add-version, visibility and disabled transitions in the SQL store with revision fencing and required locks.
- Source/dependency: 0077 installed and authorized; N2-T3.
- Acceptance: No gaps or mutation of old versions; stale concurrent update refused; rollback and actual runtime-role constraints tested.
- Allowed files: `src/backend/Hasm.Infrastructure/Reporting/Designer/SqlReportDesignStore.cs`, `tests/unit/Hasm.Infrastructure.Tests/Reporting/MasterReportStoreContractTests.cs`, `tests/integration/Hasm.Database.IntegrationTests/Reporting/MasterReportDesignerSqlTests.cs`.

**M-RPT-03** - Integrate or prove B2 run authorization semantics at the existing ReportDesignService read/run boundary, without creating a second authorization decision.
- Source/dependency: B2-RPT-4; D-638/D-663.
- Acceptance: Private/disabled/cross-company/base-permission checks before producer invocation, no existence oracle, no unauthorized report rows.
- Allowed files: `src/backend/Hasm.Infrastructure/Reporting/Designer/ReportDesignService.cs`, `tests/unit/Hasm.Infrastructure.Tests/Reporting/MasterReportAuthorizationFlowTests.cs`.

**M-RPT-04** - Implement portable design import/export at the service boundary using B2 package validation and existing SaveAsync/NewVersionAsync authorization; no direct store bypass.
- Source/dependency: B2-RPT-2; SRS 13.3.
- Acceptance: Tampered or unsupported packages refused before writes; imported body never auto-shared or enabled; author/company bound by existing service.
- Allowed files: `src/backend/Hasm.Infrastructure/Reporting/Designer/MasterReportPortableService.cs`, `src/backend/Hasm.Infrastructure/Reporting/Designer/ReportDesignService.cs`, `tests/unit/Hasm.Infrastructure.Tests/Reporting/MasterReportPortableServiceTests.cs`.

**M-RPT-05** - Expose version comparison through the authorized GetAsync path using B2 structural diff; both versions must belong to the same accessible design.
- Source/dependency: B2-RPT-1; SRS 13.3.
- Acceptance: Missing or hidden versions indistinguishable as required; immutable source and deterministic diff.
- Allowed files: `src/backend/Hasm.Infrastructure/Reporting/Designer/MasterReportPortableService.cs`, `tests/unit/Hasm.Infrastructure.Tests/Reporting/MasterReportPortableServiceTests.cs`.

**M-RPT-06** - Connect B2 formula dependency analysis to the existing validator/engine where the approved formula grammar supports it; no grammar expansion or duplicate evaluator.
- Source/dependency: B2-RPT-5; Formula.cs; 3.25.
- Acceptance: Prove cycles/budget refusal through actual save/run calls; do not make unsupported formula references legal; retain money-domain and evaluation limits.
- Allowed files: `src/backend/Hasm.Infrastructure/Reporting/Designer/ReportDesignValidator.cs`, `src/backend/Hasm.Infrastructure/Reporting/Designer/ReportDesignEngine.cs`, `tests/unit/Hasm.Infrastructure.Tests/Reporting/MasterReportFormulaFlowTests.cs`.

**M-RPT-07** - Connect B2 neutral export model to authorized DesignRunOutput and the existing report-document export contract.
- Source/dependency: B2-RPT-3; SRS 13.3.
- Acceptance: Base permission preserved, no rerun with widened filters, exact decimal/money and AR/EN titles, row limit refuses, text-cell injection neutralization on spreadsheet output only; no new renderer.
- Allowed files: `src/backend/Hasm.Infrastructure/Reporting/Designer/ReportDesignService.cs`, `src/backend/Hasm.Infrastructure/Reporting/Designer/MasterReportExportService.cs`, `tests/unit/Hasm.Infrastructure.Tests/Reporting/MasterReportExportFlowTests.cs`.

### P-RES - Reservations: durable store, scoped reads and transactional workflows (7 slices)

**M-RES-01** - Implement SqlReservationStore for existing IReservationStore and IReservationPosition over authorized installed 0078; use established company resolver and audited work pattern.
- Source/dependency: 0078 installed and authorized; N3-T4; D-662.
- Acceptance: Reads and position transaction use one resolved company; existing lock order; no separate connection inside the transaction; no candidate-only constants.
- Allowed files: `src/backend/Hasm.Infrastructure/Inventory/Reservations/SqlReservationStore.cs`, `tests/unit/Hasm.Infrastructure.Tests/Reservations/MasterReservationStoreContractTests.cs`, `tests/integration/Hasm.Database.IntegrationTests/Reservations/MasterReservationSqlStoreTests.cs`.

**M-RES-02** - Implement create and idempotent retry via position lock; bind creator/key/fingerprint and audit to the same transaction.
- Source/dependency: 0078 installed; contract 4.3/5.
- Acceptance: Concurrent requests never exceed on-hand; conflicting fingerprint refused; replay does not add another row or audit event.
- Allowed files: `src/backend/Hasm.Infrastructure/Inventory/Reservations/SqlReservationStore.cs`, `tests/unit/Hasm.Infrastructure.Tests/Reservations/MasterReservationStoreContractTests.cs`, `tests/integration/Hasm.Database.IntegrationTests/Reservations/MasterReservationSqlStoreTests.cs`.

**M-RES-03** - Implement revision-safe release and optional due-expiry handling only if installed runtime grants allow it; use B2 expiry planner without enabling a new background worker.
- Source/dependency: 0078 installed; B2-RES-2; Q-R5/Q-R6.
- Acceptance: Boundary equality expired; final states cannot change; failed mutation/audit rolls back; no extra grants, unauthorized expiry writes or delete.
- Allowed files: `src/backend/Hasm.Infrastructure/Inventory/Reservations/SqlReservationStore.cs`, `src/backend/Hasm.Infrastructure/Inventory/Reservations/ReservationService.cs`, `tests/unit/Hasm.Infrastructure.Tests/Reservations/MasterReservationLifecycleTests.cs`, `tests/integration/Hasm.Database.IntegrationTests/Reservations/MasterReservationSqlStoreTests.cs`.

**M-RES-04** - Apply B2 query specification to actual reservation listing and SQL predicates; filter permitted warehouses before totals and paging.
- Source/dependency: B2-RES-4; 3.8C contract section 7.
- Acceptance: Out-of-scope warehouse indistinguishable from empty result, deterministic order, total reflects scope; same behavior on fake and SQL.
- Allowed files: `src/backend/Hasm.Infrastructure/Inventory/Reservations/ReservationService.cs`, `src/backend/Hasm.Infrastructure/Inventory/Reservations/SqlReservationStore.cs`, `tests/unit/Hasm.Infrastructure.Tests/Reservations/MasterReservationQueryFlowTests.cs`, `tests/integration/Hasm.Database.IntegrationTests/Reservations/MasterReservationSqlStoreTests.cs`.

**M-RES-05** - Consume B2 availability/summary projections in the service read path, preserving physical-on-hand low-stock semantics.
- Source/dependency: B2-RES-1/6; D-300; Q-R6.
- Acceptance: Single transaction instant, exact decimals, inconsistent totals reported not concealed; no posting; no unauthorized warehouse exposure.
- Allowed files: `src/backend/Hasm.Infrastructure/Inventory/Reservations/ReservationService.cs`, `src/backend/Hasm.Infrastructure/Inventory/Reservations/MasterReservationReadModel.cs`, `tests/unit/Hasm.Infrastructure.Tests/Reservations/MasterReservationReadModelTests.cs`.

**M-RES-06** - Complete SqlReservationResolutionStore application contract against installed 0078 and prove D-667 atomic approval/rollback using the existing poster port with a controlled test implementation.
- Source/dependency: 0078 installed; D-665/D-667; R-CAT-1 permissions remain Cloud.
- Acceptance: Frozen selected set, maker-checker, replay/stale refusal, all locks taken in approved order, failure leaves both reservation and test effect unchanged; real accounting poster and activation excluded.
- Allowed files: `src/backend/Hasm.Infrastructure/Inventory/Reservations/SqlReservationResolutionStore.cs`, `src/backend/Hasm.Infrastructure/Inventory/Reservations/ReservationResolutionService.cs`, `tests/unit/Hasm.Infrastructure.Tests/Reservations/MasterResolutionWorkflowTests.cs`, `tests/integration/Hasm.Database.IntegrationTests/Reservations/MasterReservationResolutionSqlTests.cs`.

**M-RES-07** - Integrate B2 audit-detail formatting into the real service/transaction contract only where the existing audit fields permit it; preserve established event numbers and semantics.
- Source/dependency: B2-RES-5; existing events 1134-1137.
- Acceptance: Audit and state atomic; no free secrets; deterministic event payload; test actual service call and request any outside-scope warehouse deactivation wiring from Cloud.
- Allowed files: `src/backend/Hasm.Infrastructure/Inventory/Reservations/ReservationService.cs`, `src/backend/Hasm.Infrastructure/Inventory/Reservations/ReservationResolutionService.cs`, `tests/unit/Hasm.Infrastructure.Tests/Reservations/MasterReservationAuditFlowTests.cs`.

### P-FXS - FX sources: durable rate records and approved read/decision paths (6 slices)

**M-FX-01** - Implement SqlFxRateSourceStore for existing rate-record interfaces and source reads on authorized installed 0081; company-scoped resolver.
- Source/dependency: 0081 installed and authorized; N4-T3.
- Acceptance: Exact installed dictionary, source revision checks, no seed rates, company isolation and evidence references; no DDL.
- Allowed files: `src/backend/Hasm.Infrastructure/Ledger/FxRates/SqlFxRateSourceStore.cs`, `tests/unit/Hasm.Infrastructure.Tests/FxRates/MasterFxStoreContractTests.cs`, `tests/integration/Hasm.Database.IntegrationTests/FxRates/MasterFxRateSourceSqlTests.cs`.

**M-FX-02** - Implement atomic propose/confirm/reject/supersede persistence in the existing store/decision contract, with correct confirmation and link rules.
- Source/dependency: 0081 installed; D-666; Q-FX-2; FXQ-6 remains fail-closed.
- Acceptance: Maker-checker, immutable decisions, one confirmed rate for authorized scope, conflicting concurrent attempts refuse; no unregistered permission code.
- Allowed files: `src/backend/Hasm.Infrastructure/Ledger/FxRates/SqlFxRateSourceStore.cs`, `src/backend/Hasm.Infrastructure/Ledger/FxRates/FxRateDecisionService.cs`, `src/backend/Hasm.Infrastructure/Ledger/FxRates/FxRateSupersede.cs`, `tests/unit/Hasm.Infrastructure.Tests/FxRates/MasterFxDecisionFlowTests.cs`, `tests/integration/Hasm.Database.IntegrationTests/FxRates/MasterFxRateSourceSqlTests.cs`.

**M-FX-03** - Connect B2 closing-rate resolver to the actual company-scoped stored rate read path and existing ClosingRateConfirmation.
- Source/dependency: B2-FXS-4; Phase 3.18 F10/F11.
- Acceptance: Exact effective date, no stale fallback, estimated note and independent confirmation requirements enforced; refused while required code/evidence missing.
- Allowed files: `src/backend/Hasm.Infrastructure/Ledger/FxRates/MasterFxClosingRateReadService.cs`, `src/backend/Hasm.Infrastructure/Ledger/FxRates/ClosingRateConfirmation.cs`, `tests/unit/Hasm.Infrastructure.Tests/FxRates/MasterFxClosingRateReadTests.cs`.

**M-FX-04** - Complete approved classification read/decision service using B2 derivation and installed classification rows where authorized; no implicit classification by account name.
- Source/dependency: B2-FXS-3; F7; OA-21.
- Acceptance: Unclassified input refused, advances follow approved contract, approval remains closed without codes; no new accounting policy or source.
- Allowed files: `src/backend/Hasm.Infrastructure/Ledger/FxRates/MasterFxClassificationService.cs`, `src/backend/Hasm.Infrastructure/Ledger/FxRates/SqlFxRateSourceStore.cs`, `tests/unit/Hasm.Infrastructure.Tests/FxRates/MasterFxClassificationFlowTests.cs`, `tests/integration/Hasm.Database.IntegrationTests/FxRates/MasterFxRateSourceSqlTests.cs`.

**M-FX-05** - Compose settlement preparation from existing FX arithmetic and B2 residual/unsupported-scope checks, as non-posting application output only.
- Source/dependency: B2-FXS-1/5; F5; only if OQ-B2 authorizes the calculator.
- Acceptance: Exact amounts and residual classification; no residual allocation until its treatment is approved; no financial journal calls; unanswered rule blocks this task.
- Allowed files: `src/backend/Hasm.Infrastructure/Ledger/FxRates/MasterFxSettlementPreparation.cs`, `tests/unit/Hasm.Infrastructure.Tests/FxRates/MasterFxSettlementPreparationTests.cs`.

**M-FX-06** - Compose period-end read-only remeasurement preparation through the actual closing-rate resolver and B2 delta/key logic only after the plan is confirmed for implementation.
- Source/dependency: B2-FXS-2; F8/F9; approval of inert calculator required.
- Acceptance: Idempotent delta, no posting or year-end carry-forward, unsupported currency cases refuse; never manufacture source rates.
- Allowed files: `src/backend/Hasm.Infrastructure/Ledger/FxRates/MasterFxRemeasurementPreparation.cs`, `tests/unit/Hasm.Infrastructure.Tests/FxRates/MasterFxRemeasurementPreparationTests.cs`.

### P-PUR - Purchasing: supplier clearing persistence and complete non-posting application flows (7 slices)

**M-PUR-01** - Implement the 0076 supplier-clearing register read adapter using installed, authorized schema and existing IClearingFactsReader/GrniRegister contracts.
- Source/dependency: 0076 installed and authorized; N5-T1; S6.
- Acceptance: Receipt facts and recognition come from authoritative existing rows, not request totals; isolation and exact retained valuation tested.
- Allowed files: `src/backend/Hasm.Infrastructure/Purchasing/SqlSupplierInvoiceClearingReader.cs`, `tests/unit/Hasm.Infrastructure.Tests/Purchasing/MasterSupplierClearingFactsTests.cs`, `tests/integration/Hasm.Database.IntegrationTests/Purchasing/MasterSupplierClearingSqlTests.cs`.

**M-PUR-02** - Implement the authorized transaction-bound clearing-register append adapter for the existing IClearingRegisterWriter contract, only inside supplied CompanyAuditedWork and with required approved journal proof.
- Source/dependency: 0076 installed; S6 delta-8; actual posting remains Cloud.
- Acceptance: Expected snapshot checked under approved lock order; cap and concurrent append refused; no independent commit or invented journal; test-only composition creates valid fixtures.
- Allowed files: `src/backend/Hasm.Infrastructure/Purchasing/SqlSupplierInvoiceClearingWriter.cs`, `tests/unit/Hasm.Infrastructure.Tests/Purchasing/MasterSupplierClearingFactsTests.cs`, `tests/integration/Hasm.Database.IntegrationTests/Purchasing/MasterSupplierClearingSqlTests.cs`.

**M-PUR-03** - Compose SupplierInvoiceClearingService with the actual facts contract and existing expected-tax seam; integrate B2 state model without changing partial-invoice policy.
- Source/dependency: S6, B2-PUR-5; D-204; Q-TAX pending.
- Acceptance: One accounting-only plan per eligible match, exact final residual; missing tax/partial evidence refused; no duplicate stock effect or live posting.
- Allowed files: `src/backend/Hasm.Infrastructure/Purchasing/SupplierInvoiceClearingService.cs`, `src/backend/Hasm.Infrastructure/Purchasing/MasterSupplierClearingApplication.cs`, `tests/unit/Hasm.Infrastructure.Tests/Purchasing/MasterSupplierClearingApplicationTests.cs`.

**M-PUR-04** - Connect B2 GRNI query and close-probe models to the existing register's application read service; use authorized read scope and actual ledger/facts adapters where present.
- Source/dependency: B2-PUR-4/6; S9.
- Acceptance: Register open sum reconciles to actual supplied balance; scope before paging; pending/broken identity reported; no period-close activation.
- Allowed files: `src/backend/Hasm.Infrastructure/Purchasing/MasterGrniReadService.cs`, `tests/unit/Hasm.Infrastructure.Tests/Purchasing/MasterGrniReadServiceTests.cs`.

**M-PUR-05** - Compose purchase-return application planning from original immutable receipt/direct-invoice facts and existing PurchaseReturnPlanner/Lineage rather than caller-supplied costs.
- Source/dependency: S8; D-203/D-256; B1 return tests.
- Acceptance: Original quantity/value provenance, repeated partials, exact carrying-cost refusal, no stock/journal effect, missing mapping fail closed.
- Allowed files: `src/backend/Hasm.Infrastructure/Purchasing/MasterPurchaseReturnApplication.cs`, `tests/unit/Hasm.Infrastructure.Tests/Purchasing/MasterPurchaseReturnApplicationTests.cs`.

**M-PUR-06** - Compose B2 landed-cost contract version, charge register and clearing reconciliation with existing allocator for an actual application-level plan.
- Source/dependency: B2-PUR-1/2/3; D-258/D-313; S10.
- Acceptance: Approved charge contract required, source duplicate/cap checked, deterministic exact allocation, reconciliation, late-charge refusal where no approved path; no fake persistence claims.
- Allowed files: `src/backend/Hasm.Infrastructure/Purchasing/MasterLandedCostApplication.cs`, `tests/unit/Hasm.Infrastructure.Tests/Purchasing/MasterLandedCostApplicationTests.cs`.

**M-PUR-07** - Exercise the direct/separate supplier-invoice draft and plan boundaries together with existing DirectSupplierInvoice and sealed price/tax facts; reuse existing document service rather than create a new lifecycle.
- Source/dependency: S7/S12; existing purchase services.
- Acceptance: Unapproved type, adjustment, incompatible receipt or missing tax evidence refuses; direct/separate plan does not produce two stock effects; no production type registration.
- Allowed files: `src/backend/Hasm.Infrastructure/Purchasing/MasterSupplierClearingApplication.cs`, `src/backend/Hasm.Infrastructure/Purchasing/PurchaseDocumentManagementService.cs`, `tests/unit/Hasm.Infrastructure.Tests/Purchasing/MasterPurchaseModeFlowTests.cs`.

### P-SAL - Sales: connect delivered planners to draft, fulfilment and return workflows (7 slices)

**M-SAL-01** - Compose the B2 quotation conversion planner with the existing commercial draft creation and server quote contract through an inert application adapter.
- Source/dependency: B2-SAL-1; Q-S1/D-530.
- Acceptance: Only approved source; new draft carries reference text, correct party/branch/currency, no copied price or unsupported conversion link; no approval/posting.
- Allowed files: `src/backend/Hasm.Infrastructure/Sales/MasterSalesDraftWorkflow.cs`, `tests/unit/Hasm.Infrastructure.Tests/Sales/MasterSalesDraftWorkflowTests.cs`.

**M-SAL-02** - Use existing commercial link readers to supply B2 order fulfilment progress to a scoped sales read service, not caller-supplied aggregate quantities.
- Source/dependency: B2-SAL-2; D-201; B3.
- Acceptance: Fulfils/Invoices facts scoped by company, branch and actual document; exact remaining quantities and inconsistency refusal; no new link kinds.
- Allowed files: `src/backend/Hasm.Infrastructure/Sales/MasterSalesFulfilmentService.cs`, `tests/unit/Hasm.Infrastructure.Tests/Sales/MasterSalesFulfilmentServiceTests.cs`.

**M-SAL-03** - Compose B2 separate-mode invoice bound with actual delivered/uninvoiced facts on the draft validation path.
- Source/dependency: B2-SAL-3; Q-S2; B3.
- Acceptance: Over-invoice refused, direct mode does not double count, shape-2 stays closed while its gate is closed; do not activate any effect.
- Allowed files: `src/backend/Hasm.Infrastructure/Sales/MasterSalesFulfilmentService.cs`, `src/backend/Hasm.Infrastructure/Sales/MasterSalesDraftWorkflow.cs`, `tests/unit/Hasm.Infrastructure.Tests/Sales/MasterSalesInvoiceBoundFlowTests.cs`.

**M-SAL-04** - Compose original snapshot return calculation, existing B1 tracked-return lineage and B2 proportional plan in the non-posting return application path.
- Source/dependency: B2-SAL-6; D-203/D-204/D-350; B4.
- Acceptance: Actual original approved snapshots and cumulative returned facts; exact residual; cross-document lineage and missing cost provenance refused; expiry rule unresolved stays fail closed where needed.
- Allowed files: `src/backend/Hasm.Infrastructure/Sales/MasterSalesReturnApplication.cs`, `tests/unit/Hasm.Infrastructure.Tests/Sales/MasterSalesReturnApplicationTests.cs`.

**M-SAL-05** - Use the B1 tracking delivery planner in the draft preparation/validation path using existing 3.8C read contracts; not a new tracking engine.
- Source/dependency: D-634/D-640; B1 P-SAL; T-SAL-004.
- Acceptance: Lot/serial identity, branch/warehouse and quantity verified; no posting or serial mutation; no contradictory blanket ban on tracked sales.
- Allowed files: `src/backend/Hasm.Infrastructure/Sales/MasterSalesDraftWorkflow.cs`, `src/backend/Hasm.Infrastructure/Sales/MasterSalesReturnApplication.cs`, `tests/unit/Hasm.Infrastructure.Tests/Sales/MasterSalesTrackingFlowTests.cs`.

**M-SAL-06** - Integrate or prove B2 representative seal and default-denied override behavior in the existing sales management boundary; do not introduce permission or commission rules.
- Source/dependency: B2-SAL-4/5; Q-S4/Q-S6.
- Acceptance: Draft-only representative changes, sealed state immutable, override refused by default, no direct service bypass. Protected code/audit registration remains Cloud.
- Allowed files: `src/backend/Hasm.Infrastructure/Sales/SalesDocumentService.cs`, `src/backend/Hasm.Infrastructure/Sales/SalesDocumentManagementService.cs`, `tests/unit/Hasm.Infrastructure.Tests/Sales/MasterSalesManagementFlowTests.cs`.

**M-SAL-07** - Prove the B2 unsupported-feature guard and existing credit-limit seam at the actual draft/approval-preparation composition without changing any credit policy.
- Source/dependency: B2-SAL-7; B1 N-2; D-595 citation mismatch.
- Acceptance: Cash/mixed/unsupported adjustment fail closed at the approved boundary; credit-limit rule not invented; no effect activation. If the required approval call is outside scope send one exact Cloud request.
- Allowed files: `src/backend/Hasm.Infrastructure/Sales/MasterSalesDraftWorkflow.cs`, `src/backend/Hasm.Infrastructure/Sales/CreditLimitSeam.cs`, `tests/unit/Hasm.Infrastructure.Tests/Sales/MasterSalesApprovalPreparationTests.cs`.

### P-QA - Real application and database invariants (new invariant classes only) (5 slices)

**M-QA-01** - Real PostgreSQL recurring template/run-ledger race and rollback invariant for the new store, not a second fake-only proof.
- Source/dependency: 0079 installed; M-REC-01/02; SRS 19/21.7.
- Acceptance: Strict class-exact TRX; one cycle identity, mutation proof where safe; no test skip.
- Allowed files: `tests/integration/Hasm.Database.IntegrationTests/Invariants/MasterRecurringPersistenceInvariantTests.cs`.

**M-QA-02** - Real PostgreSQL report version/history isolation and stale-revision atomicity across two companies.
- Source/dependency: 0077 installed; M-RPT-01/02; SRS 19.
- Acceptance: No cross-company visibility; version gap and partial header/version writes refused.
- Allowed files: `tests/integration/Hasm.Database.IntegrationTests/Invariants/MasterReportPersistenceInvariantTests.cs`.

**M-QA-03** - Real PostgreSQL reservation position concurrency, audit rollback and frozen resolution invariant with controlled test poster.
- Source/dependency: 0078 installed; M-RES-01/02/06; D-667.
- Acceptance: No oversubscription, duplicate or partial release/effect; exact class counts.
- Allowed files: `tests/integration/Hasm.Database.IntegrationTests/Invariants/MasterReservationPersistenceInvariantTests.cs`.

**M-QA-04** - Real PostgreSQL rate decision single-confirmation, company isolation and immutable decision invariant.
- Source/dependency: 0081 installed; M-FX-01/02; F7/F10.
- Acceptance: No duplicate confirmed rate, no stale-rate fallback, no unauthorized decision.
- Allowed files: `tests/integration/Hasm.Database.IntegrationTests/Invariants/MasterFxPersistenceInvariantTests.cs`.

**M-QA-05** - Real PostgreSQL supplier clearing register cap/replay/rollback invariant with approved fixture journal proof.
- Source/dependency: 0076 installed; M-PUR-01/02; S6.
- Acceptance: No duplicate append, cap violation, partial commit or stock effect; test fixture only, no production posting.
- Allowed files: `tests/integration/Hasm.Database.IntegrationTests/Invariants/MasterSupplierClearingInvariantTests.cs`.

## 4. Evidence and completion

Use the existing per-phase evidence directories n1 through n7 under docs/evidence/lb-next/. Maintain STATE.md, NEEDS.md, PROGRESS.md, FINAL.md and METRICS.md exactly as the current runtime requires. Every refusal or new guard gets focused tests and a safe mutation proof where applicable; revert the mutation. Do not mutate protected guards or migration SQL. Unit tests through the existing unit-project commands; PostgreSQL only via scripts/test-pg/local-pg-test.sh with class-exact expected count and zero skipped. Count new facts from source, preserve strict TRX evidence, and label results LOCAL EVIDENCE. The Cloud lead owns the registry and cloud/hosted validation. Do not claim real PG if the test uses a fake, do not claim native/production validation. No skipped or weakened tests, no placeholders to inflate completion. Commit through existing mechanism, checkpoint/delivery unchanged. Record blockers once with N-n IDs, continue other eligible tasks. Mark phases BLOCKED-PARTIAL or BLOCKED when appropriate; ALL_TASKS_COMPLETE only for actually completed admitted work according to the existing verifier, WAITING_DEPENDENCIES only when every remaining admitted task is externally blocked.

## 5. Ownership and next groups

Cloud retains migrations 0076-0087, system 0049-0055 and subsequent schemas, protected changes, actual posting, production registration, DI/API wiring outside scope, security/accounting reviews, integration, activation and merge. CLOUD-OPS-1 #824 remains Cloud-only (update, operations and installer integration). The remainder of LB-MASTER is issue #823, with the 143-task inventory and previously prepared LW-BATCH1 milestones as sources; those broader tasks are not admitted by this seven-phase package. No duplicate planning and no runtime changes. After this group, use an already supported scope for the next group, or keep incompatible tasks with the lead/Codex if the owner elects to maintain the fixed runtime. At final pin the lead records the exact active path reservation and checks current active worktrees; the owner's queue reservation alone is not that stamp.

## 6. Reservation and handoff

Owner allocation: #823; reallocation: #824. Prepared by ChatGPT while Batch 2 runs. Exact path reservation is proposed for this candidate only; the lead must confirm no active overlap and final base before admission. Preserve Batch 2 until delivered. This file authorizes no migration, posting, production activation, protected modification, merge, or execution on an unreviewed base.

### Lead reservation confirmation (Claude Cloud lead, 2026-12-15)
The Claude Cloud lead confirms this reservation. The exact path reservation is the `scope` of `docs/local-worker/next/LB-NEXT-ADMISSION.json` (86 entries: 85 exact `.cs` paths plus `docs/evidence/lb-next/**`; 16 existing-file edits are listed in `edit_existing`). Verified at the launch base: no new-file path exists, every `edit_existing` file exists, and no active Cloud branch (CLOUD-OPS-1 #824, CLOUD-NIGHT-FIN/DATA #825, the migration workstream) changes any scope path. Launch base: Local Batch 2 delivered head `f4b4fb59`, the Cloud integration head, and the Batch 1 review corrections `68a4c4ea`. Independent reviews of the Batch 2 delivery and of the Batch 1 corrections are in progress; Cloud returns findings, and Local receives a correction only for a path inside this scope. Everything else is Cloud's. Batch 1 and Batch 2 evidence are archived at `docs/evidence/lb-next-b1/` and `docs/evidence/lb-next-b2/`. SQL-dependent tasks stay blocked until the authorized schema is installed; candidate SQL and unauthorized protected changes present on the integration line are NOT approved by this admission. This file authorizes no migration, posting, production activation, protected modification, or merge.
