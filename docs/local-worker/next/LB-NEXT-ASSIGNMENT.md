# LB-MASTER-02-FULL - application integration and acceptance closure, full remainder of MASTER-02 (Claude Local, one long-running package)

Status: ADMITTED (Cloud lead, final base pinned in the launch record; launch is owner-mediated; no authority beyond isolated Local development; no migration, protected change, production activation or merge is authorized).

## 1. Launch identity, mechanism and rules

- Same existing task name `lb-next`, branch `local/lb-next`, launcher, owner bridge, immutable admission, evidence layout and unlimited continuation. Launch is OWNER-MEDIATED: Local never starts, pins, admits, fetches, merges, pushes or publishes anything; the lead stamps the final admission at the fixed `docs/local-worker/next/` paths on the final reviewed base. Do not change any tool, runtime, scheduler, test framework, protected file or delivery policy.
- The base is NEVER named in this file (so the assignment hash is stable); the lead computes it from `local/lb-next` after Part B (S2 handover) and records it in the launch record. Read the code that is in YOUR base; never assume a component from this text.
- Fail closed everywhere: where an authoritative source does not exist or a decision is open, refuse with a stable code and write ONE NEEDS row; never substitute zero, a latest value, a guessed cost, an estimated rate, a guessed actor, payload, account or permission code. A BLOCKED item stays fail-closed with its named dependency; Local never invents the dependency.
- Forbidden for Local: production posting and any D-214 gate; activation; policy change; migration, schema, dictionary, runtime grant, permission code, preset, audit event number, `Program.cs`, `*Setup.cs`, `.github`, `tools`, `.claude`, `CLAUDE.md` or any other protected file; the expected-count registry (`backend.yml`); DI registration, routes or other wiring (components stay unregistered and unmapped; a needed call site is a Cloud wiring REQUEST); any file outside the machine admission `LB-MASTER-02-FULL-ADMISSION.json` (request a missing path ONCE). Cloud-owned files are READ-ONLY: `Sales/Adapters/**`, `Access/MasterReadAuthorityAdapters.cs`, `Reporting/Designer/ReportDesignStore.cs`, `Reporting/Designer/Sql/SqlReportDesignStore.cs`, `Recurring/Template/IRecurringTemplateStore.cs`, `Recurring/Template/RecurringTemplateService.cs`, `Recurring/Template/InMemoryRecurringTemplateStore.cs`, `Recurring/DurableRecurringSnapshotRegistry.cs`; a defect there is a REQUEST for Cloud, never an edit.
- Cross-module sources (commercial documents, links, minimum stock, fiscal calendar, tracking reads, ledger tables) are READ ONLY: call their existing services or read through the existing connection-supplied read pattern; never edit their files.
- Synchronous ports (`IPurchaseReturnFactsSource`): do not edit the port and do not block on async calls; prefetch asynchronously into an immutable snapshot that implements the port.
- PostgreSQL integration tests ONLY through `scripts/test-pg/local-pg-test.sh` (OWNER-APPROVED 2026-12-13; loopback 127.0.0.1:5433 only, never 5432; unprivileged, never root; offline `--no-restore`, so a missing NuGet package is a NEEDS row for the owner prefetch): class-exact filter, strict TRX gate (executed equals the expected count counted from source, skipped zero for PostgreSQL facts, failures reported by name), analysis and fix-and-rerun by Local itself. Results are LOCAL EVIDENCE; a test that uses a fake is never called real PostgreSQL. Never `dotnet test` against PostgreSQL directly, never start clusters by hand, never bypass admission or limits; one heavy build at a time. Registry expected counts are a Cloud request (R-M2-03), never an edit.
- Unit tests through the existing unit-project commands; run the full `Hasm.Infrastructure.Tests` project ONCE at the end and record exact totals and command. A protected guard test that fails ONLY because a new file of this manifest is scanned is a Cloud REQUEST with the exact test name; keep each new file free of the guarded tokens first (read-only code, no write API, no forbidden I/O).
- Owner decisions binding here (`docs/DECISIONS.md`): D-671 (FX calculators pure and non-posting, residual typed `rounding_residual`, posting refused `fx_residual_treatment_not_decided`, estimated rates refused); D-672 (reservation expiry stays derived, NO expiry audit event); D-673 (recurring alerts: derived projection from durable run-ledger facts, no new table, no durable once-per-key claim).
- Source-scan guard tests (protected, outside the manifest) read the new files: new `Purchasing/` files must not contain `JournalService`, `JournalManagementService`, `InventoryCostingService`, `CompanyAuditedTransactions`, `Npgsql`, `INSERT INTO`, `IReservationReversalPoster` or `PostAsync(`; designer files no `Npgsql` and no floating point; `Sales/` files must not name the pinned sales-endpoint tokens or declare a type that an endpoint allow-list file declares. Keep new files within these rules; a need beyond them is a Cloud allow-list REQUEST naming the test, never an edit.
- Every refusal or new guard gets focused tests and a safe mutation proof (revert it; never mutate protected guards or SQL). No artificial count target: a slice is DONE only with source, test and, where required, PostgreSQL evidence; otherwise PARTIAL or BLOCKED with an N-row.

## 2. What the base already contains (verify by reading, then rely on it)

