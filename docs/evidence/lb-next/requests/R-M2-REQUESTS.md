# Cloud requests of LB-MASTER-02-FULL (Local writes requests only; nothing below was done by Local)

## R-M2-01 recurring payload source and scheduled-draft actor (Cloud decision)
`IRecurringDraftPayloadSource` (PayloadRef + company + document type to an explicit `CommercialDocumentInput`) and `IRecurringDraftActorSource` (company to the actor identity of scheduled drafts) have only `Unregistered*` fail-closed defaults (`recurring_payload_source_not_registered`, `recurring_draft_actor_not_registered`). Cloud decides the payload shape, numbering rule and the scheduled actor; the PG classes use test seams declared in the test files.

## R-M2-02 wiring calls (Cloud; components are unregistered and unmapped)
Master2RecurringDraftAdapter (+ `CommercialDocumentServiceDraftBoundary`), Master2RecurringAlertProjection (read-only; the Inbox mapping is N-10a), Master2GrniLedgerFactsReader / Master2GrniReadAdapter (needs the approved GRNI account identity, a session factory over `SqlSupplierInvoiceClearingReader` and a pending-entry source, N-22), Master2PurchaseReturnOriginalLoader / LineageLoader / PeriodReader / FactsSnapshot (needs the receipt expected-tax source, the earlier-return rows and the cost-entry facts, N-23), Master2SalesDraftAdapter (`Master2CommercialDocumentDraftService`) and Master2QuotationReader (branch scope from the caller authority). The test files show one working composition of each.

## R-M2-03 expected counts of every new PostgreSQL class (registry `backend.yml` is Cloud-owned)
Counted from source and executed through `scripts/test-pg/local-pg-test.sh` (strict gate, 0 skipped). LOCAL EVIDENCE.
New classes: Master2RecurringAlertProjectionPgTests 5; Master2RecurringLifecyclePgTests 6; Master2RecurringRestartIsolationPgTests 4; Master2ReportDesignerAuthorizationPgTests 8; Master2ReportDesignerPackagePgTests 5; Master2ReservationAvailabilityPgTests 6; Master2ReservationWarehouseBoundaryPgTests 5; Master2FxRateCompositionPgTests 7; Master2GrniClearingCompositionPgTests 6; Master2PurchaseReturnFactsPgTests 6; Master2SalesWorkflowPgTests 5; Master2SalesReturnSealedPgTests 6; Master2CompanyIsolationInvariantTests 3; Master2NonPostingInvariantTests 2; Master2IdempotentDraftInvariantTests 3; Master2RollbackCancellationInvariantTests 4; Master2RuntimeRoleInvariantTests 4; Master2PersistedFactConsistencyInvariantTests 2; Master2ArtifactRedactionInvariantTests 2.
Grown existing classes (M2-REC-00): MasterRecurringTemplateSqlTests 15; MasterRecurringLifecyclePgTests 7; MasterRecurringPersistenceInvariantTests 4.

## R-M2-04 missing authoritative reads (one NEEDS row each)
N-22 pending purchase accounting entries; N-23 cost entry facts of the original, receipt expected tax, earlier-return rows/amounts, engine issue cost (M2-PUR-05).

## N-14 designer audit event ids 1114..1117 (unallocated; Local allocates none). See N-24.

## N-26 (finding) quotation-to-order conversion carries no unit
`QuotationLineFact` has no unit, so `MasterSalesDraftWorkflow.ConvertQuotationAsync` builds lines with a null unit and the real `CommercialDocumentService` refuses every conversion (`validation_failed`, `lines[i].unitId/required`; fail closed). Fix in the Master1 files (record, planner, workflow), then map the unit in `Master2QuotationReader`.

## Review/N-21 L-4 restore the `Header.Revision == 2` assertion in `tests/unit/Hasm.Infrastructure.Tests/Reporting/MasterReportPortableServiceTests.cs` (outside the admission).

## Guard allow-lists: none requested. No protected guard test failed because of a new file (full unit project 7920/0/0).

## Not claimed / stays open
N-6 stays OPEN (passing guard tests are not closure of the independent review findings). N-2 snapshot persistence and N-10a durable sink are not part of this package (the restart test asserts the fail-closed refusal, not a durable guarantee). M2-PUR-05, M2-FXS-01/06, M2-SAL-05 remainder stay BLOCKED; M2-REC-03 and the designer audit adapter are Cloud-owned.
