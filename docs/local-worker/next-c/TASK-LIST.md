# LB-MASTER-02-FULL task list (Cloud preparation, 2026-12-16)

Base for classification: `origin/local/lb-next` @ `3647f4ae752ea65f1c17d2a5bfafc4c6ad4941c5` (Part A and Part B delivered). Path prefixes: S = `src/backend/Hasm.Infrastructure/`, U = `tests/unit/Hasm.Infrastructure.Tests/`, I = `tests/integration/Hasm.Database.IntegrationTests/`. Weight S/M/L = estimated cost class (see COST-ESTIMATE.md).

## COUNTS

- Total slices: **33** = production **13** + verification **19** + evidence **1** (M2-REC-00 added by the lead: A1 runtime-role correction, finding H-1 of the independent S1 review; first slice of Stage 1).
- Production components: 12 slices in 11 new files (M2-REC-02 edits the file of M2-REC-01b). By phase: P-REC 4, P-PUR 6, P-SAL 2; P-RPT, P-RES, P-FXS 0.
- Verification: 19 slices; 12 of them are PostgreSQL compositions over real services and stores (REC-05/06/07, RPT-05/06, RES-05/06, FXS-05, PUR-07/08, SAL-07/08) and 7 are cross-module invariant classes (QA-01..07). No slice is a text correction; no slice is a fake-only test.
- Per phase: P-REC 7, P-RPT 2, P-RES 2, P-FXS 1, P-PUR 8, P-SAL 4, P-QA 8.
- Files: 49 exact `.cs` paths (45 prepared + 4 existing A1 store/test files for M2-REC-00) (11 new production, 11 new unit test, 19 new integration test, 4 defect-contingent existing production files) plus `docs/evidence/lb-next/**`.
- Honest limit: the owner target of 30-45 slices is reached (32) only because three components are split along REAL file/source boundaries (REC-01a/01b, PUR-01a/01b, PUR-03/04/06/09). The owner expectation of MOSTLY production is NOT reachable: after Part A and Part B only 12 genuine eligible production components remain inside the six admitted module prefixes (see BLOCKERS-AND-DEPENDENCIES.md, section 5). Nothing was added as filler.

## Slices