- LB-MASTER-01C Part A (A1-A9: `SqlRecurringTemplateStore` on the N-3 contract, lifecycle and invariant PG classes, atomic disabled report import (F6), bounded alert dedup (D-673 interim), clearing/GRNI/sales corrections, wiring request) and Part B (`Master2ReservationMinimumAdapter`, `Master2ReservationWarehouseGuard`, `Master2FxPeriodEndPreflight` with their tests), the approved N-3 contract, the N-8/N-9 Cloud adapters (`Sales/Adapters/**`, `Access/MasterReadAuthorityAdapters.cs`), the N-6 guard allow-lists, migrations 0076-0082 (company tail 0082, system tail 0048).
- Evidence of the previous packages is ARCHIVED by the lead under `docs/evidence/lb-next-b3/` in the launch commit (root cause of N-11: the runtime refuses edits of existing files that are not in `edit_existing`, and the admission checker does not accept a `.md` path there). The directory `docs/evidence/lb-next/` is therefore EMPTY on your base: create `STATE.md`, `NEEDS.md`, `PLAN.md`, `PROGRESS.md`, `FINAL.md`, `METRICS.md` and the per-phase directories yourself. Read `docs/evidence/lb-next-b3/` for history (cleared N-rows N-1..N-13 and open N-2, N-10a stay as stated there; do not raise them again). If your base still contains files under `docs/evidence/lb-next/`, write ONE NEEDS row in a NEW file `docs/evidence/lb-next/n0/NEEDS-N11.md` and continue: do not retry edits.
- NOT in this package and NOT blockers: N-2 snapshot-persistence migration, N-10a durable sink and Inbox mapping, `MigrationGuard` hardening, TAIL migrations 0083-0085 / system 0049, D-214 posting gates, D-569, 0074 activation, FIN-05/07/08/09, DATA-04, the GRNI all-suppliers permission code, designer audit event ids.

## 3. Stages and order of work

Dependencies decide the order; inside a stage any order is allowed.
- **Stage 1 - production components with unit tests (13 slices, M2-REC-00 FIRST, the others independent of each other except as stated):** M2-REC-00, M2-REC-01a, 01b, 02, 04R; M2-PUR-01a, 01b, 03, 04, 06, 09; M2-SAL-01, 02. Commit after every verified slice.
- **Stage 2 - PostgreSQL compositions on real services and stores (12 slices):** M2-REC-05, 06, 07; M2-RPT-05, 06; M2-RES-05, 06; M2-FXS-05; M2-PUR-07, 08; M2-SAL-07, 08. RPT, RES and FXS slices do not depend on Stage 1 and may be done first when a Stage 1 dependency is PENDING.
- **Stage 3 - cross-module invariants and package evidence (8 slices):** M2-QA-01..07, then M2-QA-08.

## 4. Slices (exact files; the machine admission is authoritative)

### P-REC - Recurring documents: real draft adapter, derived alert projection and real-store lifecycle proof

**M2-REC-00** (production + verification) - A1 runtime-role correction of `SqlRecurringTemplateStore` (finding H-1 of the independent Cloud review of the S1 checkpoint; DO THIS FIRST).
- Source/dependency: `docs/review-records/lbm-lb-master-01c-s1-review-2026-12-16.md` (H-1, M-1, L-1..L-6; if the record is not on the base the defect is stated here in full); the approved N-3 spec (SET only the mutable columns); `CompanyRuntimePrivileges.ColumnUpdates` (the runtime role may UPDATE only: end date, payload reference, the pause columns, revision, updated by/at; NO new grant); `StockReservationRuntimePrivilegesTests` as the runtime-role test pattern (read only). Depends on: base only.
- Defect: `ReplaceCoreAsync` UPDATEs all 15 columns including the frozen ones (document type, unit, every, start date, time zone, created by/at). PostgreSQL requires UPDATE privilege on every column named in SET, so under the production runtime role every replace, pause, resume and edit fails with SQLSTATE 42501. All 22 earlier PostgreSQL facts ran through the single-principal resolver on the admin connection and could not see it.
- Acceptance: the UPDATE sets only the granted mutable columns; an attempt to change a frozen column is refused in C# with a stable code BEFORE any SQL; the N-3 lock modes and ordering are unchanged (Edit FOR NO KEY UPDATE, Claim FOR SHARE, first statement of one READ COMMITTED transaction); new PostgreSQL facts run the replace, pause, resume and edit paths and the claim race THROUGH THE RUNTIME ROLE (not the admin connection) and a mutation (SET including a frozen column) fails them; the existing facts stay green; also fix L-2 (replace `ThrowsAnyAsync<Exception>` with the exact expected exception/SQLSTATE), L-3 (remove the always-true `Assert.InRange(committedEnds, 0, 5)` or make it meaningful), L-4 (restore the `Header.Revision == 2` assertion of the F6 patch in `MasterReportPortableServiceTests.cs` ONLY if that file is in your write scope; otherwise record one NEEDS row) and L-6 (map every trigger refusal including "cannot be skipped" to a stable code, not by English message text where a SQLSTATE or constraint name is available). Class-exact expected counts counted from source (the three existing classes grow); strict TRX gate, zero skipped. Do not state any of M-REC-05, M-QA-01, F1 or A1 as DONE in the evidence until this slice is green under the runtime role. N-6 stays OPEN: passing guard tests are not closure of the independent N-6 review findings; never write "N-6 cleared".
- Allowed files: `src/backend/Hasm.Infrastructure/Recurring/Template/SqlRecurringTemplateStore.cs`, `tests/integration/Hasm.Database.IntegrationTests/Recurring/MasterRecurringTemplateSqlTests.cs`, `tests/integration/Hasm.Database.IntegrationTests/Recurring/MasterRecurringLifecyclePgTests.cs`, `tests/integration/Hasm.Database.IntegrationTests/Invariants/MasterRecurringPersistenceInvariantTests.cs`

**M2-REC-01a** (production) - Typed draft-input and actor seams with fail-closed defaults for scheduled drafts.
- Source/dependency: MasterRecurringDraftWorkflow.cs (IRecurringDraftPort, RecurringDraftCommand); RecurringTemplateModel (PayloadRef is an opaque string); CommercialDocumentInput (read only); R-M2-01. Depends on: base only. Blocker/open item: R-M2-01 payload source and actor identity stay Cloud decisions: the defaults stay fail-closed.
- Acceptance: New seam interfaces `IRecurringDraftPayloadSource` (PayloadRef + company + document type to an explicit draft input or a stable refusal) and `IRecurringDraftActorSource` (company to the actor identity of scheduled drafts or a refusal), plus `Unregistered*` defaults that refuse with `recurring_payload_source_not_registered` / `recurring_draft_actor_not_registered`. No payload shape, numbering rule or actor is invented; PayloadRef is never parsed into a price or a tax. Unit tests: defaults refuse, a registered fake is passed through unchanged, null and empty input refuse, safe mutation proof (default returning success is caught).
- Allowed files: `src/backend/Hasm.Infrastructure/Recurring/Master2RecurringDraftSeams.cs`, `tests/unit/Hasm.Infrastructure.Tests/Recurring/Master2RecurringDraftSeamsTests.cs`

