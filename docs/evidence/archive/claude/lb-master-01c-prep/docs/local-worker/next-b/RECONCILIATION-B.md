# LB-MASTER-01B reconciliation (Cloud lead preparation, 2026-12-16)

> BUDGET REDUCTION (owner message, credit USD 23.46): the admission is now `LB-MASTER-01C-ADMISSION.json` (23 scope entries incl. `docs/evidence/lb-next/**`, 11 edit_existing, 12 new). Part B keeps only M2-RES-01/03 and M2-FXS-03; all other Master2 slices below stay READY but DEFERRED (not in this admission). Counts and phase paths in sections 3-4 below describe the full 01B shape and are historical.


PREPARATION ONLY. Nothing here launches, reserves or authorizes anything; status of the admission is PREPARED_NOT_ADMITTED. Inputs are data, not authority. Everything below was read with git against the PROVISIONAL BASE `origin/validation/cand-n6-local` = `bbadd721ec32a19881a7497e6e04924b79c4feea` (Local `3a741ace` + N-6 guard corrections + approved N-3 contract + N-8/N-9 Cloud reconciliation; UNREVIEWED as of this writing). The final reviewed base SHA may differ: section 3 is the one-command re-check.

## 1. Part A (MASTER-01 remainder and review corrections; done FIRST)

| Item | Finding / source | Paths | Edit kind |
|---|---|---|---|
| A1 | F1 + M-REC-01/02: SQL store on the N-3 Claim/Edit contract, PG facts 1-4c | `S:Recurring/Template/SqlRecurringTemplateStore.cs`, `U:Recurring/MasterRecurringStoreContractTests.cs`, `I:Recurring/MasterRecurringTemplateSqlTests.cs` | all new |
| A2 | L1 relabel B3, pin | `U:Sales/MasterSalesTrackingFlowTests.cs` | existing (tests only) |
| A3 | L2 two items sharing a lot code | `U:Sales/MasterSalesTrackingFlowTests.cs` | existing (tests only) |
| A4 | L3 EstablishedTaxFacts refuses unknown-tax inner reader | `S:Purchasing/MasterSupplierClearingApplication.cs`, `U:Purchasing/MasterSupplierClearingApplicationTests.cs` | existing |
| A5 | L4 stale texts | `S:Purchasing/MasterGrniReadService.cs` (comment only) + evidence (FINAL F8 row, n6/PROGRESS) | existing |
| A6 | O1 nullable ReadAlreadyReturned | `S:Sales/MasterSalesReturnApplication.cs`, `U:Sales/MasterSalesReturnApplicationTests.cs`, `U:Sales/SalesTaxFailClosedTests.cs` | existing (the Cloud adapter keeps compiling: record class, nullability warning only; Cloud adapts, W1) |
| A7 | M-REC-05 completion (facts 5-7), M-REC-07 PG, M-QA-01 | `I:Recurring/MasterRecurringTemplateSqlTests.cs` (A1 file), `I:Recurring/MasterRecurringLifecyclePgTests.cs`, `I:Invariants/MasterRecurringPersistenceInvariantTests.cs` | new |
| A8 | F6 atomic disabled import (N-9 patch, sha256 c93aa3a3...) | `S:Reporting/Designer/ReportDesignService.cs`, `S:Reporting/Designer/MasterReportPortableService.cs`, `U:Reporting/MasterReportPortableServiceTests.cs` | existing |
| A9 | F11 interim bounded dedup (patch sha256 349b742f...; D-673: flood guard only) | `S:Recurring/MasterRecurringDraftWorkflow.cs`, `U:Recurring/RecurringAlertDedupBoundTests.cs` | existing + new |
| (d) | wiring requirements W1-W3 for Cloud (sales-return adapter returns null not zero; clearing-tax adapter asserts known tax; counts/guards/wiring) | evidence only (`docs/evidence/lb-next/m1b/REQUEST-cloud-wiring.md`) | evidence |

Why the whole of Part A needs no protected file: `IRecurringTemplateStore.cs` and `RecurringTemplateService.cs` already carry the approved N-3 contract and are NOT in scope (a defect found by the PG facts is a Cloud request, never an edit). All edit_existing files are Local-authored MASTER-01 files (or the Cloud-edited `MasterReportPortableServiceTests.cs`, whose F6 test replacement is the patch content).

