# LB-MASTER-02-FULL file scope (every path: existing/new, owner, conflicts)

Classification against `origin/local/lb-next` @ `3647f4ae7` (the validator `PREFLIGHT OK` run) and against `20ded6d2a` (Part A only). `existing` = in the base tree and listed in `edit_existing`; `new` = absent on the base. Owners: Claude Local = the Local worker of this package (reservation PROPOSED, not confirmed); Cloud = Cloud-owned, read-only for Local.

| path | phase | exists on base 3647f4ae7 | exists on 20ded6d2a | owner | slices | notes |
|---|---|---|---|---|---|---|
| `S:Recurring/Master2RecurringAlertProjection.cs` | P-REC | new | new | Claude Local | M2-REC-04R |  |
| `S:Recurring/Master2RecurringDraftAdapter.cs` | P-REC | new | new | Claude Local | M2-REC-01b, M2-REC-02 |  |
| `S:Recurring/Master2RecurringDraftSeams.cs` | P-REC | new | new | Claude Local | M2-REC-01a |  |
| `I:Recurring/Master2RecurringAlertProjectionPgTests.cs` | P-REC | new | new | Claude Local | M2-REC-07 |  |
| `I:Recurring/Master2RecurringLifecyclePgTests.cs` | P-REC | new | new | Claude Local | M2-REC-05 |  |
| `I:Recurring/Master2RecurringRestartIsolationPgTests.cs` | P-REC | new | new | Claude Local | M2-REC-06 |  |
| `U:Recurring/Master2RecurringAlertProjectionTests.cs` | P-REC | new | new | Claude Local | M2-REC-04R |  |
| `U:Recurring/Master2RecurringDraftAdapterTests.cs` | P-REC | new | new | Claude Local | M2-REC-01b, M2-REC-02 |  |
| `U:Recurring/Master2RecurringDraftSeamsTests.cs` | P-REC | new | new | Claude Local | M2-REC-01a |  |
| `S:Reporting/Designer/MasterReportPortableService.cs` | P-RPT | existing | existing | Claude Local | - | defect-contingent (edit_existing); Local-authored in A8 |
| `I:Reporting/Master2ReportDesignerAuthorizationPgTests.cs` | P-RPT | new | new | Claude Local | M2-RPT-05 |  |
| `I:Reporting/Master2ReportDesignerPackagePgTests.cs` | P-RPT | new | new | Claude Local | M2-RPT-06 |  |
| `S:Inventory/Reservations/Master2ReservationMinimumAdapter.cs` | P-RES | existing | new | Claude Local | - | defect-contingent (edit_existing); Part B output |
| `S:Inventory/Reservations/Master2ReservationWarehouseGuard.cs` | P-RES | existing | new | Claude Local | - | defect-contingent (edit_existing); Part B output |
| `I:Reservations/Master2ReservationAvailabilityPgTests.cs` | P-RES | new | new | Claude Local | M2-RES-05 |  |
| `I:Reservations/Master2ReservationWarehouseBoundaryPgTests.cs` | P-RES | new | new | Claude Local | M2-RES-06 |  |
| `S:Ledger/FxRates/Master2FxPeriodEndPreflight.cs` | P-FXS | existing | new | Claude Local | - | defect-contingent (edit_existing); Part B output |
| `I:FxRates/Master2FxRateCompositionPgTests.cs` | P-FXS | new | new | Claude Local | M2-FXS-05 |  |
| `S:Purchasing/Master2GrniLedgerFactsReader.cs` | P-PUR | new | new | Claude Local | M2-PUR-01a |  |
| `S:Purchasing/Master2GrniReadAdapter.cs` | P-PUR | new | new | Claude Local | M2-PUR-01b |  |
| `S:Purchasing/Master2PurchaseReturnFactsSnapshot.cs` | P-PUR | new | new | Claude Local | M2-PUR-09 |  |
| `S:Purchasing/Master2PurchaseReturnLineageLoader.cs` | P-PUR | new | new | Claude Local | M2-PUR-04 |  |
| `S:Purchasing/Master2PurchaseReturnOriginalLoader.cs` | P-PUR | new | new | Claude Local | M2-PUR-03 |  |
| `S:Purchasing/Master2PurchaseReturnPeriodReader.cs` | P-PUR | new | new | Claude Local | M2-PUR-06 |  |
| `I:Purchasing/Master2GrniClearingCompositionPgTests.cs` | P-PUR | new | new | Claude Local | M2-PUR-07 |  |
| `I:Purchasing/Master2PurchaseReturnFactsPgTests.cs` | P-PUR | new | new | Claude Local | M2-PUR-08 |  |
| `U:Purchasing/Master2GrniLedgerFactsReaderTests.cs` | P-PUR | new | new | Claude Local | M2-PUR-01a |  |
| `U:Purchasing/Master2GrniReadAdapterTests.cs` | P-PUR | new | new | Claude Local | M2-PUR-01b |  |
| `U:Purchasing/Master2PurchaseReturnFactsSnapshotTests.cs` | P-PUR | new | new | Claude Local | M2-PUR-09 |  |
| `U:Purchasing/Master2PurchaseReturnLineageLoaderTests.cs` | P-PUR | new | new | Claude Local | M2-PUR-04 |  |
| `U:Purchasing/Master2PurchaseReturnOriginalLoaderTests.cs` | P-PUR | new | new | Claude Local | M2-PUR-03 |  |
| `U:Purchasing/Master2PurchaseReturnPeriodReaderTests.cs` | P-PUR | new | new | Claude Local | M2-PUR-06 |  |
| `S:Sales/Master2QuotationReader.cs` | P-SAL | new | new | Claude Local | M2-SAL-02 |  |
| `S:Sales/Master2SalesDraftAdapter.cs` | P-SAL | new | new | Claude Local | M2-SAL-01 |  |
| `I:Sales/Master2SalesReturnSealedPgTests.cs` | P-SAL | new | new | Claude Local | M2-SAL-08 |  |
| `I:Sales/Master2SalesWorkflowPgTests.cs` | P-SAL | new | new | Claude Local | M2-SAL-07 |  |
| `U:Sales/Master2QuotationReaderTests.cs` | P-SAL | new | new | Claude Local | M2-SAL-02 |  |
| `U:Sales/Master2SalesDraftAdapterTests.cs` | P-SAL | new | new | Claude Local | M2-SAL-01 |  |
| `I:Invariants/Master2ArtifactRedactionInvariantTests.cs` | P-QA | new | new | Claude Local | M2-QA-07 |  |
| `I:Invariants/Master2CompanyIsolationInvariantTests.cs` | P-QA | new | new | Claude Local | M2-QA-01 |  |
| `I:Invariants/Master2IdempotentDraftInvariantTests.cs` | P-QA | new | new | Claude Local | M2-QA-03 |  |
| `I:Invariants/Master2NonPostingInvariantTests.cs` | P-QA | new | new | Claude Local | M2-QA-02 |  |
| `I:Invariants/Master2PersistedFactConsistencyInvariantTests.cs` | P-QA | new | new | Claude Local | M2-QA-06 |  |
| `I:Invariants/Master2RollbackCancellationInvariantTests.cs` | P-QA | new | new | Claude Local | M2-QA-04 |  |
| `I:Invariants/Master2RuntimeRoleInvariantTests.cs` | P-QA | new | new | Claude Local | M2-QA-05 |  |
| `docs/evidence/lb-next/**` | all | 27 files exist on the base | 27 | Claude Local (after the lead's archive) | all | see Evidence below |

## Evidence files (N-11 correction)

Existing evidence on the base (27 files): `docs/evidence/lb-next/{STATE,NEEDS,PLAN,PROGRESS,FINAL,METRICS}.md`, `m1b/*` (11), `m2/*` (2), `n1/*` (2), `n2..n7/PROGRESS.md`, `n6/REQUEST-sales-pg-seal-test.md`.

**They cannot be listed in `edit_existing`.** Proven with the real checker (`hasm_console_lb_next.manifest_error`): a `.md` path in `scope` -> `unsafe or non-exact path`; a `.md` path only in `edit_existing` -> `existing edits outside exact scope`. The runtime (`allowed_write`) refuses every path that is in the base tree and not in `edit_existing`, which is the root cause of N-11. The only mechanism the admission rules allow is therefore to make the evidence paths ABSENT from the base: the lead's launch commit moves `docs/evidence/lb-next/` to `docs/evidence/lb-next-b3/` (history preserved, `git mv`, same procedure that produced `lb-next-b1` and `lb-next-b2`). Local then CREATES `STATE.md`, `NEEDS.md`, `PLAN.md`, `PROGRESS.md`, `FINAL.md`, `METRICS.md` and the phase directories as new files. Check on the final commit: `git ls-tree -r --name-only <launch> docs/evidence/lb-next/` prints nothing. No checker, runtime or validator is changed.

## Owners and conflicts reconciled

| area | owner | reconciliation |
|---|---|---|
| all new `Master2*` files and the 19 integration classes | Claude Local (proposed) | no path exists on any of the 977 `origin/*` refs scanned at the time of writing except the three Part B files and their two Part B unit test files (existing on `local/lb-next`, NOT edited here) |
| `Reporting/Designer/MasterReportPortableService.cs` (contingent) | Claude Local (A8 author) | the scan lists ~28 `claude/*`, `validation/*` and `launch/*` refs, all because those refs carry an OLDER or the cand-final blob of the same file relative to my merge base (the file differs between `cand-final` 0eace0d39, `lbm-n6-guards` e573f6833 and `local/lb-next` 1768bcde8); none is an open edit of it. The launch commit is built on `local/lb-next` (1768bcde8). No Cloud work edits it |
| Part B files `Master2Reservation*`, `Master2FxPeriodEndPreflight.cs` (contingent) | Claude Local (Part B author) | exist only on `local/lb-next` @ 3647f4ae7; absent on 20ded6d2a: the final base MUST contain Part B (the validator FAILS on 20ded6d2a for exactly these three `edit_existing` paths) |
| `Sales/Adapters/**`, `Access/MasterReadAuthorityAdapters.cs` (SalesReturnFactsSource and friends) | Cloud | READ-ONLY for Local; M2-SAL-08 and M2-SAL-07 only call them. Not in scope |
| `Reporting/Designer/ReportDesignStore.cs`, `Reporting/Designer/Sql/SqlReportDesignStore.cs` | Cloud | READ-ONLY; defects found by RPT-05/06 are requests |
| `Recurring/Template/IRecurringTemplateStore.cs`, `RecurringTemplateService.cs`, `InMemoryRecurringTemplateStore.cs`, `DurableRecurringSnapshotRegistry.cs` | Cloud (N-3 contract) | READ-ONLY; not in scope |
| N-6 guard tests (`PurchasingNoPostingScanTests`, `EngineCallerEnumerationTests`, `ReportDesigner*GuardTests`, `SalesFoundationUnitTests`, `ReservationPostingGuardTests`) on `claude/lbm-n6-guards` (round 10 under review) | Cloud | protected; the new files must stay inside their rules (assignment section 1); the lead rebuilds the base on the REVIEWED guard head |
| `claude/cloud-warn-triage` (a761c111d, 57 test files incl. Recurring, Reservations, Reporting dirs) | Cloud | touches existing test files only; none of the 45 scope paths; merge order is the lead's, no overlap |
| OPS-1, FIN/DATA branches, MigrationGuard (`claude/mig-guard-harden`, `claude/migguard-review-*`) | Cloud | no scope path touched (scan); MigrationGuard edits `tools/**`/migration tooling only |
| `docs/COORDINATION.md` section (l) | lead | reservation row is a PROPOSAL in this package (PREP-STATUS section 3); the 01C row must be marked delivered/released first; nothing is registered by this branch |
| `wt-lbm-s1-rev` worktree | review | has an uncommitted edit of `Sales/MasterSalesDraftWorkflow.cs` (port file, NOT in scope, read-only here); the lead must ensure it is not committed into the base unreviewed |