**M2-REC-01b** (production) - IRecurringDraftPort adapter over the existing server draft-creation path.
- Source/dependency: MasterRecurringDraftWorkflow.cs; CommercialDocumentService.CreateAsync (read only); RecurringDocumentEligibility; SRS 12 and 21.7; D-634/D-663. Depends on: M2-REC-01a.
- Acceptance: Draft ONLY: no submit, approve, post, price copy or effect. The template document type must equal the created draft type and be registered, else a stable refusal; the draft input comes only from the M2-REC-01a seams, which are consulted in a fixed order, and an unresolved seam refuses fail-closed. The service result is mapped to `RecurringDocumentOutcome` without exception text. Unit tests with the in-memory seams and a fake of the service boundary: unregistered type, payload/type mismatch, seam refusal, service refusal, success; safe mutation proof per refusal.
- Allowed files: `src/backend/Hasm.Infrastructure/Recurring/Master2RecurringDraftAdapter.cs`, `tests/unit/Hasm.Infrastructure.Tests/Recurring/Master2RecurringDraftAdapterTests.cs`

**M2-REC-02** (production) - Carry the cycle identity into the draft idempotency contract; replay and conflict outcomes.
- Source/dependency: RecurringDocumentRequest.IdempotencyKey; CommercialDocumentService.CreateAsync unique key (doc_type, created_by, idempotency_key) with payload hash; SRS 21.7. Depends on: M2-REC-01b.
- Acceptance: The request IdempotencyKey is passed unchanged as the draft idempotency key; replay with the same payload returns the existing draft id as success; replay with a changed payload is a conflict that fails the cycle (never a second draft). The snapshot-hash durability (N-2) is NOT part of this slice and stays fail-closed: no storage is added. Tests in the adapter test class (new methods in the file of M2-REC-01b); safe mutation proof (key rewritten per attempt is caught).
- Allowed files: `src/backend/Hasm.Infrastructure/Recurring/Master2RecurringDraftAdapter.cs`, `tests/unit/Hasm.Infrastructure.Tests/Recurring/Master2RecurringDraftAdapterTests.cs`

**M2-REC-04R** (production) - Derived recurring alert projection from durable run-ledger facts (D-673; replaces the blocked M2-REC-04).
- Source/dependency: D-673 (derived Inbox projection, no new table, no durable once-per-key claim); RecurringRunView/RecurringRunStatus (Claimed, Produced, Failed); RecurringAlertBuilder (pure, existing); IRecurringRunStore.ListAsync. Depends on: base only. Blocker/open item: Inbox source key and durable once-per-key delivery stay OPEN (Cloud/Codex, N-10a); not claimed.
- Acceptance: A read-only projection that derives `RecurringAlert` values (existing builder, existing DedupKey) from ledger rows: a Failed row gives Failed, or RetryExhausted once `Attempt` reaches the policy `MaxAttempts`; a Claimed row older than the policy stale-claim span (`ClaimedAtUtc`) gives StaleClaimExpired; Produced rows give none. Company-bound, paged with a hard cap, refused (never clamped) above it; alerts that cannot be derived from durable facts (transient, awaiting approval) are NOT claimed and are listed in the result as `not_derivable`. No write, no table, no delivery channel, no Inbox type (the Inbox mapping is Cloud/Codex, N-10a). Unit tests with the in-memory run store; safe mutation proof.
- Allowed files: `src/backend/Hasm.Infrastructure/Recurring/Master2RecurringAlertProjection.cs`, `tests/unit/Hasm.Infrastructure.Tests/Recurring/Master2RecurringAlertProjectionTests.cs`

**M2-REC-05** (verification) - Real scheduler-to-draft lifecycle on PostgreSQL in a controlled non-posting composition.
- Source/dependency: RecurringScheduler, RecurringRunEngine, RecurringRunLedgerStore (0073), SqlRecurringTemplateStore (delivered A1), the M2-REC-01a/01b/02 adapter, real CommercialDocumentService on the installed 0028 schema, a test-only registration of one commercial type and test-only payload/actor seams declared in the test file. Depends on: M2-REC-01a, M2-REC-01b, M2-REC-02.
- Acceptance: Actual draft rows through the real service; pause, skip, retry, catch-up; failure then retry leaves exactly one draft per cycle; no ledger, stock or counter row changes; class-exact expected count counted from source, strict TRX gate, zero skipped.
- Allowed files: `tests/integration/Hasm.Database.IntegrationTests/Recurring/Master2RecurringLifecyclePgTests.cs`

**M2-REC-06** (verification) - Restart and cross-company replay isolation on real stores.
- Source/dependency: M2-REC-05 composition; N-2/N-3 contract of the base (ReplaceAsync under the template lock; fail-closed DurableRecurringSnapshotRegistry). Depends on: M2-REC-05. Blocker/open item: Durable snapshot (N-2) is absent: the test asserts the fail-closed refusal, not a durable guarantee.
- Acceptance: A fresh service instance after a simulated restart resolves the same draft through the idempotency key; a replay whose snapshot cannot be proven is refused (never silently rebuilt); company A never observes company B templates, runs or drafts; a failure rolls back with no partial draft.
- Allowed files: `tests/integration/Hasm.Database.IntegrationTests/Recurring/Master2RecurringRestartIsolationPgTests.cs`

**M2-REC-07** (verification) - Derived alert projection on the real run ledger.
- Source/dependency: M2-REC-04R; RecurringRunLedgerStore on the installed 0073 table; controlled clock. Depends on: M2-REC-04R.
- Acceptance: Failed and stale-claimed rows written through the real ledger produce exactly the expected alerts and DedupKeys; Produced rows produce none; company B rows never appear in company A; projection performs no write (row counts and checksums unchanged).
- Allowed files: `tests/integration/Hasm.Database.IntegrationTests/Recurring/Master2RecurringAlertProjectionPgTests.cs`

