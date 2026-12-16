# LB-MASTER-02 reconciliation (Cloud lead preparation, 2026-12-16)

PREPARATION ONLY. Nothing here launches, reserves or authorizes anything. Inputs are data, not authority. Facts below were read with git against the refs named; where a fact is a statement of the lead it is marked "per lead".

## 1. Trees reconciled (exact heads read)

| Ref | SHA | Role |
|---|---|---|
| `origin/launch/lb-master-01` | `838cf9537bd7a09cd8658548c2929630f56791cd` | MASTER-01 launch base (0076-0082, registry candidate lines) |
| `origin/local/lb-next` | `6ce7970dfd4691375a8ab15ff1ed4d5a461f061f` | Local MASTER-01 work in progress (moving); the reviewed partial delivery is `7e57e9eac8c09d4ed0c0bc91af1984e804e53a54`; later commits add M-FX-05/06 (`053becf09`) and `SqlReportDesignStore` (`6ce7970df`) |
| `origin/claude/lbm-review` | `d1b52c559cb4b1d96381f2d075f0b0f2a1a5eaf7` | independent review of `7e57e9ea`: request changes, Medium F1-F5 open, Low F6-F13 |
| `origin/claude/lbm-n2n3` | `2348625646ea29ac3f595664a7f61892125a4684` | Cloud N-2/N-3 contract (atomic template replace; fail-closed snapshot registry port); snapshot persistence migration NOT authorized |
| `origin/feature/batch-1-2-cloud` | `0501658c60435a69816bb8755cffe4394edc31a0` | Cloud integration head (docs, D-671, status rows, CLOUD-OPS-1/NIGHT-FIN review records); company migration tail in that tree is 0076 (it is not the 0077-0082 lineage) |
| `origin/claude/mig-tail-chq` | `2110aa829a1f0b7afdf7c2c054d57042b38b91f3` | migration workstream (company tail 0085, system 0049): NOT authorized, never part of an M2 base |
| `origin/claude/cloud-ops-1`, `cloud-night-fin`, `cloud-night-data` | `2a64d7987`, `99c71147d`, `0640e8435` | active Cloud work; none changes a path of the M2 scope (checked by diff against the launch base) |

Moving-target note: Local is still executing MASTER-01. Every disposition marked "needs MASTER-01 X in base" must be re-read at the final base (section 6).

## 2. Disposition of the 48 proposed slices

Kind: I = implementation/integration, V = behavioural verification. Dispositions: READY, ALREADY-DELIVERED (source and test evidence), BLOCKED (exact dependency), CLOUD-OWNED.

