# LB-MASTER-02 - application integration and acceptance closure (Claude Local, after LB-MASTER-01)

Status: PREPARED, NOT ADMITTED, NOT AUTHORIZED FOR LAUNCH (Cloud lead preparation, branch claude/lb-master-02-prep; no launch ref exists). This is the second executable group of the owner-reserved LB-MASTER queue (issue #823). It contains 34 concrete slices (15 implementation/integration, 19 behavioural verification) that survived reconciliation against the actual final trees; the 48 candidate slices of the ChatGPT proposal were reduced to these by `RECONCILIATION-M2.md` (already delivered, blocked on an exact dependency, or Cloud-owned slices are excluded and listed in section 3.8, never re-assigned). It authorizes no migration, posting, production activation, protected modification, merge or execution on an unreviewed base.

## 1. Launch identity and unchanged mechanism

- Same existing task name `lb-next`, branch `local/lb-next`, launcher, owner bridge, immutable admission, existing evidence layout and unlimited continuation. Do not change any tool, runtime, scheduler, test framework, protected file or delivery policy. The runtime admits only the six module prefixes and unit/integration C# tests; this package stays inside them.
- This preparation is NEVER a launch pin. At the ordinary handoff the lead verifies the final reviewed MASTER-01 delivery and its corrections, builds the final development base (section 8), preserves MASTER-01 evidence with the existing archive procedure, checks exact paths and reservations, re-validates the admission against that base, and stamps the final admission at the fixed `docs/local-worker/next/` paths. Nothing here is launched before that. No concurrent worker, no competing branch.
- MASTER-01 components are dependencies, not writable targets, except the single `edit_existing` entry in the machine admission. Read the actual delivered code; never duplicate a missing or unreviewed MASTER-01 component. A missing MASTER-01 store makes only the dependent PostgreSQL task PENDING-CLOUD (one NEEDS row); all other tasks continue.

## 2. Execution rules

Production integration first: the implementation tasks (I) are real adapters over existing services and stores for the ports that MASTER-01 left without a production implementer; the verification tasks (V) exercise those adapters and the real stores on PostgreSQL. No new disconnected calculator layer, no fake port counted as production completion, no synthetic data as proof of a real source.

- No production posting, no D-214 gate, no activation, no policy change, no migration, schema, dictionary, runtime grant, permission code, preset, `Program.cs`, `*Setup.cs`, `.github`, `tools` or other protected file. A need for any of these is written as a REQUEST item for Cloud (section 5), never done.
- New components remain unregistered and unmapped (no DI, no route). A task that needs a call site in an existing route or service writes a Cloud wiring request.
- Cross-module sources (commercial documents, links, minimum stock, fiscal calendar, tracking reads, receivables) are READ ONLY for Local: call their existing services; never edit their files.
- Synchronous MASTER-01 ports (`IPurchaseReturnFactsSource`, `ISalesReturnFactsSource`): do not edit the port and do not block on async calls. The adapter prefetches the needed facts asynchronously into an immutable snapshot object that implements the synchronous port.
- Fail closed: where an authoritative source does not exist or a decision is open, refuse with a stable code and write one NEEDS row; never substitute zero, a latest value, a guessed cost or an estimated rate.
- Owner decisions recorded and binding here: D-N4-1..4 (D-671): M-FX-05/06 are pure non-posting calculators, a rate difference of a settlement at an unchanged rate is a typed rounding_residual and never a gain or loss, estimated rates are refused, and posting a residual is refused with `fx_residual_treatment_not_decided`.
- PostgreSQL integration tests only through `scripts/test-pg/local-pg-test.sh` (class-exact filter, strict TRX gate); results are LOCAL EVIDENCE. A test that uses a fake is never called real PostgreSQL.
- Order of work: implementation tasks first (REC-01/02, RES-01/03, SAL-01..05, PUR-03/04/06, PUR-01, FXS-03, RPT-04), then the verification tasks of each phase as their adapters and the MASTER-01 stores become available, then P-QA. No artificial count target; record partial eligibility honestly.

## 3. Implementation tasks and exact scope

The machine admission (`LB-MASTER-02-ADMISSION.json`) is the authoritative path list. Paths below are exact new files except the one existing file named in `edit_existing`. Never add a file outside the manifest; request a missing path once.

### P-REC - Recurring documents: real draft-creation adapter and real-store lifecycle proof (4 slices)

**M2-REC-01** (implementation) - Implement the IRecurringDraftPort adapter over the existing server draft-creation path (CommercialDocumentService.CreateAsync).
- Source/dependency: Master1 MasterRecurringDraftWorkflow.cs (IRecurringDraftPort, RecurringDraftCommand); CommercialDocumentService.CreateAsync; SRS 12 and 21.7; D-634/D-663. Dependency: M-REC-03 delivered in base. Cloud request R-M2-01 (payload and actor).
- Acceptance: Draft only: no submit, no approve, no post, no price copied; the template document type must equal the created draft type and be a registered commercial type, else refuse with a stable code; the draft input comes from an explicit payload seam (PayloadRef to CommercialDocumentInput) and an explicit actor seam declared in the adapter file; while either seam is unresolved the adapter refuses fail-closed (recurring_payload_source_not_registered / recurring_draft_actor_not_registered), it never invents a payload, a numbering rule or an actor. Unit tests with the existing in-memory seams, including refusal of unregistered type and of payload/type mismatch, and a safe mutation proof per refusal.
- Allowed files: `src/backend/Hasm.Infrastructure/Recurring/Master2RecurringDraftAdapter.cs`, `tests/unit/Hasm.Infrastructure.Tests/Recurring/Master2RecurringDraftAdapterTests.cs`

**M2-REC-02** (implementation) - Carry the cycle identity into the existing draft idempotency contract so that a retry resolves the same draft.
- Source/dependency: RecurringDocumentRequest.IdempotencyKey (RecurrenceSchedule.IdempotencyKey); CommercialDocumentService.CreateAsync unique key (doc_type, created_by, idempotency_key) with payload hash; SRS 21.7.
- Acceptance: The request IdempotencyKey is passed unchanged as CommercialDocumentInput.IdempotencyKey; replay with the same payload returns the existing draft id, replay with a changed payload is a conflict that fails the cycle (never a second draft). The snapshot-hash durability (N-2) is NOT part of this task: it stays fail-closed until the owner authorizes a persistence migration; do not add storage.
- Allowed files: `src/backend/Hasm.Infrastructure/Recurring/Master2RecurringDraftAdapter.cs`, `tests/unit/Hasm.Infrastructure.Tests/Recurring/Master2RecurringDraftAdapterTests.cs`

**M2-REC-05** (verification) - Real scheduler-to-draft lifecycle on PostgreSQL in a controlled non-posting composition.
- Source/dependency: RecurringScheduler, RecurringRunEngine, RecurringRunLedgerStore (0073), EligibleRecurringDocumentFactory, M2-REC-01/02, real CommercialDocumentService on the installed 0028 schema; test-only registration of one commercial document type. Dependency: M-REC-01 SqlRecurringTemplateStore if delivered in base, otherwise InMemoryRecurringTemplateStore (template persistence is not what is under test).
- Acceptance: Actual draft rows created through the real service; pause/skip/retry/catch-up; failure then retry leaves exactly one draft per cycle; no ledger, stock or counter row changes; no skipped fact; class-exact expected count recorded.
- Allowed files: `tests/integration/Hasm.Database.IntegrationTests/Recurring/Master2RecurringLifecyclePgTests.cs`

**M2-REC-06** (verification) - Restart and cross-company replay isolation on real stores.
- Source/dependency: M2-REC-05 composition; N-2/N-3 contract of the base (ReplaceAsync under the template lock; fail-closed snapshot registry).
- Acceptance: A fresh service instance after a simulated restart resolves the same draft through the idempotency key; a replay whose snapshot cannot be proven is refused (fail-closed registry), never silently rebuilt; company A never observes company B templates, runs or drafts; failure rolls back with no partial draft.
- Allowed files: `tests/integration/Hasm.Database.IntegrationTests/Recurring/Master2RecurringLifecyclePgTests.cs`

### P-RPT - Report designer: no-orphan import and real-store authorization and package integration proof (3 slices)

**M2-RPT-04** (implementation) - Close the import orphan: a failed disable after create must never be reported as a clean import.
- Source/dependency: Review record lb-master-01-local-delivery-review-2026-12-16 finding F6 (MasterReportPortableService.cs ImportAsync: SaveAsync then SetDisabledAsync); 0077 store. SEQUENCING: edits a Master1 file; allowed only on a base that already contains the final reviewed Master1 delivery. If Master1 corrections already close F6 (verify by reading the file at the base), record ALREADY-DELIVERED with source and test evidence and do only the V tasks of this phase.
- Acceptance: On disable failure the result carries the created design id and a stable code (import_disable_failed) and the design is observably private and enabled-state is reported; the success path is unchanged; refusal of tampered packages happens before any write. Tests in a NEW class; existing test files are not edited. Safe mutation proof.
- Allowed files: `src/backend/Hasm.Infrastructure/Reporting/Designer/MasterReportPortableService.cs`, `tests/unit/Hasm.Infrastructure.Tests/Reporting/Master2ReportImportAtomicityTests.cs`

**M2-RPT-05** (verification) - Persisted report authorization and export on the real SqlReportDesignStore with the existing export contract.
- Source/dependency: SqlReportDesignStore (0077, delivered), ReportDesignService, MasterReportExportService, ReportExportServiceExporter, real ReportProducerRegistry producers where constructible from existing test fixtures (otherwise a labelled test producer and a NEEDS row; a fake producer is never counted as real).
- Acceptance: Hidden, foreign-company, disabled and unshared designs refuse BEFORE any producer read; the exported CSV/XLSX/PDF bytes come from the single authorized run output (typed amounts, bilingual labels, formula-injection neutralised in cells); company A never sees company B rows; exact class count recorded.
- Allowed files: `tests/integration/Hasm.Database.IntegrationTests/Reporting/Master2ReportDesignerCompositionPgTests.cs`

**M2-RPT-06** (verification) - Real package tamper and concurrent version workflow on PostgreSQL.
- Source/dependency: MasterReportPortableService, SqlReportDesignStore (0077 triggers and constraints), ReportDesignPackage.
- Acceptance: A corrupted or tampered package changes no row; two concurrent version additions with the same expected revision: exactly one wins, the loser is a stale-revision conflict with no partial header/version write; import of the same package twice creates two private disabled designs (existing policy) with distinct ids; cancellation leaves no partial write.
- Allowed files: `tests/integration/Hasm.Database.IntegrationTests/Reporting/Master2ReportDesignerCompositionPgTests.cs`

### P-RES - Inventory reservations: real minimum-stock source, warehouse guard and real-store composition proof (4 slices)

**M2-RES-01** (implementation) - Implement IReservationMinimumSource over the existing minimum-stock service.
- Source/dependency: MasterReservationReadModel.cs (IReservationMinimumSource); Inventory/MinStock.cs MinStockService.ListAsync(companyId, visibleWarehouses, itemId, warehouseId, offset, limit); D-300.
- Acceptance: Company-bound; one (item, warehouse) lookup returns the configured minimum or null when none is set (never a fabricated zero); the warehouse set passed to the service is the single requested warehouse; no write; unit tests with a fake of the existing service boundary and a safe mutation proof.
- Allowed files: `src/backend/Hasm.Infrastructure/Inventory/Reservations/Master2ReservationMinimumAdapter.cs`, `tests/unit/Hasm.Infrastructure.Tests/Reservations/Master2ReservationAdaptersTests.cs`

**M2-RES-03** (implementation) - Implement the store-backed warehouse deactivation guard over the existing pure check.
- Source/dependency: ReservationWarehouseDeactivationCheck.cs (pure), IReservationStore.ListAsync, ReservationQuerySpec; contract 4.6 / Q-R5.
- Acceptance: Async read adapter: lists the company holding reservations of one warehouse through the store, applies ReservationWarehouseDeactivationCheck at the injected instant, returns the verdict; expired and released reservations do not block; a store failure refuses (fail closed); nothing is released, reversed or written. The call site in the warehouse deactivation route stays a Cloud request.
- Allowed files: `src/backend/Hasm.Infrastructure/Inventory/Reservations/Master2ReservationWarehouseGuard.cs`, `tests/unit/Hasm.Infrastructure.Tests/Reservations/Master2ReservationAdaptersTests.cs`

**M2-RES-05** (verification) - Real minimum, balance and availability composition on PostgreSQL.
- Source/dependency: MasterReservationReadModel over the real SqlReservationStore (Master1 M-RES-01/02), real minimum-stock rows and stock balances (0078 plus existing stock tables), M2-RES-01. Dependency: Master1 SqlReservationStore in base; otherwise PENDING-CLOUD for this task only.
- Acceptance: Two companies and two warehouses; availability = physical minus reserved from one store read; R1 violation and inconsistent totals are reported, never hidden; unauthorized warehouses are dropped before any read; low-stock flag judged on physical on-hand; zero unauthorized reads.
- Allowed files: `tests/integration/Hasm.Database.IntegrationTests/Reservations/Master2ReservationCompositionPgTests.cs`

**M2-RES-06** (verification) - Warehouse lifecycle and expiry boundary regression on real stores.
- Source/dependency: M2-RES-03 guard, ReservationService expiry housekeeping, real SqlReservationStore, controlled clock.
- Acceptance: A reservation one tick before expiry blocks deactivation and one tick after does not; refusal performs no release or reversal side effect (row counts unchanged); the guard and the expiry planner agree at the boundary instant.
- Allowed files: `tests/integration/Hasm.Database.IntegrationTests/Reservations/Master2ReservationCompositionPgTests.cs`

### P-FXS - Foreign currency: non-posting period-end preflight and real-rate-source composition proof (2 slices)

**M2-FXS-03** (implementation) - Compose a read-only multi-position period-end preflight over the delivered remeasurement preparation.
- Source/dependency: MasterFxRemeasurementPreparation.PrepareAsync (one position), MasterFxClosingRateReadService, FxUnsupportedScopeGuard, FxRemeasurementRunKey; D-N4-1..4 (D-671); Q-FX-004/005.
- Acceptance: Each (account, currency) position is prepared independently with the exact period-end date; a refused or unsupported position never changes another position result and no positions are netted; AlreadyApplied run keys are reported; typed rounding_residual stays separate from gain/loss; estimated rates, hyperinflation and unsupported scopes refuse with their stable codes; the output is an inert value list: no journal, no store write, no account mapping. Posting stays refused with fx_residual_treatment_not_decided where a residual exists.
- Allowed files: `src/backend/Hasm.Infrastructure/Ledger/FxRates/Master2FxPeriodEndPreflight.cs`, `tests/unit/Hasm.Infrastructure.Tests/FxRates/Master2FxPeriodEndPreflightTests.cs`

**M2-FXS-05** (verification) - Real confirmed-rate source composition on the installed 0081 rows.
- Source/dependency: Real company-scoped closing-rate source of Master1 M-FX-01/02 (SQL record store), MasterFxClosingRateReadService, MasterFxClassificationService, M2-FXS-03. Dependency: Master1 SQL rate store in base; otherwise PENDING-CLOUD for this task only.
- Acceptance: Estimated, missing, unconfirmed, unclassified and wrong-company rates fail BEFORE any calculator runs and no earlier or later date is substituted; exact confirmed rows pass; residual isolation holds; no write to any table; exact class count recorded.
- Allowed files: `tests/integration/Hasm.Database.IntegrationTests/FxRates/Master2FxRateCompositionPgTests.cs`

### P-PUR - Purchasing: real GRNI read source and purchase-return facts snapshot adapter with real-store proof (6 slices)

**M2-PUR-01** (implementation) - Implement IGrniReadSource over real authorized receipt, clearing-register and ledger facts.
- Source/dependency: MasterGrniReadService.cs (IGrniReadSource, GrniReadFacts, GrniReceiptLine); Master1 M-PUR-01/02 SqlSupplierInvoiceClearingReader/IClearingFactsReader (0076); ReceiptValuationDerivation (0067 valuations); PurchasePostingAccounts for the GRNI account identity (read only). Dependency: Master1 clearing reader in base; otherwise PENDING-CLOUD for this task only.
- Acceptance: One consistent read per company: receipt lines with retained valuation, cleared and returned quantities and amounts from stored facts, the base-currency GRNI ledger balance (credit positive) and the count of pending purchase accounting entries; a fact with no existing authoritative reader is a NEEDS row and the adapter refuses (never zero, never inferred); no tax or liability is inferred; read only.
- Allowed files: `src/backend/Hasm.Infrastructure/Purchasing/Master2GrniReadAdapter.cs`, `tests/unit/Hasm.Infrastructure.Tests/Purchasing/Master2PurchaseAdaptersTests.cs`

**M2-PUR-03** (implementation) - Read immutable original receipt or direct-invoice line facts for the purchase-return facts source (prefetch snapshot).
- Source/dependency: MasterPurchaseReturnApplication.cs: IPurchaseReturnFactsSource is SYNCHRONOUS (ReadOriginal, ReadEngineIssueCost, IsPeriodOpen); PurchaseReturnOriginal; PurchaseDocumentService; DirectSupplierInvoice. The port is a Master1 file and is not edited: the adapter prefetches the facts asynchronously into an immutable snapshot object that implements the synchronous port, with no sync-over-async blocking.
- Acceptance: Source type, supplier, currency, quantity, retained valuation, expected tax and linkage come from recorded rows of the company; an unknown or other-company document yields null (indistinguishable); a missing source refuses.
- Allowed files: `src/backend/Hasm.Infrastructure/Purchasing/Master2PurchaseReturnFactsAdapter.cs`, `tests/unit/Hasm.Infrastructure.Tests/Purchasing/Master2PurchaseAdaptersTests.cs`

**M2-PUR-04** (implementation) - Read cumulative returned and invoiced quantities from the approved lineage.
- Source/dependency: PurchaseReturnLineage.cs, document links and purchase lineage rows of the installed schema; same snapshot adapter as M2-PUR-03.
- Acceptance: Cumulative figures come only from authoritative linked rows within the company; no new link kind, no synthetic balance; stale or absent lineage refuses; partial then final return figures are reproducible from stored rows.
- Allowed files: `src/backend/Hasm.Infrastructure/Purchasing/Master2PurchaseReturnFactsAdapter.cs`, `tests/unit/Hasm.Infrastructure.Tests/Purchasing/Master2PurchaseAdaptersTests.cs`

**M2-PUR-06** (implementation) - Bind the period-open read to the return facts snapshot through the existing fiscal calendar.
- Source/dependency: FiscalCalendarService (existing, read only), IPurchaseReturnFactsSource.IsPeriodOpen.
- Acceptance: The period-open flag for the return date is read once into the snapshot from the company fiscal calendar; a date outside any period or a closed period reads as not open; statutory/tax confirmation and posting gates stay closed and unchanged.
- Allowed files: `src/backend/Hasm.Infrastructure/Purchasing/Master2PurchaseReturnFactsAdapter.cs`, `tests/unit/Hasm.Infrastructure.Tests/Purchasing/Master2PurchaseAdaptersTests.cs`

**M2-PUR-07** (verification) - Actual receipt-to-clearing-to-GRNI regression on PostgreSQL.
- Source/dependency: M2-PUR-01 adapter, real SqlSupplierInvoiceClearingReader/Writer (Master1, 0076), MasterGrniReadService. Dependency as M2-PUR-01.
- Acceptance: Open-item identity, partial and failed clearing, company and supplier isolation; the register totals equal the stored facts; no duplicate effect, no stock or ledger mutation, no posting.
- Allowed files: `tests/integration/Hasm.Database.IntegrationTests/Purchasing/Master2PurchaseCompositionPgTests.cs`

**M2-PUR-08** (verification) - Actual return-fact and lineage regression on PostgreSQL.
- Source/dependency: M2-PUR-03/04/06 adapter, MasterPurchaseReturnApplication.
- Acceptance: Direct and separate source facts, partial and final returned amounts, stale or absent lineage, closed period; a refusal or an accepted plan mutates no stock, ledger or counter row.
- Allowed files: `tests/integration/Hasm.Database.IntegrationTests/Purchasing/Master2PurchaseCompositionPgTests.cs`

### P-SAL - Sales: real draft, quotation, fulfilment and return-facts adapters with real-store proof (7 slices)

**M2-SAL-01** (implementation) - Implement ISalesDraftPort over CommercialDocumentService.CreateAsync.
- Source/dependency: MasterSalesDraftWorkflow.cs (ISalesDraftPort); CommercialDocumentService.CreateAsync (server pricing at submit).
- Acceptance: Draft only; unregistered or unsupported types refuse with the service result; no quotation price copied; no approval, posting or effect activation; the result is the service result unchanged.
- Allowed files: `src/backend/Hasm.Infrastructure/Sales/Master2SalesDraftAdapter.cs`, `tests/unit/Hasm.Infrastructure.Tests/Sales/Master2SalesAdaptersTests.cs`

**M2-SAL-02** (implementation) - Implement IQuotationReader with authoritative company, branch and approval facts.
- Source/dependency: IQuotationReader, QuotationFact, CommercialDocumentService.GetAsync (company-scoped).
- Acceptance: Status, number, customer, branch, currency and lines are read from the stored quotation; unknown, other-company and out-of-branch quotations all answer null (no existence oracle); the caller never supplies an approval fact.
- Allowed files: `src/backend/Hasm.Infrastructure/Sales/Master2SalesDraftAdapter.cs`, `tests/unit/Hasm.Infrastructure.Tests/Sales/Master2SalesAdaptersTests.cs`

**M2-SAL-03** (implementation) - Implement ISalesFulfilmentReader over existing document and link reads.
- Source/dependency: ISalesFulfilmentReader, CommercialDocumentService.GetAsync, DocumentLinkService.ListAsync.
- Acceptance: Both reads are company-scoped; links are those FROM the order only (Fulfils/Invoices direction and line keys as stored); no fabricated progress; unknown ids answer null or empty.
- Allowed files: `src/backend/Hasm.Infrastructure/Sales/Master2SalesFulfilmentAdapter.cs`, `tests/unit/Hasm.Infrastructure.Tests/Sales/Master2SalesAdaptersTests.cs`

**M2-SAL-04** (implementation) - Read the original return facts and sealed amount snapshots for ISalesReturnFactsSource (prefetch snapshot).
- Source/dependency: MasterSalesReturnApplication.cs: ISalesReturnFactsSource is SYNCHRONOUS and is not edited; the adapter prefetches into an immutable snapshot implementing it. Sealed pricing and tax snapshots are the stored line snapshot columns written at submit (CommercialDocumentService; CompanySchema.CommercialDocumentSnapshot).
- Acceptance: Original approved document and line, sealed net/tax/discount in base currency and earlier returns are read from stored rows of the company; missing or unreadable snapshot provenance returns null so the application refuses; no amount is recomputed from current prices.
- Allowed files: `src/backend/Hasm.Infrastructure/Sales/Master2SalesReturnFactsAdapter.cs`, `tests/unit/Hasm.Infrastructure.Tests/Sales/Master2SalesAdaptersTests.cs`

**M2-SAL-05** (implementation) - Read cumulative returns, item, delivered lot/serial identities and serial status for tracked returns.
- Source/dependency: Existing lineage and tracking reads of 3.8C (balance by lot/serial, serial status), SalesDeliveredIdentity, SalesSerialFact; D-486 expiry facts. The expired-return policy (review finding F5) is Master1 correction scope and is not decided here.
- Acceptance: All reads company-scoped; delivered identities and earlier returns are consistent with stored movements; expiry dates are reported as facts only; nothing is written to tracking tables.
- Allowed files: `src/backend/Hasm.Infrastructure/Sales/Master2SalesReturnFactsAdapter.cs`, `tests/unit/Hasm.Infrastructure.Tests/Sales/Master2SalesAdaptersTests.cs`

**M2-SAL-07** (verification) - Real quotation, order and fulfilment workflow regression on PostgreSQL.
- Source/dependency: M2-SAL-01/02/03, MasterSalesDraftWorkflow, MasterSalesFulfilmentService, real services with a controlled test-only type registration.
- Acceptance: Actual draft plus source and links; unknown or foreign source refuses; fulfilment progress equals stored links; no stock, ledger or counter side effect.
- Allowed files: `tests/integration/Hasm.Database.IntegrationTests/Sales/Master2SalesCompositionPgTests.cs`

**M2-SAL-08** (verification) - Actual tracked return and sealed-snapshot regression on PostgreSQL.
- Source/dependency: M2-SAL-04/05, MasterSalesReturnApplication.
- Acceptance: Real approved read facts and sealed snapshot; repeated partial returns sum exactly to the original with the residual on the final return; a stale concurrent modification of the original is refused; tracked identities match delivered ones; no stock or ledger mutation. Replaces source-text proof where an actual call is available.
- Allowed files: `tests/integration/Hasm.Database.IntegrationTests/Sales/Master2SalesCompositionPgTests.cs`

### P-QA - Cross-module real PostgreSQL invariants over the new adapter compositions (new invariant classes only) (8 slices)

**M2-QA-01** (verification) - Cross-company non-disclosure across the new application adapters.
- Source/dependency: SRS 19; RELEASE1-ACCEPTANCE C; all M2 adapters.
- Acceptance: Company A and B with identical and foreign ids: scoped requests reveal neither content nor existence; no unauthorized write.
- Allowed files: `tests/integration/Hasm.Database.IntegrationTests/Invariants/Master2CompanyIsolationInvariantTests.cs`

**M2-QA-02** (verification) - Read-only and non-posting invariant across recurring, report, reservation, FX, purchase and sales preparation.
- Source/dependency: SRS 19, 21.1; D-214 gates closed.
- Acceptance: Row counts and checksums of ledger, stock, counter and posting tables are identical before and after refused and pure operations; real database, no invented effect.
- Allowed files: `tests/integration/Hasm.Database.IntegrationTests/Invariants/Master2NonPostingInvariantTests.cs`

**M2-QA-03** (verification) - Concurrent retry and idempotent draft creation across the recurring and sales draft adapters.
- Source/dependency: SRS 21.7; M2-REC-01/02, M2-SAL-01.
- Acceptance: Two service instances with the real unique key: replay returns the existing draft or the approved refusal; exactly one draft per identity; no duplicate effect.
- Allowed files: `tests/integration/Hasm.Database.IntegrationTests/Invariants/Master2IdempotentDraftInvariantTests.cs`

**M2-QA-04** (verification) - Transaction rollback and cancellation across composed read and write operations.
- Source/dependency: SRS 19; actual permitted write boundaries only.
- Acceptance: Failure injected through a test wrapper at the real write boundary leaves no partial data and no partial audit; cancellation likewise; no fault code in product files.
- Allowed files: `tests/integration/Hasm.Database.IntegrationTests/Invariants/Master2RollbackCancellationInvariantTests.cs`

**M2-QA-05** (verification) - Runtime role and privilege isolation for the new adapters.
- Source/dependency: Existing runtime privilege tests as pattern (StockReservationRuntimePrivilegesTests); no grant is added.
- Acceptance: Using the actual runtime role on the disposable database the adapters read what they are entitled to and forbidden reads/writes fail; no grant, dictionary or privilege file is modified.
- Allowed files: `tests/integration/Hasm.Database.IntegrationTests/Invariants/Master2RuntimeRoleInvariantTests.cs`

**M2-QA-06** (verification) - Financial and quantity consistency across persisted facts.
- Source/dependency: M2-PUR-01/03/04, M2-SAL-03/04.
- Acceptance: Receipt, clearing and GRNI quantities and amounts, and sales fulfilment and return quantities, equal the authoritative stored facts; no synthetic accounting entry is created.
- Allowed files: `tests/integration/Hasm.Database.IntegrationTests/Invariants/Master2PersistedFactConsistencyInvariantTests.cs`

**M2-QA-07** (verification) - Artifact, export and audit redaction regression.
- Source/dependency: M2-RPT-05, report export contract, audit redaction rules.
- Acceptance: Real designer output with malicious cells and secret-like metadata: the produced CSV/XLSX/PDF artifacts and audit rows (not source strings) contain no formula injection and no secret.
- Allowed files: `tests/integration/Hasm.Database.IntegrationTests/Invariants/Master2ArtifactRedactionInvariantTests.cs`

**M2-QA-08** (verification) - Whole-package strict test evidence and mutation verification (evidence task, no file).
- Source/dependency: Section 4 evidence rules; docs/evidence/lb-next/**.
- Acceptance: Every new class is discovered, executed counts equal expected, zero skipped; per-task safe mutation proofs recorded; the registry count request for Cloud is written; no registry or workflow edit by Local.
- Allowed files: none (evidence under `docs/evidence/lb-next/**` only).

### 3.8 Reconciled out of this package (do not implement; reasons in RECONCILIATION-M2.md)

- ALREADY-DELIVERED (prove, do not duplicate): M2-RPT-01, M2-RPT-02, M2-RPT-03, M2-RES-02, M2-RES-04, M2-FXS-02, M2-FXS-04, M2-PUR-02, M2-SAL-06.
- BLOCKED on an exact dependency: M2-REC-04 (no recurring source key in the notification contract and no durable alert sink), M2-FXS-01 and M2-FXS-06 (no authoritative per-open-item carried rate and carrying base; dated-allocation rule OA-23 undecided; T-FX-002 settlement gate), M2-PUR-05 (no read-only engine issue-cost capability exists).
- CLOUD-OWNED: M2-REC-03 (submit-into-approval composition touches the protected approval path and the actor decision).

## 4. Evidence and completion

Use the existing evidence layout under `docs/evidence/lb-next/` (per-phase directories n1..n7 mapped to P-REC, P-RPT, P-RES, P-FXS, P-PUR, P-SAL, P-QA; STATE.md, NEEDS.md, PROGRESS.md, FINAL.md, METRICS.md exactly as the current runtime requires; the MASTER-01 evidence is archived by the lead before launch). Every refusal or new guard gets focused tests and a safe mutation proof (revert it; never mutate protected guards or SQL). Unit tests through the existing unit-project commands; PostgreSQL only via `scripts/test-pg/local-pg-test.sh` with the class-exact expected count (counted from source) and zero skipped; label results LOCAL EVIDENCE; record the exact filter command with every count. Run the full unit project once at the end. The Cloud lead owns the expected-count registry and the final cloud validation; Local never edits `.github`. Do not claim real PostgreSQL for a fake, nor native or production validation. Commit through the existing mechanism; checkpoint and delivery are unchanged.

## 5. Ownership and Cloud requests

Cloud retains migrations (company 0083 and later, system 0049 and later, and any snapshot persistence), protected changes, posting, DI/API wiring, permission and notification contracts, the costing engine, security and accounting reviews, integration, activation and merge. Local writes these REQUEST items under `docs/evidence/lb-next/` when reached: R-M2-01 payload source (PayloadRef to a commercial draft input) and the actor identity of scheduled drafts; R-M2-02 wiring calls (warehouse deactivation guard, recurring factory, report export, GRNI and return adapters); R-M2-03 registry expected counts for the new PostgreSQL classes; R-M2-04 any missing authoritative read discovered while implementing (one NEEDS row each). CLOUD-OPS-1 (#824), CLOUD-NIGHT-FIN/DATA (#825) and the migration workstream stay Cloud-only; Codex-owned UI is untouched.

## 6. Reservation and handoff

Proposed exact path reservation: the `scope` of `LB-MASTER-02-ADMISSION.json` (30 entries: 29 exact `.cs` paths plus `docs/evidence/lb-next/**`; 10 production files, 19 test files; 1 existing-file edit listed in `edit_existing`). The lead confirms no active overlap at the final pin; the proposal alone is not that stamp. This file authorizes nothing by itself.

## 7. CURRENT AUTHORIZATION EVIDENCE

Facts only, so that no stale pre-authorization blocker is raised again. Verified by git commands on 2026-12-16 unless marked as received from the lead.

| Item | Exact identity | Where it can be verified |
|---|---|---|
| Company migrations 0076-0082 (owner-authorized package) | package commit `fea4acd17e5ce3491285b5b8f19b549254639496` (subject "0076-0082 final authorization request"), authorization stated by the lead and not asserted from a register row by this file | `git cat-file -t fea4acd1...` = commit; branch `claude/mig-0076-0082-final`; the migrations 0076-0082 are present in the launch base (company migrations directory tail is `0082_company_audit_upload_evidence.sql`, system tail `0048_emergency_flag.sql`) |
| Expected-count registry `.github/workflows/backend.yml` | at launch commit `838cf9537bd7a09cd8658548c2929630f56791cd`, SHA-256 `091b61c2086b17325e08b8fde9cb66558046b3768a46eeb0cf35da73de22f4bf` | `git show 838cf9537:.github/workflows/backend.yml | sha256sum` (reproduced) |
| Launch release of MASTER-01 base | `838cf9537bd7a09cd8658548c2929630f56791cd` = head of `launch/lb-master-01` | `git rev-parse origin/launch/lb-master-01` |
| Exact-head PostgreSQL validation | `scripts/test-pg/cloud-validate.sh` run `1797381675`, FULL SUITE PASS, 3938 of 3938 (LOCAL EVIDENCE, not hosted CI) | cited in the status row `LB-MASTER-01-OWNER-SIDE-VALIDATION` of `docs/INTEGRATION-STATUS.md` (branch `feature/batch-1-2-cloud` at `0501658c6`) |
| Owner-side WSL validation of the same commit | 3938 PostgreSQL tests passed, 0 failed, 0 skipped; `Hasm.Infrastructure.Tests` 7485 passed; 11423 total (independent LOCAL EVIDENCE, not an authorization) | same status row |
| Owner decisions D-N4-1..4 | D-671 in `docs/DECISIONS.md` (not a migration, posting or activation authorization) | `git show origin/feature/batch-1-2-cloud:docs/DECISIONS.md` |

Any wording "pre-authorization candidate", "never merged until the owner authorizes by hash" or "NOT authorized until exact-hash approval" in commit messages (for example `1255ff80f`, `693211b67`, `8e1d34f64`, `838cf9537`) or in earlier evidence (the MASTER-01 NEEDS row N-1) describes the state BEFORE the authorization above and is OBSOLETE. It is not a blocker for this package; do not raise it again. Raise a NEEDS row only if a migration the task needs is actually absent from the base you are given.

Still NOT authorized (fail-closed, never to be assumed): company migrations 0083-0085 (candidates exist only as documents), system migration 0049, any snapshot-persistence migration (N-2), the advisory-lock guard line, the D-214 posting gates, D-569, and any production activation or posting.

## 8. Final development base (computed by the lead later; no SHA is stored in this file)

The base must contain, in this order of construction: (1) the launch base `838cf9537` (migrations 0076-0082 and the registry line set above); (2) the final reviewed MASTER-01 delivery of `local/lb-next` including the corrections of review findings F1 to F5 and a recorded delta review with no open Critical, High or Medium; (3) the Cloud N-2/N-3 contract of `claude/lbm-n2n3` (atomic template replace under the template lock, fail-closed snapshot registry port; where it overlaps a MASTER-01 correction, the Cloud contract prevails and affected unit tests are rerun); (4) nothing from the migration workstream (`claude/mig-tail-chq`, 0083-0085, system 0049) and nothing from the CLOUD-OPS-1 source changes. The final SHA is computed only when all of these are true and then recorded in the lead launch record, never in this file (so the assignment hash is stable): ancestry checks pass, company migration tail is 0082 and system tail is 0048, the registry file is byte-identical or a reviewed descendant, the full unit project and the PostgreSQL validation of the base are green, and the admission is revalidated against that base.