### P-RPT - Report designer: persisted authorization, export and atomic-import proof on the real store

**M2-RPT-05** (verification) - Persisted report authorization and export on the real SqlReportDesignStore.
- Source/dependency: SqlReportDesignStore (0077, Cloud-owned, read only), ReportDesignService, MasterReportExportService, ReportExportServiceExporter, real ReportProducerRegistry producers where constructible from existing test fixtures (otherwise a labelled test producer and a NEEDS row; a fake producer is never counted as real). Depends on: base only. Blocker/open item: Designer audit event ids 1114..1117 are unallocated: audit rows of design changes are not asserted (N-14 request).
- Acceptance: Hidden, foreign-company, disabled and unshared designs refuse BEFORE any producer read (read counter); exported CSV/XLSX/PDF bytes come from the single authorized run output (typed amounts, bilingual labels, formula-injection neutralised in cells); company A never sees company B rows; exact class count recorded.
- Allowed files: `tests/integration/Hasm.Database.IntegrationTests/Reporting/Master2ReportDesignerAuthorizationPgTests.cs`

**M2-RPT-06** (verification) - Real package tamper, concurrent version and atomic-import workflow on PostgreSQL.
- Source/dependency: MasterReportPortableService (A8 atomic disabled import, delivered), SqlReportDesignStore (0077 triggers and constraints), ReportDesignPackage. Depends on: base only.
- Acceptance: A corrupted or tampered package changes no row; two concurrent version additions with the same expected revision: exactly one wins, the loser is a stale-revision conflict with no partial header/version write; importing the same package twice creates two private DISABLED designs with distinct ids in ONE store call; cancellation leaves no partial write. A defect found here is corrected in the defect-contingent file `MasterReportPortableService.cs` or, if it is in a Cloud-owned store, written as a Cloud request.
- Allowed files: `tests/integration/Hasm.Database.IntegrationTests/Reporting/Master2ReportDesignerPackagePgTests.cs`

Defect-contingent existing file(s) (listed in `edit_existing`; edit ONLY to fix a defect that a PostgreSQL class of this phase proves in a Local-authored file, with the failing test named in `PROGRESS.md`; a defect in a Cloud-owned file is a REQUEST): `src/backend/Hasm.Infrastructure/Reporting/Designer/MasterReportPortableService.cs`. This phase has NO planned production slice: no genuine eligible production work remains for it (see `docs/local-worker/next-c/TASK-LIST.md`); the path keeps the phase admissible without inventing work.

### P-RES - Inventory reservations: real availability composition and warehouse protection boundary proof

**M2-RES-05** (verification) - Real minimum, balance and availability composition on PostgreSQL.
- Source/dependency: MasterReservationReadModel over the real SqlReservationStore, the Part B Master2ReservationMinimumAdapter over the real MinStockService, real minimum-stock rows and stock balances (0078 plus existing stock tables). Depends on: base only (Part B adapter delivered).
- Acceptance: Two companies and two warehouses; availability = physical minus reserved from one store read; R1 violation and inconsistent totals are reported, never hidden; unauthorized warehouses are dropped before any read; low-stock flag judged on physical on-hand; zero unauthorized reads; a missing minimum reads null, never zero.
- Allowed files: `tests/integration/Hasm.Database.IntegrationTests/Reservations/Master2ReservationAvailabilityPgTests.cs`

**M2-RES-06** (verification) - Warehouse lifecycle and expiry boundary regression on real stores.
- Source/dependency: Part B Master2ReservationWarehouseGuard, ReservationService expiry housekeeping, real SqlReservationStore, controlled clock; D-672 (expiry writes no audit event). Depends on: M2-RES-05 (shared fixture pattern).
- Acceptance: A reservation one tick before expiry blocks deactivation and one tick after does not; a refusal performs no release or reversal side effect (row counts unchanged); the guard and the expiry planner agree at the boundary instant; a store failure refuses (fail closed).
- Allowed files: `tests/integration/Hasm.Database.IntegrationTests/Reservations/Master2ReservationWarehouseBoundaryPgTests.cs`

Defect-contingent existing file(s) (listed in `edit_existing`; edit ONLY to fix a defect that a PostgreSQL class of this phase proves in a Local-authored file, with the failing test named in `PROGRESS.md`; a defect in a Cloud-owned file is a REQUEST): `src/backend/Hasm.Infrastructure/Inventory/Reservations/Master2ReservationMinimumAdapter.cs`, `src/backend/Hasm.Infrastructure/Inventory/Reservations/Master2ReservationWarehouseGuard.cs`. This phase has NO planned production slice: no genuine eligible production work remains for it (see `docs/local-worker/next-c/TASK-LIST.md`); the path keeps the phase admissible without inventing work.

### P-FXS - Foreign currency: real confirmed-rate source and period-end preflight composition proof

**M2-FXS-05** (verification) - Real confirmed-rate source and period-end preflight composition on the installed 0081 rows.
- Source/dependency: SqlFxRateSourceStore (0081), MasterFxClosingRateReadService, MasterFxClassificationService, Part B Master2FxPeriodEndPreflight, the actor-authority seam as a test double declared in the test file. Depends on: base only (Part B preflight delivered). Blocker/open item: Per-open-item carried base (OA-23) stays undecided: positions come from test values, never from the ledger.
- Acceptance: Estimated, missing, unconfirmed, unclassified and wrong-company rates fail BEFORE any calculator runs and no earlier or later date is substituted; exact confirmed rows pass; per-position isolation and typed rounding_residual separation hold with `fx_residual_treatment_not_decided` on the report; no write to any table; exact class count recorded.
- Allowed files: `tests/integration/Hasm.Database.IntegrationTests/FxRates/Master2FxRateCompositionPgTests.cs`