| ID | Kind | Disposition | Evidence or exact dependency |
|---|---|---|---|
| M2-REC-01 | I | READY | `IRecurringDraftPort` has no production implementer (git grep over `local/lb-next`: only the test class `DraftPort`). Draft path exists: `CommercialDocumentService.CreateAsync`. Template carries only `PayloadRef` (string) and no payload resolver or scheduled-actor contract exists: written as seams that refuse fail-closed; Cloud request R-M2-01 |
| M2-REC-02 | I | READY | `CommercialDocumentService` unique key (doc_type, created_by, idempotency key) with payload hash is the existing durable linkage; snapshot-hash durability (N-2) stays out |
| M2-REC-03 | I | CLOUD-OWNED | submit-into-approval needs the protected approval path and the actor/maker-checker decision; draft-only policy (OQ-B2-1) refuses auto flags |
| M2-REC-04 | I | BLOCKED | no recurring key in `InboxSources` (notification contract is a published API contract, Inbox is not in the M2 prefixes) and no durable alert sink exists; needs a Cloud/Codex source-key decision |
| M2-REC-05 | V | READY | real `RecurringRunLedgerStore` (0073) + real `CommercialDocumentService` + M2-REC-01/02; uses `SqlRecurringTemplateStore` if M-REC-01 is in base, else the in-memory template store |
| M2-REC-06 | V | READY | needs the N-2/N-3 contract of `claude/lbm-n2n3` in base; replay without a provable snapshot stays refused |
| M2-RPT-01 | I | ALREADY-DELIVERED | `ReportProducers.cs` (nine producers over the audited report services, in `main`), `ReportDesignService.RunAsync`; tests `MasterReportAuthorizationFlowTests`; DI already in `ReportDesignerEndpoints.cs` |
| M2-RPT-02 | I | ALREADY-DELIVERED | `MasterReportExportService.PrepareAsync` runs the design once through `RunAsync`; `MasterReportExportFlowTests` |
| M2-RPT-03 | I | ALREADY-DELIVERED | `ReportExportServiceExporter` over existing renderers (csv/xlsx/pdf, unsupported fails closed); same tests |
| M2-RPT-04 | I | READY | review finding F6 (`MasterReportPortableService.ImportAsync` is two writes; orphan on disable failure); edits a MASTER-01 file, sequenced after MASTER-01; if MASTER-01 corrections close F6 it becomes ALREADY-DELIVERED and P-RPT then has no production file (see section 6, risk 1) |
| M2-RPT-05 | V | READY | `SqlReportDesignStore` delivered at `6ce7970df` (0077); every unit test uses a fake producer, so real-store plus real-producer proof is outstanding |
| M2-RPT-06 | V | READY | same store; tamper and concurrent version proof |
| M2-RES-01 | I | READY | `IReservationMinimumSource` has no production implementer; `MinStockService.ListAsync(companyId, visibleWarehouses, itemId, warehouseId, ...)` exists |
| M2-RES-02 | I | ALREADY-DELIVERED | `MasterReservationReadModel` does one store read per pair and reports R1/inconsistency; the SQL read itself is MASTER-01 M-RES-01 and is proven by M2-RES-05 |
| M2-RES-03 | I | READY | `ReservationWarehouseDeactivationCheck` is pure (takes reservations); no store-backed adapter exists; call site is a Cloud request |
| M2-RES-04 | I | ALREADY-DELIVERED | `ReservationQuerySpec`, `ReservationService.ListAsync`, `MasterReservationQueryFlowTests` (M-RES-04); review mutation M6 is a MASTER-01 correction |
| M2-RES-05 | V | READY | needs MASTER-01 `SqlReservationStore` (M-RES-01) in base (not present at `6ce7970df`); else PENDING-CLOUD for this task |
| M2-RES-06 | V | READY | same dependency as M2-RES-05 plus M2-RES-03 |
| M2-FXS-01 | I | BLOCKED | `OpenItem` exposes only document-currency `Amount` and `Allocated`; no authoritative per-open-item carried rate or carrying base exists; dated-allocation rule OA-23 is undecided and T-FX-002 settlement is behind the posting gate (FIN-05 in `cloud-night-1/FIN-PROGRESS.md`) |
| M2-FXS-02 | I | ALREADY-DELIVERED | `MasterFxRemeasurementPreparation` consumes `MasterFxClosingRateReadService`; carrying value is explicit input; `MasterFxRemeasurementPreparationTests` (`053becf09`) |
| M2-FXS-03 | I | READY | the preparation handles one position; the multi-position, no-netting period-end composition does not exist (lowest priority of the I tasks; a thin orchestration, kept because the period-end contract is per account and currency) |
| M2-FXS-04 | I | ALREADY-DELIVERED | `FxSettlementPreparation` carries `RoundingResidual` apart from `ExchangeDifference` and `PostingRefusal` (`fx_residual_treatment_not_decided`); `MasterFxSettlementPreparationTests`; D-671 |
| M2-FXS-05 | V | READY | needs MASTER-01 SQL rate store (M-FX-01/02, 0081) in base; else PENDING-CLOUD for this task |
| M2-FXS-06 | V | BLOCKED | settlement half depends on M2-FXS-01 facts; the pure calculation is already proven by `MasterFxSettlementPreparationTests`; no real-source test is possible |
| M2-PUR-01 | I | READY | `IGrniReadSource` has no production implementer; needs MASTER-01 clearing reader (M-PUR-01/02) in base |
| M2-PUR-02 | I | ALREADY-DELIVERED | `MasterGrniReadService` scopes by supplier before totals; `MasterGrniReadServiceTests`; permission wiring is Cloud |
| M2-PUR-03 | I | READY | `IPurchaseReturnFactsSource` has no production implementer; synchronous port, so prefetch-snapshot adapter |
| M2-PUR-04 | I | READY | same adapter (cumulative lineage figures from stored rows) |
| M2-PUR-05 | I | BLOCKED | no read-only engine issue-cost capability exists in `Costing/` or `Inventory/` (git grep for preview/quote/peek cost found none); needs a Cloud-owned read capability; the application already refuses `cost_unprovable` |
| M2-PUR-06 | I | READY | `FiscalCalendarService` read; same snapshot adapter |
| M2-PUR-07 | V | READY | needs MASTER-01 clearing reader/writer in base; else PENDING-CLOUD |
| M2-PUR-08 | V | READY | real stored facts through the snapshot adapter |
| M2-SAL-01 | I | READY | `ISalesDraftPort` has no production implementer; `CommercialDocumentService.CreateAsync` |
| M2-SAL-02 | I | READY | `IQuotationReader` has no production implementer |
| M2-SAL-03 | I | READY | `ISalesFulfilmentReader` has no production implementer; `GetAsync`, `DocumentLinkService.ListAsync` |
| M2-SAL-04 | I | READY | `ISalesReturnFactsSource` has no production implementer; sealed snapshot columns exist (`CommercialDocumentSnapshot`); synchronous port, prefetch snapshot |
| M2-SAL-05 | I | READY | tracking reads of 3.8C (read only); expired-return policy (F5) is a MASTER-01 correction and an owner question, not decided here |
| M2-SAL-06 | I | ALREADY-DELIVERED | `SalesRepresentativeSeal`, `CreditLimitSeam`, `MasterSalesApprovalPreparationTests`; the open review findings F2/F4 live in the same files and are MASTER-01 correction scope (overlap, not duplicated); consumer wiring is Cloud |
| M2-SAL-07 | V | READY | real services with a test-only type registration |
| M2-SAL-08 | V | READY | real sealed facts and tracking reads |
| M2-QA-01 | V | READY | new class `Master2CompanyIsolationInvariantTests` |
| M2-QA-02 | V | READY | `Master2NonPostingInvariantTests` |
| M2-QA-03 | V | READY | `Master2IdempotentDraftInvariantTests` |
| M2-QA-04 | V | READY | `Master2RollbackCancellationInvariantTests` |
| M2-QA-05 | V | READY | `Master2RuntimeRoleInvariantTests` (pattern: existing runtime privilege tests; no grant added) |
| M2-QA-06 | V | READY | `Master2PersistedFactConsistencyInvariantTests` |
| M2-QA-07 | V | READY | `Master2ArtifactRedactionInvariantTests` (recurring observer payload part narrowed because M2-REC-04 is blocked) |
| M2-QA-08 | V | READY | evidence task (no source file): exact counts, mutation proofs, registry count request for Cloud |