## 2. Part B: the 48 MASTER-02 slices re-reconciled against the base

Counts: READY 30 (11 implementation/integration, 19 behavioural verification), ALREADY-DELIVERED 12, BLOCKED 5, CLOUD-OWNED 1 = 48. Change versus RECONCILIATION-M2 (34/9/4/1): RPT-04 -> ALREADY-DELIVERED (Part A A8 closes F6), SAL-03 -> ALREADY-DELIVERED (Cloud `SalesFulfilmentReaderAdapter`), SAL-04 -> ALREADY-DELIVERED (Cloud `SalesReturnFactsSource`/loader/mapper), SAL-05 -> BLOCKED (remainder; its delivered half is Cloud's), so 34 - 4 = 30; the other dispositions are unchanged. Consequences for the manifest: the M2 files `Master2SalesFulfilmentAdapter.cs`, `Master2SalesReturnFactsAdapter.cs` and `Master2ReportImportAtomicityTests.cs` are REMOVED (no artificial path); P-RPT keeps genuine production edits through A8 and P-SAL through A6.

| ID | Class | Reason | Paths (S=src/backend/Hasm.Infrastructure/, U=tests/unit/Hasm.Infrastructure.Tests/, I=tests/integration/Hasm.Database.IntegrationTests/) |
|---|---|---|---|
| M2-REC-01 | READY | IRecurringDraftPort has no implementer on the base (git grep command A); CommercialDocumentService.CreateAsync exists; payload and actor seams fail closed (R-M2-01) | `S:Recurring/Master2RecurringDraftAdapter.cs`<br>`U:Recurring/Master2RecurringDraftAdapterTests.cs` |
| M2-REC-02 | READY | same adapter; CommercialDocumentService unique key carries the cycle identity; N-2 persistence stays out | `S:Recurring/Master2RecurringDraftAdapter.cs`<br>`U:Recurring/Master2RecurringDraftAdapterTests.cs` |
| M2-REC-03 | CLOUD-OWNED | submit-into-approval touches the protected approval path and the actor/maker-checker decision; draft-only policy refuses auto flags | - |
| M2-REC-04 | BLOCKED | no recurring source key in the Inbox/notification contract (outside the six prefixes); D-673 derived Inbox projection is the Cloud/Codex direction; no durable sink and none to be added by Local | - |
| M2-REC-05 | READY | uses SqlRecurringTemplateStore delivered in Part A (A1) with the real ledger 0073 and the real CommercialDocumentService; in-memory store only if A1 is BLOCKED | `I:Recurring/Master2RecurringLifecyclePgTests.cs` |
| M2-REC-06 | READY | N-3 contract and fail-closed DurableRecurringSnapshotRegistry are on the base (read); replay without provable snapshot stays refused | `I:Recurring/Master2RecurringLifecyclePgTests.cs` |
| M2-RPT-01 | ALREADY-DELIVERED | ReportProducers.cs (nine producers) and ReportDesignService.RunAsync in main; MasterReportAuthorizationFlowTests | - |
| M2-RPT-02 | ALREADY-DELIVERED | MasterReportExportService.PrepareAsync runs the design once; MasterReportExportFlowTests | - |
| M2-RPT-03 | ALREADY-DELIVERED | ReportExportServiceExporter over existing renderers; same tests | - |
| M2-RPT-04 | ALREADY-DELIVERED | closed by Part A item A8 (F6 patch, atomic disabled-on-create on the N-9 store flag): same package, so no separate M2 file; P-RPT keeps genuine production edits through A8 | - |
| M2-RPT-05 | READY | real SqlReportDesignStore (now Reporting/Designer/Sql/SqlReportDesignStore.cs on the base); real producers where constructible else labelled test producer | `I:Reporting/Master2ReportDesignerCompositionPgTests.cs` |
| M2-RPT-06 | READY | same store; tamper and concurrent version; import twice uses the A8 atomic path | `I:Reporting/Master2ReportDesignerCompositionPgTests.cs` |
| M2-RES-01 | READY | IReservationMinimumSource has no implementer (command A); MinStockService.ListAsync exists | `S:Inventory/Reservations/Master2ReservationMinimumAdapter.cs`<br>`U:Reservations/Master2ReservationAdaptersTests.cs` |
| M2-RES-02 | ALREADY-DELIVERED | MasterReservationReadModel one store read per pair, R1 reported; SQL read proven by M2-RES-05 | - |
| M2-RES-03 | READY | ReservationWarehouseDeactivationCheck is pure; no store-backed adapter exists; call site is a Cloud request (R-M2-02) | `S:Inventory/Reservations/Master2ReservationWarehouseGuard.cs`<br>`U:Reservations/Master2ReservationAdaptersTests.cs` |
| M2-RES-04 | ALREADY-DELIVERED | ReservationQuerySpec, ReservationService.ListAsync, MasterReservationQueryFlowTests | - |
| M2-RES-05 | READY | SqlReservationStore is on the base (dependency now met; was a base condition in M2) | `I:Reservations/Master2ReservationCompositionPgTests.cs` |
| M2-RES-06 | READY | same store plus the M2-RES-03 guard; D-672: expiry writes no audit event | `I:Reservations/Master2ReservationCompositionPgTests.cs` |
| M2-FXS-01 | BLOCKED | OpenItem exposes only document-currency Amount and Allocated; no authoritative per-open-item carried rate/base; OA-23 undecided; T-FX-002 behind the posting gate | - |
| M2-FXS-02 | ALREADY-DELIVERED | MasterFxRemeasurementPreparation (actor entry PrepareForActorAsync after N3); MasterFxRemeasurementPreparationTests | - |
| M2-FXS-03 | READY | multi-position composition does not exist; must call the actor-authorized PrepareForActorAsync (the un-actored overload is internal) | `S:Ledger/FxRates/Master2FxPeriodEndPreflight.cs`<br>`U:FxRates/Master2FxPeriodEndPreflightTests.cs` |
| M2-FXS-04 | ALREADY-DELIVERED | FxSettlementPreparation RoundingResidual and PostingRefusal; MasterFxSettlementPreparationTests; D-671 | - |
| M2-FXS-05 | READY | SqlFxRateSourceStore (0081) is on the base (dependency now met) | `I:FxRates/Master2FxRateCompositionPgTests.cs` |
| M2-FXS-06 | BLOCKED | settlement half depends on M2-FXS-01 facts; pure calculation already proven by MasterFxSettlementPreparationTests | - |
| M2-PUR-01 | READY | IGrniReadSource has no implementer (command A); SqlSupplierInvoiceClearingReader (0076) is on the base; facts without an authoritative reader become a NEEDS row and refuse | `S:Purchasing/Master2GrniReadAdapter.cs`<br>`U:Purchasing/Master2PurchaseAdaptersTests.cs` |
| M2-PUR-02 | ALREADY-DELIVERED | MasterGrniReadService scopes by supplier before totals; after N4 a scoped caller gets no verdict; MasterGrniReadServiceTests | - |
| M2-PUR-03 | READY | IPurchaseReturnFactsSource (synchronous) has no implementer; prefetch snapshot adapter | `S:Purchasing/Master2PurchaseReturnFactsAdapter.cs`<br>`U:Purchasing/Master2PurchaseAdaptersTests.cs` |
| M2-PUR-04 | READY | same adapter; cumulative lineage figures from stored rows | `S:Purchasing/Master2PurchaseReturnFactsAdapter.cs`<br>`U:Purchasing/Master2PurchaseAdaptersTests.cs` |
| M2-PUR-05 | BLOCKED | no read-only engine issue-cost capability in Costing/ or Inventory/; the application refuses cost_unprovable; ReadEngineIssueCost answers null | - |
| M2-PUR-06 | READY | FiscalCalendarService read into the same snapshot adapter | `S:Purchasing/Master2PurchaseReturnFactsAdapter.cs`<br>`U:Purchasing/Master2PurchaseAdaptersTests.cs` |
| M2-PUR-07 | READY | real SqlSupplierInvoiceClearingReader/Writer are on the base (dependency now met) | `I:Purchasing/Master2PurchaseCompositionPgTests.cs` |
| M2-PUR-08 | READY | real stored facts through the M2-PUR-03/04/06 adapter | `I:Purchasing/Master2PurchaseCompositionPgTests.cs` |
| M2-SAL-01 | READY | ISalesDraftPort has no implementer (command A); CommercialDocumentService.CreateAsync | `S:Sales/Master2SalesDraftAdapter.cs`<br>`U:Sales/Master2SalesAdaptersTests.cs` |
| M2-SAL-02 | READY | IQuotationReader has no implementer (command A); CommercialDocumentService.GetAsync; no SealedQuoteReader use (Cloud guard) | `S:Sales/Master2SalesDraftAdapter.cs`<br>`U:Sales/Master2SalesAdaptersTests.cs` |
| M2-SAL-03 | ALREADY-DELIVERED | Cloud N-8 SalesFulfilmentReaderAdapter (Sales/Adapters) implements ISalesFulfilmentReader over GetAsync and DocumentLinkService.ListAsync (command B) | - |
| M2-SAL-04 | ALREADY-DELIVERED | Cloud N-8 SalesReturnFactsSource + SalesReturnFactsLoader + SalesReturnSnapshotMapper implement the synchronous port over a prefetched snapshot; null never zero (13 unit tests); only deficiency ReadAlreadyReturned zeros: Part A A6 + Cloud W1 | - |
| M2-SAL-05 | BLOCKED | lots/serials/expiry facts delivered by Cloud SqlSalesTrackingFactsReader/SalesReturnFactsSource; REMAINDER blocked: delivered identities need a sales-document-to-stock-posting lineage (D-214 closed; N8 open item 1) and amounts of earlier returns are stored nowhere (N8 open item 2); expired-return policy is an owner question | - |
| M2-SAL-06 | ALREADY-DELIVERED | SalesRepresentativeSeal, CreditLimitSeam, MasterSalesApprovalPreparationTests; Cloud PG test MasterSalesDraftImmutabilityPgTests (4, compiled, not run by Cloud) | - |
| M2-SAL-07 | READY | uses new SAL-01/02 adapters and the Cloud fulfilment adapter on real services | `I:Sales/Master2SalesCompositionPgTests.cs` |
| M2-SAL-08 | READY | NARROWED: first-return sealed facts, null on earlier returns/unsealed, stale modification refused; repeated-sum and tracked identities remain BLOCKED (SAL-05 reasons) | `I:Sales/Master2SalesCompositionPgTests.cs` |
| M2-QA-01 | READY | all new adapters | `I:Invariants/Master2CompanyIsolationInvariantTests.cs` |
| M2-QA-02 | READY | pure and refused operations across modules (D-214 gates closed) | `I:Invariants/Master2NonPostingInvariantTests.cs` |
| M2-QA-03 | READY | M2-REC-01/02 and M2-SAL-01 with the real unique key | `I:Invariants/Master2IdempotentDraftInvariantTests.cs` |
| M2-QA-04 | READY | real write boundary, test wrapper only | `I:Invariants/Master2RollbackCancellationInvariantTests.cs` |
| M2-QA-05 | READY | existing runtime privilege tests as the pattern; no grant | `I:Invariants/Master2RuntimeRoleInvariantTests.cs` |
| M2-QA-06 | READY | PUR-01/03/04 plus the Cloud sales adapters | `I:Invariants/Master2PersistedFactConsistencyInvariantTests.cs` |
| M2-QA-07 | READY | M2-RPT-05 real designer output | `I:Invariants/Master2ArtifactRedactionInvariantTests.cs` |
| M2-QA-08 | READY | evidence task, no source file: counts, mutation proofs, registry request R-M2-03 (docs/evidence/lb-next/** only) | - |

Phase check against the launcher (`manifest_error`): every non-QA phase has production paths in its own module prefix and test paths (P-REC: SqlRecurringTemplateStore, MasterRecurringDraftWorkflow, Master2RecurringDraftAdapter; P-RPT: ReportDesignService, MasterReportPortableService; P-RES: two adapters; P-FXS: preflight; P-PUR: MasterSupplierClearingApplication, MasterGrniReadService, two adapters; P-SAL: MasterSalesReturnApplication, Master2SalesDraftAdapter); P-QA has only new files under `Invariants/`. 42 exact `.cs` scope paths + `docs/evidence/lb-next/**` (43 scope entries); 11 edit_existing; 14 production files (8 new, 6 edited); paths are disjoint across phases and no `*Gate/*Foundation/*Setup.cs` name is used. Collision proof: no new path exists on any of the 956 `origin/*` refs; against the 40 most recent branches the only overlaps with a scope path are `MasterReportPortableServiceTests.cs` (claude/lbm-m1-cloud-2, claude/m1c2-review: already squashed into the base) and `SalesTaxFailClosedTests.cs` (claude/lbm-n6-guards and n6 review branches: already in the base); none with CLOUD-OPS-1, CLOUD-NIGHT-FIN/DATA or the migration workstream.

## 3. Re-check procedure at the final reviewed base (one command line; nothing else is needed unless it prints a difference)

`BASE=<final-reviewed-base-sha>` and `CONSOLE=<directory containing hasm_console_lb_next.py of the launcher, read only>`, run from a worktree of this branch (the script is the existing, unmodified `docs/local-worker/master-02/validate-continuation.py`):

```
python3 docs/local-worker/master-02/validate-continuation.py "$CONSOLE" docs/local-worker/next-b/LB-MASTER-01C-ADMISSION.json "$BASE" docs/local-worker/next-b/LB-MASTER-01C-ASSIGNMENT.md && git ls-tree "$BASE" -- $(cut -f2 docs/local-worker/next-b/BASE-BLOBS-bbadd721.txt) | diff - docs/local-worker/next-b/BASE-BLOBS-bbadd721.txt && echo BLOBS-UNCHANGED
```

Expected: `manifest_error -> None`, both path lists empty, `assignment hash matches: True`, `PREFLIGHT OK` (the script evaluates the status as APPROVED_FOR_LAUNCH for the check only and changes nothing), then `BLOBS-UNCHANGED`. The blob file lists the git blob ids at `bbadd721` of the 11 edit_existing files and of every file the classification depends on (ports, Cloud adapters, SQL stores, N-3 contract, patches, the N-3 SPEC, `backend.yml`). A printed diff line names the changed file: re-read that file at the new base and re-classify only the slices that depend on it (table above) before stamping. If the script prints `new-only paths that already exist on base`, the base absorbed a file of this scope: move that path to edit_existing or drop the slice, never rename silently.

Dependence checks that the classification relies on (read only; run at the same base, expected results in brackets):
- `git grep -nE "\) *: *[^;{]*\b(IRecurringDraftPort|ISalesDraftPort|IQuotationReader|IReservationMinimumSource|IGrniReadSource|IPurchaseReturnFactsSource)\b|class [A-Za-z0-9_]+ *: *[^;{]*\b(IRecurringDraftPort|ISalesDraftPort|IQuotationReader|IReservationMinimumSource|IGrniReadSource|IPurchaseReturnFactsSource)\b" "$BASE" -- src/backend` [no output: the six READY ports still have no implementer; any hit turns that slice into ALREADY-DELIVERED and its production path must be dropped, which can leave a phase without a production path: see risk 1]
- `git grep -nE "\) *: *[^;{]*\b(ISalesFulfilmentReader|ISalesReturnFactsSource|ISalesTrackingFactsReader)\b" "$BASE" -- src/backend` [exactly the three Cloud adapters under `Sales/Adapters/`]
- the final head must also keep: company migration tail 0082, system tail 0048, `backend.yml` unchanged from the authorized hash or a reviewed descendant, full unit project green, PostgreSQL validation of the base (`cloud-validate.sh`, lead `--trusted-ref`, LOCAL EVIDENCE), per `LB-MASTER-02-ASSIGNMENT.md` section 8 (still binding for the lead).
After a successful re-check: copy assignment and admission to the fixed `docs/local-worker/next/` paths, set the lead reservation record and status APPROVED_FOR_LAUNCH, recompute `assignment_sha256` over the exact bytes copied (the hash is stable only while the assignment bytes are unchanged), and archive the MASTER-01 evidence with the existing procedure BEFORE launch.

## 4. Counts

Admission: 7 phases; scope 43 entries (42 exact `.cs` + `docs/evidence/lb-next/**`); edit_existing 11 (6 production, 5 test); new files 31: production 8 (SqlRecurringTemplateStore, Master2RecurringDraftAdapter, Master2ReservationMinimumAdapter, Master2ReservationWarehouseGuard, Master2FxPeriodEndPreflight, Master2GrniReadAdapter, Master2PurchaseReturnFactsAdapter, Master2SalesDraftAdapter), unit test classes 7 (MasterRecurringStoreContractTests, RecurringAlertDedupBoundTests, Master2RecurringDraftAdapterTests, Master2ReservationAdaptersTests, Master2FxPeriodEndPreflightTests, Master2PurchaseAdaptersTests, Master2SalesAdaptersTests), integration classes 16 (3 Part A: MasterRecurringTemplateSqlTests, MasterRecurringLifecyclePgTests, MasterRecurringPersistenceInvariantTests; 6 M2 compositions: recurring, reporting, reservations, FX, purchasing, sales; 7 Master2 invariant classes). Per phase paths: P-REC 9, P-RPT 4, P-RES 4, P-FXS 3, P-PUR 7, P-SAL 7, P-QA 8. Slice counts: Part A 9 items + the wiring request; Part B 48 = 30 READY (11 I + 19 V) + 12 ALREADY-DELIVERED + 5 BLOCKED + 1 CLOUD-OWNED.

## 5. Open owner/Cloud items (none blocks the launch; each is recorded once)

1. Final base: the lead reviews the provisional base (N-6 guards, N-3 contract, N-8/N-9 reconciliation) and the exact SHA is recorded then; section 3 re-checks the package.
2. R-M2-01 payload source and scheduled-draft actor (REC-01 stays fail-closed until answered).
3. Registry expected counts for every new PostgreSQL class (Cloud, DP-02): `MasterRecurringTemplateSqlTests`, `MasterRecurringLifecyclePgTests`, `MasterRecurringPersistenceInvariantTests`, the five Master2 composition classes and seven Master2 invariant classes (counts from source once written); also the Cloud classes `MasterSalesDraftImmutabilityPgTests = 4` and `MasterReportDesignerAtomicCreatePgTests = 3` (from N-8/N-9).
4. Cloud adapter adaptations: W1 (`SalesReturnFactsSource.ReadAlreadyReturned` null), W2 (clearing-tax adapter positive assertion), wiring calls (R-M2-02), the authority code mapping of N8 open item 5, `IFxApprovalCodeHolder` company binding (N8 item 4).
5. Owner questions that keep slices BLOCKED: OA-23/T-FX-002 (FXS-01/06), the expired-return policy and posting lineage (SAL-05), earlier-return amounts storage option (N8 item 2), the engine issue-cost read capability (PUR-05), derived Inbox projection for recurring alerts (REC-04, D-673), approval-path composition (REC-03).
6. Not in the package and not blockers (stated so they are not raised again): N-2 snapshot migration, N-10a durable sink, N-10b (closed, D-672 Option A), MigrationGuard hardening, TAIL migration.

## 6. Risks

1. P-RPT depends on A8 for its only production paths and P-SAL on A6 (plus the SAL-01/02 adapter file): if the final base already contains the F6 switch or the nullable port (for example a Cloud correction), the corresponding edit_existing paths become no-ops and the phase would lack a genuine production path. Then drop that path and the item, and give the phase a real item found at the base, or finish the remainder on Cloud: never an artificial path (the launcher's phase rule is not changed).
2. A1 is the first PostgreSQL verification of the N-3 SPEC (UNVERIFIED-ON-PG). A failing fact may show a lock-order defect in the contract: Local must stop that slice and request Cloud; REC-05/06 then use the in-memory store and the dependent PG facts stay PENDING.
3. The guard tests outside the manifest (`PurchasingNoPostingScanTests`, `EngineCallerEnumerationTests`, `ReportDesignerFormulaTests`, `RecoveryRecheckSourceTests` and similar scans) can fail on a new file of this scope; the assignment requires Local to keep new files free of the guarded tokens and otherwise record a Cloud request (the N-6 history shows this exact pattern).
4. SAL-08 is narrowed and the repeated-return proof is not delivered by this package; the review of the final PR must not read QA-06/SAL-08 as covering tracked returns.
5. Local is a moving target for A-items only through review corrections; the status row recording the owner authorization of migrations 0076-0082 should be added to `docs/INTEGRATION-STATUS.md` by the lead (assignment section 8 cites verifiable identities instead).
6. Part A and Part B share files in P-REC (`MasterRecurringTemplateSqlTests.cs`, `MasterRecurringLifecyclePgTests.cs` vs `Master2RecurringLifecyclePgTests.cs`) and `Master2SalesAdaptersTests.cs`; classes keep separate names so registry counts stay per class.