Defect-contingent existing file(s) (listed in `edit_existing`; edit ONLY to fix a defect that a PostgreSQL class of this phase proves in a Local-authored file, with the failing test named in `PROGRESS.md`; a defect in a Cloud-owned file is a REQUEST): `src/backend/Hasm.Infrastructure/Ledger/FxRates/Master2FxPeriodEndPreflight.cs`. This phase has NO planned production slice: no genuine eligible production work remains for it (see `docs/local-worker/next-c/TASK-LIST.md`); the path keeps the phase admissible without inventing work.

### P-PUR - Purchasing: GRNI read source, purchase-return facts snapshot and real-store proof

**M2-PUR-01a** (production) - GRNI ledger balance and pending purchase-entry reader (read only, no raw SQL).
- Source/dependency: MasterGrniReadService.cs (GrniReadFacts: LedgerBalanceCreditPositive, PendingPurchaseAccountingEntries); PurchasePostingAccounts (GRNI account identity, read only); the company-scoped read `LedgerReportService.TrialBalanceAsync(companyId, ReportScope, includeZero)` (no user argument; verified present on the base); PurchasingNoPostingScanTests ForbiddenTokens. Depends on: base only. Blocker/open item: Pending purchase accounting entries: no authoritative read is known while D-214 gates are closed; that fact stays a NEEDS row and the adapter refuses unless the lead supplies the source.
- Acceptance: The base-currency GRNI ledger balance (credit positive) of the configured GRNI account read through the existing company-scoped trial-balance read (injected as a delegate; NO Npgsql, INSERT INTO, journal or posting token may appear in any new Purchasing file: the protected scan test would fail). The count of pending purchase accounting entries is read only if an authoritative read exists on the base; otherwise the adapter refuses with `grni_pending_entries_unknown` and ONE NEEDS row (never zero). An absent GRNI account identity or a refused read refuses with a stable code (no grant is added, never a zero). No write, no inference of tax or liability. Unit tests on a fake row source plus the PostgreSQL proof in M2-PUR-07; safe mutation proof (sign inversion, zero substitution).
- Allowed files: `src/backend/Hasm.Infrastructure/Purchasing/Master2GrniLedgerFactsReader.cs`, `tests/unit/Hasm.Infrastructure.Tests/Purchasing/Master2GrniLedgerFactsReaderTests.cs`

**M2-PUR-01b** (production) - IGrniReadSource adapter composing receipt, clearing-register and ledger facts into one consistent read.
- Source/dependency: MasterGrniReadService.cs (IGrniReadSource, GrniReadFacts, GrniReceiptLine); SqlSupplierInvoiceClearingReader / IClearingFactsReader (0076); ReceiptValuationDerivation; M2-PUR-01a. Depends on: M2-PUR-01a.
- Acceptance: One read per company on ONE connection and transaction: receipt lines with retained valuation, cleared and returned quantities and amounts from the register, plus the M2-PUR-01a facts; a fact with no authoritative reader refuses (never zero, never inferred). Company-bound; read only. Unit tests with fakes; safe mutation proof.
- Allowed files: `src/backend/Hasm.Infrastructure/Purchasing/Master2GrniReadAdapter.cs`, `tests/unit/Hasm.Infrastructure.Tests/Purchasing/Master2GrniReadAdapterTests.cs`

**M2-PUR-03** (production) - Original receipt or direct-invoice line facts loader (prefetch).
- Source/dependency: MasterPurchaseReturnApplication.cs: IPurchaseReturnFactsSource is SYNCHRONOUS and is not edited; PurchaseReturnOriginal; PurchaseDocumentService; DirectSupplierInvoice. Depends on: base only.
- Acceptance: Source type, supplier, currency, quantity, retained valuation, expected tax and linkage are read ASYNCHRONOUSLY from recorded rows of the company into a value object, through existing services and the allow-listed `SqlSupplierInvoiceClearingReader` (caller-supplied connection) for receipt lines and `PurchaseDocumentService`/`DirectSupplierInvoice` for direct invoices; no new raw SQL (a need for it is a Cloud allow-list request, R-M2-04); an unknown or other-company document yields null (indistinguishable); a missing source refuses. No sync-over-async blocking anywhere.
- Allowed files: `src/backend/Hasm.Infrastructure/Purchasing/Master2PurchaseReturnOriginalLoader.cs`, `tests/unit/Hasm.Infrastructure.Tests/Purchasing/Master2PurchaseReturnOriginalLoaderTests.cs`

**M2-PUR-04** (production) - Cumulative returned and invoiced quantities from the approved lineage (prefetch).
- Source/dependency: PurchaseReturnLineage.cs, document links and purchase lineage rows of the installed schema. Depends on: base only.
- Acceptance: Cumulative figures come only from authoritative linked rows within the company; no new link kind and no synthetic balance; stale or absent lineage refuses; partial then final return figures are reproducible from stored rows.
- Allowed files: `src/backend/Hasm.Infrastructure/Purchasing/Master2PurchaseReturnLineageLoader.cs`, `tests/unit/Hasm.Infrastructure.Tests/Purchasing/Master2PurchaseReturnLineageLoaderTests.cs`

**M2-PUR-06** (production) - Period-open fact for the return date from the company fiscal calendar (prefetch).
- Source/dependency: FiscalCalendarService (existing, read only). Depends on: base only.
- Acceptance: The period-open flag for the return date is read once; a date outside any period or in a closed period reads as NOT open; statutory/tax confirmation and posting gates stay closed and unchanged.
- Allowed files: `src/backend/Hasm.Infrastructure/Purchasing/Master2PurchaseReturnPeriodReader.cs`, `tests/unit/Hasm.Infrastructure.Tests/Purchasing/Master2PurchaseReturnPeriodReaderTests.cs`