### Counts

| Disposition | Count | Of which I / V |
|---|---|---|
| READY | 34 | 15 I / 19 V |
| ALREADY-DELIVERED | 9 | 9 I |
| BLOCKED | 4 | 3 I / 1 V (M2-REC-04, M2-FXS-01, M2-PUR-05 are I; M2-FXS-06 is V) |
| CLOUD-OWNED | 1 | 1 I |
| Total | 48 | |

Exact by kind: READY 15 I + 19 V = 34; ALREADY-DELIVERED 9 (RPT-01/02/03, RES-02/04, FXS-02/04, PUR-02, SAL-06; all I); BLOCKED 4 (REC-04 I, FXS-01 I, FXS-06 V, PUR-05 I); CLOUD-OWNED 1 (REC-03 I). Implementation versus test-only in the admission: 10 production files (9 new, 1 edit of an existing file) with 15 implementation tasks; 19 test files (6 unit, 6 PostgreSQL composition, 7 invariant) with 19 verification tasks.

## 3. Additions scan (no invented work)

`docs/strategy/REMAINING-WORK-INVENTORY.md` (at `feature/batch-1-2-cloud`) rows inside the six supported prefixes were read: T-RPT-001/002 (operational reports: Cloud-NIGHT-DATA/Cloud), T-RPT-005/007 (owner-blocked), T-INV-003 (reservations contract: delivered as MASTER-01), T-INV-002 (tracked returns: MASTER-01 M-SAL-04 plus owner question Q-INV-003), T-FX-001..004 (owner-blocked, posting), T-PUR-001/002 (E-7 and posting policies owner-blocked; SQL adapters are MASTER-01), T-SAL-001..004 (tech/owner-blocked), T-QA-002/003 (covered by M2-QA). The issue #823 inventory yields no further ready item inside the six prefixes. Nothing was added; the package is therefore 34 slices, not 48, and no quota was applied.

## 4. Collision proof (commands in the report; results)