| id | phase | type | deliverable | exact files | depends on | blocker / open item | weight |
|---|---|---|---|---|---|---|---|
| M2-REC-01a | P-REC | production | Typed draft-input and actor seams with fail-closed defaults for scheduled drafts | `S:Recurring/Master2RecurringDraftSeams.cs`<br>`U:Recurring/Master2RecurringDraftSeamsTests.cs` | base only | R-M2-01 payload source and actor identity stay Cloud decisions: the defaults stay fail-closed | S |
| M2-REC-01b | P-REC | production | IRecurringDraftPort adapter over the existing server draft-creation path | `S:Recurring/Master2RecurringDraftAdapter.cs`<br>`U:Recurring/Master2RecurringDraftAdapterTests.cs` | M2-REC-01a | - | M |
| M2-REC-02 | P-REC | production | Carry the cycle identity into the draft idempotency contract; replay and conflict outcomes | `S:Recurring/Master2RecurringDraftAdapter.cs`<br>`U:Recurring/Master2RecurringDraftAdapterTests.cs` | M2-REC-01b | - | S |
| M2-REC-04R | P-REC | production | Derived recurring alert projection from durable run-ledger facts (D-673; replaces the blocked M2-REC-04) | `S:Recurring/Master2RecurringAlertProjection.cs`<br>`U:Recurring/Master2RecurringAlertProjectionTests.cs` | base only | Inbox source key and durable once-per-key delivery stay OPEN (Cloud/Codex, N-10a); not claimed | M |
| M2-REC-05 | P-REC | verification | Real scheduler-to-draft lifecycle on PostgreSQL in a controlled non-posting composition | `I:Recurring/Master2RecurringLifecyclePgTests.cs` | M2-REC-01a, M2-REC-01b, M2-REC-02 | - | L |
| M2-REC-06 | P-REC | verification | Restart and cross-company replay isolation on real stores | `I:Recurring/Master2RecurringRestartIsolationPgTests.cs` | M2-REC-05 | Durable snapshot (N-2) is absent: the test asserts the fail-closed refusal, not a durable guarantee | M |
| M2-REC-07 | P-REC | verification | Derived alert projection on the real run ledger | `I:Recurring/Master2RecurringAlertProjectionPgTests.cs` | M2-REC-04R | - | M |
| M2-RPT-05 | P-RPT | verification | Persisted report authorization and export on the real SqlReportDesignStore | `I:Reporting/Master2ReportDesignerAuthorizationPgTests.cs` | base only | Designer audit event ids 1114..1117 are unallocated: audit rows of design changes are not asserted (N-14 request) | L |
| M2-RPT-06 | P-RPT | verification | Real package tamper, concurrent version and atomic-import workflow on PostgreSQL | `I:Reporting/Master2ReportDesignerPackagePgTests.cs` | base only | - | M |
| M2-RES-05 | P-RES | verification | Real minimum, balance and availability composition on PostgreSQL | `I:Reservations/Master2ReservationAvailabilityPgTests.cs` | base only (Part B adapter delivered) | - | M |
| M2-RES-06 | P-RES | verification | Warehouse lifecycle and expiry boundary regression on real stores | `I:Reservations/Master2ReservationWarehouseBoundaryPgTests.cs` | M2-RES-05 (shared fixture pattern) | - | M |
| M2-FXS-05 | P-FXS | verification | Real confirmed-rate source and period-end preflight composition on the installed 0081 rows | `I:FxRates/Master2FxRateCompositionPgTests.cs` | base only (Part B preflight delivered) | Per-open-item carried base (OA-23) stays undecided: positions come from test values, never from the ledger | M |
| M2-PUR-01a | P-PUR | production | GRNI ledger balance and pending purchase-entry reader (read only, no raw SQL) | `S:Purchasing/Master2GrniLedgerFactsReader.cs`<br>`U:Purchasing/Master2GrniLedgerFactsReaderTests.cs` | base only | Pending purchase accounting entries: no authoritative read is known while D-214 gates are closed; that fact stays a NEEDS row and the adapter refuses unless the lead supplies the source | L |
| M2-PUR-01b | P-PUR | production | IGrniReadSource adapter composing receipt, clearing-register and ledger facts into one consistent read | `S:Purchasing/Master2GrniReadAdapter.cs`<br>`U:Purchasing/Master2GrniReadAdapterTests.cs` | M2-PUR-01a | - | M |
| M2-PUR-03 | P-PUR | production | Original receipt or direct-invoice line facts loader (prefetch) | `S:Purchasing/Master2PurchaseReturnOriginalLoader.cs`<br>`U:Purchasing/Master2PurchaseReturnOriginalLoaderTests.cs` | base only | - | M |
| M2-PUR-04 | P-PUR | production | Cumulative returned and invoiced quantities from the approved lineage (prefetch) | `S:Purchasing/Master2PurchaseReturnLineageLoader.cs`<br>`U:Purchasing/Master2PurchaseReturnLineageLoaderTests.cs` | base only | - | M |
| M2-PUR-06 | P-PUR | production | Period-open fact for the return date from the company fiscal calendar (prefetch) | `S:Purchasing/Master2PurchaseReturnPeriodReader.cs`<br>`U:Purchasing/Master2PurchaseReturnPeriodReaderTests.cs` | base only | - | S |
| M2-PUR-09 | P-PUR | production | Immutable snapshot implementing the synchronous IPurchaseReturnFactsSource | `S:Purchasing/Master2PurchaseReturnFactsSnapshot.cs`<br>`U:Purchasing/Master2PurchaseReturnFactsSnapshotTests.cs` | M2-PUR-03, M2-PUR-04, M2-PUR-06 | Engine issue cost (M2-PUR-05) is BLOCKED: no costing read capability; Cloud owns the costing engine | M |
| M2-PUR-07 | P-PUR | verification | Actual receipt-to-clearing-to-GRNI regression on PostgreSQL | `I:Purchasing/Master2GrniClearingCompositionPgTests.cs` | M2-PUR-01a, M2-PUR-01b | - | L |
| M2-PUR-08 | P-PUR | verification | Actual return-fact and lineage regression on PostgreSQL | `I:Purchasing/Master2PurchaseReturnFactsPgTests.cs` | M2-PUR-09 | - | M |
| M2-SAL-01 | P-SAL | production | ISalesDraftPort over CommercialDocumentService.CreateAsync | `S:Sales/Master2SalesDraftAdapter.cs`<br>`U:Sales/Master2SalesDraftAdapterTests.cs` | base only | - | S |
| M2-SAL-02 | P-SAL | production | IQuotationReader with authoritative company, branch and approval facts | `S:Sales/Master2QuotationReader.cs`<br>`U:Sales/Master2QuotationReaderTests.cs` | base only | - | S |
| M2-SAL-07 | P-SAL | verification | Real quotation, order and fulfilment workflow regression on PostgreSQL | `I:Sales/Master2SalesWorkflowPgTests.cs` | M2-SAL-01, M2-SAL-02 | - | L |
| M2-SAL-08 | P-SAL | verification | Sealed first-return facts regression on PostgreSQL (narrowed) | `I:Sales/Master2SalesReturnSealedPgTests.cs` | base only | M2-SAL-05 remainder BLOCKED (N8 open items 1-2); expired-return policy is an owner question | M |
| M2-QA-01 | P-QA | verification | Cross-company non-disclosure across the new application adapters | `I:Invariants/Master2CompanyIsolationInvariantTests.cs` | Stage 1 and 2 | - | M |
| M2-QA-02 | P-QA | verification | Read-only and non-posting invariant across recurring, report, reservation, FX, purchase and sales preparation | `I:Invariants/Master2NonPostingInvariantTests.cs` | Stage 1 and 2 | - | M |
| M2-QA-03 | P-QA | verification | Concurrent retry and idempotent draft creation across the recurring and sales draft adapters | `I:Invariants/Master2IdempotentDraftInvariantTests.cs` | M2-REC-02, M2-SAL-01 | - | M |
| M2-QA-04 | P-QA | verification | Transaction rollback and cancellation across composed read and write operations | `I:Invariants/Master2RollbackCancellationInvariantTests.cs` | Stage 2 | - | M |
| M2-QA-05 | P-QA | verification | Runtime role and privilege isolation for the new adapters | `I:Invariants/Master2RuntimeRoleInvariantTests.cs` | Stage 1 and 2 | - | M |
| M2-QA-06 | P-QA | verification | Financial and quantity consistency across persisted facts | `I:Invariants/Master2PersistedFactConsistencyInvariantTests.cs` | M2-PUR-07, M2-PUR-08, M2-SAL-07, M2-SAL-08 | - | M |
| M2-QA-07 | P-QA | verification | Artifact, export and audit redaction regression | `I:Invariants/Master2ArtifactRedactionInvariantTests.cs` | M2-RPT-05 | - | M |
| M2-QA-08 | P-QA | evidence | Whole-package strict test evidence, mutation ledger and Cloud request set (evidence task, no source file) | evidence only | all other slices | - | S |