**M2-PUR-09** (production) - Immutable snapshot implementing the synchronous IPurchaseReturnFactsSource.
- Source/dependency: M2-PUR-03/04/06 loaders; the port is a Master1 file and is not edited. Depends on: M2-PUR-03, M2-PUR-04, M2-PUR-06. Blocker/open item: Engine issue cost (M2-PUR-05) is BLOCKED: no costing read capability; Cloud owns the costing engine.
- Acceptance: An immutable snapshot object built from the three loaders implements `ReadOriginal`, `IsPeriodOpen` and answers `ReadEngineIssueCost` with null (no read-only issue-cost capability exists: M2-PUR-05 stays BLOCKED, so the application refuses `cost_unprovable`); any loader refusal makes the whole snapshot refuse; no cache beyond the object. Unit tests incl. the end-to-end refusal through `MasterPurchaseReturnApplication`.
- Allowed files: `src/backend/Hasm.Infrastructure/Purchasing/Master2PurchaseReturnFactsSnapshot.cs`, `tests/unit/Hasm.Infrastructure.Tests/Purchasing/Master2PurchaseReturnFactsSnapshotTests.cs`

**M2-PUR-07** (verification) - Actual receipt-to-clearing-to-GRNI regression on PostgreSQL.
- Source/dependency: M2-PUR-01a/01b adapter, real SqlSupplierInvoiceClearingReader/Writer (0076), MasterGrniReadService. Depends on: M2-PUR-01a, M2-PUR-01b.
- Acceptance: Open-item identity, partial and failed clearing, company and supplier isolation; the register totals equal the stored facts; the GRNI ledger balance and pending-entry count equal stored rows; no duplicate effect, no stock or ledger mutation, no posting.
- Allowed files: `tests/integration/Hasm.Database.IntegrationTests/Purchasing/Master2GrniClearingCompositionPgTests.cs`

**M2-PUR-08** (verification) - Actual return-fact and lineage regression on PostgreSQL.
- Source/dependency: M2-PUR-09 snapshot, MasterPurchaseReturnApplication. Depends on: M2-PUR-09.
- Acceptance: Direct and separate source facts, partial and final returned amounts, stale or absent lineage, closed period; a refusal or an accepted plan mutates no stock, ledger or counter row; the engine-cost refusal is asserted, not bypassed.
- Allowed files: `tests/integration/Hasm.Database.IntegrationTests/Purchasing/Master2PurchaseReturnFactsPgTests.cs`

### P-SAL - Sales: real draft and quotation adapters with workflow and sealed-return proof

**M2-SAL-01** (production) - ISalesDraftPort over CommercialDocumentService.CreateAsync.
- Source/dependency: MasterSalesDraftWorkflow.cs (ISalesDraftPort); CommercialDocumentService.CreateAsync (server pricing at submit). Depends on: base only.
- Acceptance: Draft only; unregistered or unsupported types refuse with the service result; no quotation price copied; no approval, posting or effect activation; the result is the service result unchanged. Unit tests with a fake of the service boundary; safe mutation proof.
- Allowed files: `src/backend/Hasm.Infrastructure/Sales/Master2SalesDraftAdapter.cs`, `tests/unit/Hasm.Infrastructure.Tests/Sales/Master2SalesDraftAdapterTests.cs`

**M2-SAL-02** (production) - IQuotationReader with authoritative company, branch and approval facts.
- Source/dependency: IQuotationReader, QuotationFact, CommercialDocumentService.GetAsync (company-scoped); no SealedQuoteReader use in this file (Cloud guard). Depends on: base only.
- Acceptance: Status, number, customer, branch, currency and lines are read from the stored quotation; unknown, other-company and out-of-branch quotations all answer null (no existence oracle); the caller never supplies an approval fact. Unit tests; safe mutation proof (existence leak caught).
- Allowed files: `src/backend/Hasm.Infrastructure/Sales/Master2QuotationReader.cs`, `tests/unit/Hasm.Infrastructure.Tests/Sales/Master2QuotationReaderTests.cs`

**M2-SAL-07** (verification) - Real quotation, order and fulfilment workflow regression on PostgreSQL.
- Source/dependency: M2-SAL-01/02, MasterSalesDraftWorkflow, MasterSalesFulfilmentService with the Cloud SalesFulfilmentReaderAdapter (read only), real services with a controlled test-only type registration. Depends on: M2-SAL-01, M2-SAL-02.
- Acceptance: Actual draft plus source and links; unknown or foreign source refuses; fulfilment progress equals stored links; no stock, ledger or counter side effect.
- Allowed files: `tests/integration/Hasm.Database.IntegrationTests/Sales/Master2SalesWorkflowPgTests.cs`

**M2-SAL-08** (verification) - Sealed first-return facts regression on PostgreSQL (narrowed).
- Source/dependency: Cloud SalesReturnFactsSource / SalesReturnFactsLoader / SalesReturnSnapshotMapper (read only), MasterSalesReturnApplication. Depends on: base only. Blocker/open item: M2-SAL-05 remainder BLOCKED (N8 open items 1-2); expired-return policy is an owner question.
- Acceptance: Real approved read facts and sealed snapshot for a FIRST return; null on earlier returns or unsealed snapshots (the application refuses `sales_return_cost_not_provable`); a stale concurrent modification of the original is refused; no stock or ledger mutation. Repeated-return sums and tracked identities stay BLOCKED (no lineage while D-214 is closed; earlier-return amounts stored nowhere): asserted as refusals only.
- Allowed files: `tests/integration/Hasm.Database.IntegrationTests/Sales/Master2SalesReturnSealedPgTests.cs`

### P-QA - Cross-module real PostgreSQL invariants over the new adapter compositions (new invariant classes only)

**M2-QA-01** (verification) - Cross-company non-disclosure across the new application adapters.
- Source/dependency: SRS 19; RELEASE1-ACCEPTANCE C; all M2 adapters. Depends on: Stage 1 and 2.
- Acceptance: Company A and B with identical and foreign ids: scoped requests reveal neither content nor existence; no unauthorized write.
- Allowed files: `tests/integration/Hasm.Database.IntegrationTests/Invariants/Master2CompanyIsolationInvariantTests.cs`

**M2-QA-02** (verification) - Read-only and non-posting invariant across recurring, report, reservation, FX, purchase and sales preparation.
- Source/dependency: SRS 19, 21.1; D-214 gates closed. Depends on: Stage 1 and 2.
- Acceptance: Row counts and checksums of ledger, stock, counter and posting tables are identical before and after refused and pure operations; real database, no invented effect.
- Allowed files: `tests/integration/Hasm.Database.IntegrationTests/Invariants/Master2NonPostingInvariantTests.cs`