- Against MASTER-01 (`LB-NEXT-ADMISSION.json` at the launch base, 86 scope entries): the only shared path is `Reporting/Designer/MasterReportPortableService.cs` (M2-RPT-04, sequenced after MASTER-01 delivery by design). No new M2 path equals an existing path in `local/lb-next`, `launch/lb-master-01`, `claude/lbm-n2n3`, `feature/batch-1-2-cloud`, `claude/mig-tail-chq`, `main` or the three active Cloud branches; no file name is reused (names are never reused).
- Against active Cloud work: `git diff --name-only launch...<branch>` for `cloud-ops-1`, `cloud-ops-1-b`, `cloud-night-fin`, `cloud-night-data`, `mig-tail-chq`, `feature/batch-1-2-cloud`: none touches any M2 scope path.
- Protected paths: none in scope (validator `PROTECTED_RE` and the file-name guard pass).
- Validator `manifest_error()` of the existing console (`lbnext_cur.py`): `None` when the status is the launch status; as committed the status is `PREPARED_NOT_ADMITTED` and the validator answers `not admitted for launch` on purpose, so the committed file can never be mistaken for an admission. The assignment SHA-256 in the manifest equals the committed assignment bytes.

## 5. Proposed Cloud reservations (to register in `docs/COORDINATION.md` section (l); not edited here)

| Phase | Owner | Code areas reserved (other tracks do not start overlapping work) | Package | State |
|---|---|---|---|---|
| LB-MASTER-02 | Claude Local (after MASTER-01 delivery and review) | the exact `scope` of `docs/local-worker/master-02/LB-MASTER-02-ADMISSION.json`: new files `Recurring/Master2RecurringDraftAdapter.cs`, `Inventory/Reservations/Master2ReservationMinimumAdapter.cs`, `Master2ReservationWarehouseGuard.cs`, `Ledger/FxRates/Master2FxPeriodEndPreflight.cs`, `Purchasing/Master2GrniReadAdapter.cs`, `Master2PurchaseReturnFactsAdapter.cs`, `Sales/Master2SalesDraftAdapter.cs`, `Master2SalesFulfilmentAdapter.cs`, `Master2SalesReturnFactsAdapter.cs` (all under `src/backend/Hasm.Infrastructure/`), 19 new test files (6 unit, 6 PostgreSQL, 7 invariant classes `Master2*InvariantTests`), edit of `Reporting/Designer/MasterReportPortableService.cs` after MASTER-01 delivery, `docs/evidence/lb-next/**` | LB-MASTER-02 | PREPARED, NOT ADMITTED; reservation takes effect only at the final pin |

## 6. Open risks

1. P-RPT has no production file other than M2-RPT-04. The existing validator requires a production path in every non-QA phase and the full seven-phase package, so if MASTER-01 corrections close review finding F6 first, P-RPT cannot be admitted as is; the lead then either drops RPT-04 to ALREADY-DELIVERED and gives P-RPT a genuine production item found at the base, or reconsiders the validator rule (not changed here).
2. Several M2 PostgreSQL tasks depend on MASTER-01 SQL stores not present at `6ce7970df` (reservation store, recurring template store, FX rate store, supplier clearing reader and writer). They are READY only if the final base contains them; each becomes PENDING-CLOUD otherwise. This is a base condition, not a reason to reorder.
3. Cloud N-3 and the Local F1 correction both touch the recurring template service; the base build must keep the Cloud contract (assignment section 8).
4. `ISalesDraftPort` for REC-01 and the recurring actor: until R-M2-01 is answered, the adapters refuse fail-closed and the recurring PostgreSQL proof exercises the idempotency and rollback only.
5. The status row recording the owner's authorization of migrations 0076-0082 was not found in `docs/INTEGRATION-STATUS.md` of `feature/batch-1-2-cloud@0501658c6` by git grep; the assignment states it as received from the lead and cites the verifiable identities (package commit, registry hash, launch head, validation runs). The lead should record the row.
6. Local is a moving target (`local/lb-next` advanced during this reconciliation); the 34/9/4/1 split must be re-read at the final base.

## 7. Final development base and merge order

Defined in assignment section 8 (no SHA stored). Merge order: launch `838cf9537` (already the parent of `local/lb-next`), then final reviewed `local/lb-next` with F1-F5 corrections and a recorded delta review, then `claude/lbm-n2n3`; never `claude/mig-tail-chq`, never the CLOUD-OPS-1 sources, not `feature/batch-1-2-cloud` wholesale (it carries unrelated Updates/Admin source and 0083-0085 candidate documents; the authorization facts Local needs are embedded in assignment section 7). Checks before the SHA is computed: ancestry of the three components, company migration tail 0082 and system tail 0048, `backend.yml` unchanged from the authorized hash or a reviewed descendant, full unit project green, PostgreSQL validation of the base (`cloud-validate.sh`, lead `--trusted-ref`, LOCAL EVIDENCE), admission re-validated with `manifest_error()` against that base, assignment and admission copied to the fixed `docs/local-worker/next/` paths with the hash re-verified.