Defect-contingent existing production files (no planned slice; edit only to fix a defect proven by the phase's PostgreSQL classes): P-RPT: `S:Reporting/Designer/MasterReportPortableService.cs`; P-RES: `S:Inventory/Reservations/Master2ReservationMinimumAdapter.cs`, `S:Inventory/Reservations/Master2ReservationWarehouseGuard.cs`; P-FXS: `S:Ledger/FxRates/Master2FxPeriodEndPreflight.cs`.

## Dependency map

```
Stage 1 (production, unit tests; independent chains)
  REC-01a -> REC-01b -> REC-02
  REC-04R
  PUR-01a -> PUR-01b
  PUR-03 --+
  PUR-04 --+-> PUR-09
  PUR-06 --+
  SAL-01
  SAL-02
Stage 2 (PostgreSQL compositions)
  REC-01a,01b,02 -> REC-05 -> REC-06
  REC-04R -> REC-07
  (base only) RPT-05, RPT-06, RES-05 -> RES-06, FXS-05, SAL-08
  PUR-01a,01b -> PUR-07 ; PUR-09 -> PUR-08
  SAL-01,02 -> SAL-07
Stage 3 (invariants, evidence)
  REC-02,SAL-01 -> QA-03 ; RPT-05 -> QA-07 ; PUR-07,08 + SAL-07,08 -> QA-06
  QA-01,02,04,05 -> after Stage 1 and the Stage 2 slices they read
  all -> QA-08
```

Slices with no Stage 1 dependency (RPT-05/06, RES-05/06, FXS-05, SAL-08) are the fallback work whenever a Stage 1 slice is PENDING or BLOCKED.