**M2-QA-03** (verification) - Concurrent retry and idempotent draft creation across the recurring and sales draft adapters.
- Source/dependency: SRS 21.7; M2-REC-01b/02, M2-SAL-01. Depends on: M2-REC-02, M2-SAL-01.
- Acceptance: Two service instances with the real unique key: replay returns the existing draft or the approved refusal; exactly one draft per identity; no duplicate effect.
- Allowed files: `tests/integration/Hasm.Database.IntegrationTests/Invariants/Master2IdempotentDraftInvariantTests.cs`

**M2-QA-04** (verification) - Transaction rollback and cancellation across composed read and write operations.
- Source/dependency: SRS 19; actual permitted write boundaries only. Depends on: Stage 2.
- Acceptance: Failure injected through a test wrapper at the real write boundary leaves no partial data and no partial audit; cancellation likewise; no fault code in product files.
- Allowed files: `tests/integration/Hasm.Database.IntegrationTests/Invariants/Master2RollbackCancellationInvariantTests.cs`

**M2-QA-05** (verification) - Runtime role and privilege isolation for the new adapters.
- Source/dependency: Existing runtime privilege tests as pattern (StockReservationRuntimePrivilegesTests); no grant is added. Depends on: Stage 1 and 2.
- Acceptance: Using the actual runtime role on the disposable database the adapters read what they are entitled to and forbidden reads/writes fail; no grant, dictionary or privilege file is modified; a missing SELECT is a NEEDS row, never a grant.
- Allowed files: `tests/integration/Hasm.Database.IntegrationTests/Invariants/Master2RuntimeRoleInvariantTests.cs`

**M2-QA-06** (verification) - Financial and quantity consistency across persisted facts.
- Source/dependency: M2-PUR-01a/01b/09, M2-SAL-07/08. Depends on: M2-PUR-07, M2-PUR-08, M2-SAL-07, M2-SAL-08.
- Acceptance: Receipt, clearing and GRNI quantities and amounts, and sales fulfilment and return quantities, equal the authoritative stored facts; no synthetic accounting entry is created.
- Allowed files: `tests/integration/Hasm.Database.IntegrationTests/Invariants/Master2PersistedFactConsistencyInvariantTests.cs`

**M2-QA-07** (verification) - Artifact, export and audit redaction regression.
- Source/dependency: M2-RPT-05, report export contract, audit redaction rules. Depends on: M2-RPT-05.
- Acceptance: Real designer output with malicious cells and secret-like metadata: the produced CSV/XLSX/PDF artifacts and the audit rows that exist (not source strings) contain no formula injection and no secret.
- Allowed files: `tests/integration/Hasm.Database.IntegrationTests/Invariants/Master2ArtifactRedactionInvariantTests.cs`

**M2-QA-08** (evidence) - Whole-package strict test evidence, mutation ledger and Cloud request set (evidence task, no source file).
- Source/dependency: Section 7 evidence rules; docs/evidence/lb-next/**. Depends on: all other slices.
- Acceptance: Every new class discovered, executed counts equal expected, zero skipped; the per-slice mutation proofs recorded; the full unit project run ONCE at the end; the registry count request R-M2-03 written for Cloud; no registry or workflow edit by Local.
- Allowed files: none (evidence under `docs/evidence/lb-next/**` only)

### Reconciled out of this package (do not implement)

- ALREADY DELIVERED (prove, do not duplicate): M2-RPT-01..04, M2-RES-01..04 (RES-01/03 by Part B), M2-FXS-02, M2-FXS-03 (Part B), M2-FXS-04, M2-PUR-02, M2-SAL-03, M2-SAL-04 (Cloud adapters), M2-SAL-06.
- BLOCKED on an exact dependency (stay fail-closed; one NEEDS row only if touched): M2-REC-04 as originally specified (no Inbox source key; replaced by the derived projection M2-REC-04R per D-673), M2-FXS-01 and M2-FXS-06 (no authoritative per-open-item carried rate and base, OA-23 undecided), M2-PUR-05 (no read-only engine issue-cost capability), M2-SAL-05 remainder (no sales-document-to-stock-posting lineage while D-214 is closed; earlier-return amounts stored nowhere).
- CLOUD-OWNED: M2-REC-03 (submit-into-approval composition on the protected approval path), the designer audit adapter (event ids 1114..1117 unallocated), all DI/route wiring.

## 5. Budget checkpoints (ESTIMATES, NOT ENFORCEABLE LIMITS)

- Owner planning target USD 13-15 (remaining promotional balance about USD 17.55); the preparation estimate is higher (about USD 15-21, central about 17), so the owner may stop Local at S1/S2 or at any slice boundary; the honest range and the open uncertainty are in `docs/local-worker/next-c/COST-ESTIMATE.md`. Local cannot see its own spend: only the owner console shows it. The ONLY real controls are the size of the admission and the owner's manual stop at a boundary. Estimates are never limits and are never a reason to skip an acceptance item.
- **S1 (MANDATORY, manual):** after Stage 1 is complete (all 13 Stage 1 slices committed, full unit project run once and recorded) AND the first PostgreSQL class of Stage 2 (M2-RPT-05, which needs no Stage 1 component) has been run through the strict gate: write the S1 handover (`STATE.md`, `PROGRESS.md`, `METRICS.md`, per-slice status, the measured cost of one PostgreSQL class as far as the console shows it) and WAIT for the owner's go. Rationale: the PostgreSQL fixture cost is the one real uncertainty and a decision with real data is possible here.
- **S2 (ADVISORY, no wait):** after Stage 2 (12 PostgreSQL slices): write the S2 handover and continue to Stage 3 unless the owner has sent a message. A recorded N-row for a BLOCKED slice never stops the package (section 6).
- **FINAL:** after M2-QA-08: `FINAL.md` with TWO acceptance tables (package slices; the older MASTER-01/Part B items are history), exact totals, the Cloud request set, and a statement that MASTER-02 is complete only for the slices listed as DONE here; the reconciled-out items stay listed as BLOCKED or CLOUD-OWNED, never as done.
- Minimize discovery: read each file once, reuse `docs/evidence/lb-next-b3/` (ledger of previous deliveries), run targeted tests per slice and the full `Hasm.Infrastructure.Tests` project once at the end; no re-planning documents.

## 6. WAITING_DEPENDENCIES and blocked-slice continuation

- A slice whose dependency is missing or whose source is open is marked PENDING or BLOCKED in `PROGRESS.md` with ONE N-row (`| N-n | exact blocker | evidence path | Cloud or Owner | next action |` in `NEEDS.md`) and Local CONTINUES with every slice that does not depend on it. Blocked work never stops independent work and never shrinks an acceptance item.
- `STATE.md` has ONE row per phase using the runtime vocabulary; a phase is terminal only when ALL its slices are evidenced. A phase with a blocked slice is `BLOCKED-PARTIAL` and its third cell must cite the N-row(s) that exist in `NEEDS.md`; the launcher then reports WAITING (external blockers recorded) instead of COMPLETE and resumes when the owner signals. Do not mark a phase terminal to avoid waiting; do not leave a phase `IN-PROGRESS` or `NOT-STARTED` at a stop (the structural check refuses it).
- Dependencies named per slice (section 4): PENDING-CLOUD means a Cloud-owned component is absent on the base (for example no `SqlReservationStore`), then only that slice waits. `FINAL.md` and `METRICS.md` must exist and be non-empty at every stop.

## 7. Evidence and completion

- Layout (all NEW files under `docs/evidence/lb-next/`): `STATE.md`, `NEEDS.md`, `PLAN.md`, `PROGRESS.md`, `FINAL.md`, `METRICS.md`; per-phase directories `n1..n7` mapped to P-REC, P-RPT, P-RES, P-FXS, P-PUR, P-SAL, P-QA; requests under `docs/evidence/lb-next/requests/`. Update at every slice, truthfully.
- Every PostgreSQL class: exact filter command, expected count counted from source, executed count, skipped zero, label LOCAL EVIDENCE. Newly authored tests: verify discovery from source and record the expected count. Never claim real PostgreSQL for a fake, nor native or production validation.
- Commit through the existing mechanism after every verified slice; checkpoint and delivery are unchanged.

## 8. Ownership and Cloud requests

Cloud retains migrations (company 0083 and later, system 0049 and later, any snapshot persistence), protected changes, posting, DI/API wiring, permission, audit-event and notification contracts, the costing engine, security and accounting reviews, the expected-count registry, integration, activation and merge. Local writes these REQUEST files when reached: R-M2-01 payload source (PayloadRef to a commercial draft input) and actor identity of scheduled drafts; R-M2-02 wiring calls (recurring draft adapter and alert projection, GRNI and return adapters, sales draft and quotation adapters); R-M2-03 registry expected counts of every new PostgreSQL class; R-M2-04 any missing authoritative read (one NEEDS row each); N-14 designer audit event ids (a request, never allocated by Local); guard-test allow-list requests. CLOUD-OPS-1, CLOUD-NIGHT-FIN/DATA and the migration workstream stay Cloud-only; Codex-owned UI is untouched.

## 9. Reservation and handoff

Proposed exact path reservation: the `scope` of `LB-MASTER-02-FULL-ADMISSION.json` (50 entries: 49 exact `.cs` paths plus `docs/evidence/lb-next/**`; 11 new production files, 4 defect-contingent existing production files, 11 new unit test files, 19 new integration test files). The per-path owner table is `docs/local-worker/next-c/FILE-SCOPE.md`. The lead confirms no active overlap at the final pin; this file authorizes nothing by itself.

## 10. Current authorization evidence (facts, so no stale blocker is raised again)

Company migrations 0076-0082 are owner-authorized (package commit `fea4acd17e5ce3491285b5b8f19b549254639496`, stated by the lead) and present in the base; the registry file `.github/workflows/backend.yml` and the exact-head PostgreSQL validation of the launch base are in the status row `LB-MASTER-01-OWNER-SIDE-VALIDATION` of `docs/INTEGRATION-STATUS.md`. Owner decisions D-671, D-672, D-673 are in `docs/DECISIONS.md`. Wording such as "pre-authorization candidate" in older records is OBSOLETE. Raise a NEEDS row only if a migration the task needs is actually absent from your base. Still NOT authorized (fail-closed): company migrations 0083-0085, system migration 0049, any snapshot-persistence migration (N-2), the advisory-lock guard line, the D-214 posting gates, D-569, any activation or posting.

## 11. Input documents that must be on the base (no fetching, no remote access)

The lead places these EXACT paths in the final base (a documents-only commit on top of the reviewed code); if one is missing write ONE NEEDS row and continue with the slices that do not need it:
- `docs/evidence/lb-next-b3/**` (archived previous evidence; includes `m1b/FINAL-DISPOSITION.md`, `m1b/REQUEST-cloud-wiring.md`, `m2/PARTB.md`, `m2/S2-HANDOVER.md`, `NEEDS.md`)
- `docs/evidence/lbm-m1c2/N8.md`, `docs/evidence/lbm-n2n3/SPEC-atomic-replace-sql.md`, `docs/evidence/lbm-n2n3/SPEC-snapshot-registry-sql.md`
- `docs/review-records/lb-master-01-local-delivery-review-2026-12-16.md`, `docs/review-records/lb-master-01-phaseA-delta-review-2026-12-16.md`, `docs/review-records/lb-master-01-phaseB-delta-review-2026-12-16.md`
- `docs/local-worker/master-02/LB-MASTER-02-ASSIGNMENT.md`, `docs/local-worker/master-02/RECONCILIATION-M2.md` (history and reconciliation reasons)
- `docs/local-worker/next-c/TASK-LIST.md`, `docs/local-worker/next-c/BLOCKERS-AND-DEPENDENCIES.md`, `docs/local-worker/next-c/FILE-SCOPE.md`
