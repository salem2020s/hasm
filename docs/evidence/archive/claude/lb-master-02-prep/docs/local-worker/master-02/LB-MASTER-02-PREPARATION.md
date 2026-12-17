# LB-MASTER-02 — application integration and acceptance closure

**PREPARED / NOT ADMITTED / NOT AUTHORIZED FOR LAUNCH.** Proposed next Local execution package after LB-MASTER-01. No production code, reservations, launch refs, runtime or protected file changes are made by this preparation. This is a package in the existing two-batch strategy, not an additional strategic batch.

## 1. Baseline and rationale

Source snapshot inspected 2026-12-16: Cloud integration `0501658c60435a69816bb8755cffe4394edc31a0`; active Local `053becf09f3a760c05c3483a633cedd50972c74a`; authorized MASTER-01 launch `838cf9537bd7a09cd8658548c2929630f56791cd`. The current 46 slices are still in execution. No new work starts before their delivery and review handoff. The prior 59-file partial delivery is `7e57e9eac8c09d4ed0c0bc91af1984e804e53a54`; the later Local head includes FX preparation. Sources: `docs/evidence/lb-next/n1..n6/PROGRESS.md` at that Local branch; `docs/local-worker/next/LB-NEXT-ASSIGNMENT.md`; `docs/strategy/REMAINING-WORK-INVENTORY.md`; Cloud N-1..N-4 response `6024d6f26f03f771e0460891982c9dc182d69461`. These sources describe outstanding adapters and integration requests, not a fully reconciled final MASTER-01 result.

Target **48 candidate slices (28 application integration / 20 acceptance and regression)**. Real consumers, actual existing data sources and behavioral tests are the objective; no new disconnected calculator layers. Each slice must survive final source/reservation reconciliation. A slice already delivered or proven by MASTER-01/Cloud is excluded or mapped to existing evidence, never assigned again to inflate the count. The current LB-NEXT runtime admits only six production namespaces and unit/integration C# tests; the rest of #823 cannot be admitted by changing a prompt. No claim that all 48 are currently independently startable.

## 2. Scope and gates

- Current Local tasks, N-2/N-3 Cloud resolution, independent reviews and migration packages are NOT transferred here. Cloud #824 and #825 retain their existing scope. No work on licensing, identity, updates, installer, Tauri, other reporting/printing, data migration, bank reconciliation, shared UI or protected activation from this package.
- Every candidate integration uses a reviewed current interface and a real existing authorized source. If that source is missing, unregistered, or requires another schema/permission/owner decision, record the exact blocker; never add a fake port or synthetic data as production completion. Cross-module sources are read-only to Local. Cloud must explicitly release any overlapping adapter request and reserve exact paths before admission.
- No production posting, activation, policy change, new migrations, runtime grants, new catalog/preset, Program.cs/Setup changes, schema dictionaries, .github, tools or operational tooling. Current exact-hash, accounting, security and D-214 gates remain unchanged. Real test-only composition is permitted only where existing approved contracts permit it.
- Reuse the same `lb-next` task, launcher, owner bridge and evidence archive. A new prepared plan is not a launch base. Do not change the runtime or validator. Exact new/existing paths, disjoint phase coverage, assignment digest, approved lead reservation and final pinned base must be built and checked at ordinary handoff.
- I = implementation/integration candidate; V = behavioral verification candidate. Each V must exercise a real consumer or actual DB boundary and differ from the current MASTER-01 acceptance; source-only checks cannot be called behavioral proof.

## 3. Candidate tasks

### P-REC — Recurring documents — real draft and observer adapters (6 slices)

Source anchors: LB-MASTER-01 M-REC-03/04/06/07; SRS 12 and 21.7; D-634/D-663; MasterRecurringDraftWorkflow.cs, MasterRecurringReadService.cs, RecurringScheduler.cs. N-2/N-3 belong to the current Cloud lane, not this package.

| ID | Kind | Deliverable | Acceptance |
|---|---|---|---|
| M2-REC-01 | I | Bind IRecurringDraftPort to the approved existing draft-create path | Use real company, actor and registered type; no invented document type, numbering or auto-post. Refuse missing registered type. |
| M2-REC-02 | I | Map cycle identity into the existing authorized draft idempotency contract | Prove same cycle/retry resolves the same draft via durable existing linkage; if the approved contract cannot carry it, file a request rather than invent storage. |
| M2-REC-03 | I | Complete submit-for-approval composition through an already approved port | Only the approved submit route, never approval or posting; leave the production call-site as Cloud wiring request. |
| M2-REC-04 | I | Compose IRecurringAlertSink with the existing notification contract | Use the approved event identity and redacted payload; durable delivery/dedup only where supported; no Inbox edits or new persistence. |
| M2-REC-05 | V | Real scheduler-to-draft lifecycle integration | Exercise actual draft creation in controlled non-posting composition, retry and failure, on authorized schema; prove no duplicate drafts. |
| M2-REC-06 | V | Restart and cross-company replay isolation | Use a fresh service instance and real stores; assert failure rollback, immutable cycle identity and no cross-company observation. N-2/N-3 must be delivered and reviewed where required. |

Proposed exact new paths (candidate, **not an admission**):
- `src/backend/Hasm.Infrastructure/Recurring/Master2RecurringDraftAdapter.cs`
- `src/backend/Hasm.Infrastructure/Recurring/Master2RecurringObserverAdapter.cs`
- `tests/unit/Hasm.Infrastructure.Tests/Recurring/Master2RECCompositionTests.cs`
- `tests/integration/Hasm.Database.IntegrationTests/Invariants/Master2RECCompositionPgTests.cs`

### P-RPT — Report designer — real producer, export and package integration (6 slices)

Source anchors: T-RPT-006; SRS 13.3; M-RPT-03..07; MasterReportExportService.cs, MasterReportPortableService.cs, ReportDesignService.cs, ReportProducers.cs, ReportExportModel.cs. Exclude Cloud-NIGHT-DATA ordinary reports and print templates.

| ID | Kind | Deliverable | Acceptance |
|---|---|---|---|
| M2-RPT-01 | I | Connect the authorized designer run to the existing real producer composition | Use existing registered report keys only; validate actor/company/base report permission before any read. |
| M2-RPT-02 | I | Connect prepared neutral grid to the actual CSV/XLSX export path | Use the actual authorized run output once; preserve typed amounts, bilingual labels and formula-injection refusal; do not re-run a different report. |
| M2-RPT-03 | I | Connect existing supported PDF/preview export without inventing a renderer | Reuse the approved report-document contract; preserve format-specific limits and disposal; unsupported formats fail closed. |
| M2-RPT-04 | I | Complete real service/store import and version-comparison composition | Use approved 0077 and current authorized service boundary, immutable versions and private disabled import; if already fully composed, prove rather than duplicate. |
| M2-RPT-05 | V | Persisted report authorization and export integration | Use SQL store and actual producer/export composition, verify hidden/foreign/disabled before read, compare actual output and no leaking rows. |
| M2-RPT-06 | V | Real package tamper and concurrent version workflow | Assert corrupted input changes no rows, version rollback and no partial writes, cancellation and repeated import per existing policy. |

Proposed exact new paths (candidate, **not an admission**):
- `src/backend/Hasm.Infrastructure/Reporting/Designer/Master2ReportExportComposition.cs`
- `src/backend/Hasm.Infrastructure/Reporting/Designer/Master2ReportProducerComposition.cs`
- `tests/unit/Hasm.Infrastructure.Tests/Reporting/Master2RPTCompositionTests.cs`
- `tests/integration/Hasm.Database.IntegrationTests/Invariants/Master2RPTCompositionPgTests.cs`

### P-RES — Inventory reservations — real read adapters and cross-service contracts (6 slices)

Source anchors: T-INV-003 / Q-INV-005/006; M-RES-03..07; MasterReservationReadModel.cs (IReservationMinimumSource), ReservationWarehouseDeactivationCheck.cs, ReservationService.cs, Inventory/MinStock.cs and StockBalance.cs read-only.

| ID | Kind | Deliverable | Acceptance |
|---|---|---|---|
| M2-RES-01 | I | Implement actual minimum-stock source adapter | Bind the company and item/warehouse to existing minimum configuration; missing value remains absent, never fabricated zero; no stock writes. |
| M2-RES-02 | I | Compose actual physical-balance and reservation-summary read path | Use approved store and one consistent read per pair; preserve on-hand and expose discrepancies, no duplicated ledger arithmetic. |
| M2-RES-03 | I | Complete warehouse lifecycle/deactivation read adapter at the approved boundary | Use existing ReservationWarehouseDeactivationCheck and existing warehouse facts; Cloud owns external call-site wiring; do not bypass active-reservation refusal. |
| M2-RES-04 | I | Complete authorized query/filter integration with real read source | Preserve stable pagination and approved ordering; verify scope before totals and paging. Do not reopen M-RES-04 if already fully implemented. |
| M2-RES-05 | V | Real minimum/balance/availability composition tests | Read actual authorized 0078 and stock/minimum tables, verify two companies/warehouses and zero unauthorized reads. |
| M2-RES-06 | V | Warehouse lifecycle and expiry boundary regression | Use real stores, clock boundary and authorized controlled test composition; no release or reversal side effects on refusal. |

Proposed exact new paths (candidate, **not an admission**):
- `src/backend/Hasm.Infrastructure/Inventory/Reservations/Master2ReservationMinimumAdapter.cs`
- `src/backend/Hasm.Infrastructure/Inventory/Reservations/Master2ReservationReadComposition.cs`
- `tests/unit/Hasm.Infrastructure.Tests/Inventory/Master2RESCompositionTests.cs`
- `tests/integration/Hasm.Database.IntegrationTests/Invariants/Master2RESCompositionPgTests.cs`

### P-FXS — Foreign currency — non-posting preparation on real approved inputs (6 slices)

Source anchors: T-FX-001..003; Q-FX-001/004/005/007; D-N4-1..3; MasterFxSettlementPreparation.cs, MasterFxRemeasurementPreparation.cs, MasterFxClosingRateReadService.cs, MasterFxClassificationService.cs, FxDifferenceArithmetic.cs. Estimated rate, hyperinflation, unsupported scope and Q-FX-011 remain refused.

| ID | Kind | Deliverable | Acceptance |
|---|---|---|---|
| M2-FXS-01 | I | Bind settlement preparation to existing authorized original-amount read facts | Use actual immutable original currency/rate/quantity facts and existing allocation history where present; missing data refuses; no ledger writes or new policy. |
| M2-FXS-02 | I | Bind remeasurement preparation to actual company-scoped confirmed closing-rate source | Exact requested date and approved classification; carrying value remains explicit input, no new store. |
| M2-FXS-03 | I | Compose multi-position read-only preflight where the existing period-end contract requires it | Check every account/currency independently; no netting missing or unsupported positions; keep outputs inert and only use existing approved rules. |
| M2-FXS-04 | I | Propagate typed residual and refusal results at the application boundary | Retain rounding_residual separate from gain/loss and posting refusal; no account mapping or posting implementation. |
| M2-FXS-05 | V | Real rate/classification-to-preparation integration | Use actual authorized 0081 rows; estimated/missing/unclassified/wrong-company cases fail before calculator; exact approved inputs pass. |
| M2-FXS-06 | V | Settlement and period-end composition regression | Real source facts plus pure calculations; partial/final settlements, zero balance, explicit carrying value and residual isolation; prove no write and no unauthorized rate fallback. |

Proposed exact new paths (candidate, **not an admission**):
- `src/backend/Hasm.Infrastructure/Ledger/FxRates/Master2FxSettlementReadAdapter.cs`
- `src/backend/Hasm.Infrastructure/Ledger/FxRates/Master2FxRemeasurementComposition.cs`
- `tests/unit/Hasm.Infrastructure.Tests/Ledger/Master2FXSCompositionTests.cs`
- `tests/integration/Hasm.Database.IntegrationTests/Invariants/Master2FXSCompositionPgTests.cs`

### P-PUR — Purchasing — actual GRNI and return facts adapters (8 slices)

Source anchors: T-PUR-001/002; M-PUR-03..07; MasterGrniReadService.cs (IGrniReadSource), MasterPurchaseReturnApplication.cs (IPurchaseReturnFactsSource), MasterSupplierClearingApplication.cs, ReceiptValuationDerivation.cs. Do not duplicate M-PUR-01/02 clearing SQL adapters; tax policy/E-7 and posting gates stay closed.

| ID | Kind | Deliverable | Acceptance |
|---|---|---|---|
| M2-PUR-01 | I | Implement IGrniReadSource using real authorized receipt/clearing facts | Use existing 0076 readers and approved receipt valuations; no fake open items and no inferred tax or liability. |
| M2-PUR-02 | I | Compose supplier-scoped GRNI read with the approved access/read boundary | Check company/supplier before rows and totals; close verdict remains company-level per existing contract, and only exposed as authorized. |
| M2-PUR-03 | I | Read immutable original receipt/direct-invoice line facts for IPurchaseReturnFactsSource | Source type, supplier, currency, quantity, immutable valuation and linkage come from real recorded facts; missing source refuses. |
| M2-PUR-04 | I | Read cumulative returned and invoiced quantities from approved lineage | Use only existing authoritative linked data and scope; no new link kind, no synthetic balance. |
| M2-PUR-05 | I | Connect non-posting cost preview to existing approved costing read capability | Use engine-issued cost only if available without write; refuse unprovable cost, never substitute latest or guessed cost. |
| M2-PUR-06 | I | Bind period-open read and return application composition | Use real fiscal period read and existing company-scoped contract; preserve statutory/tax and posting gates. |
| M2-PUR-07 | V | Actual receipt-to-clearing-to-GRNI regression | Prove open-item identity, failed/partial clearing and company/supplier isolation using authorized schema; no duplicate effect or posting. |
| M2-PUR-08 | V | Actual return-fact and lineage regression | Test direct/separate source facts, partial/final returned amount, stale or absent lineage and closed period; no stock or ledger mutation. |

Proposed exact new paths (candidate, **not an admission**):
- `src/backend/Hasm.Infrastructure/Purchasing/Master2GrniReadAdapter.cs`
- `src/backend/Hasm.Infrastructure/Purchasing/Master2PurchaseReturnFactsAdapter.cs`
- `src/backend/Hasm.Infrastructure/Purchasing/Master2PurchaseReadComposition.cs`
- `tests/unit/Hasm.Infrastructure.Tests/Purchasing/Master2PURCompositionTests.cs`
- `tests/integration/Hasm.Database.IntegrationTests/Invariants/Master2PURCompositionPgTests.cs`

### P-SAL — Sales — actual draft, fulfilment and return facts adapters (8 slices)

Source anchors: T-SAL-001..004 / T-INV-002; M-SAL-01..07; MasterSalesDraftWorkflow.cs (ISalesDraftPort/IQuotationReader), MasterSalesFulfilmentService.cs (ISalesFulfilmentReader), MasterSalesReturnApplication.cs (ISalesReturnFactsSource); CommercialDocumentService and DocumentLinkService read-only. No commercial registration, new type, effect activation or expiry-on-return rule.

| ID | Kind | Deliverable | Acceptance |
|---|---|---|---|
| M2-SAL-01 | I | Implement ISalesDraftPort using existing CommercialDocumentService.CreateAsync | Use approved type registry and access path, draft only, no copied quotation price or official posting effect; refuse unregistered types. |
| M2-SAL-02 | I | Implement IQuotationReader with authoritative company/branch and approval facts | No existence oracle; use existing sealed quotation status and source identity, not caller-provided approval. |
| M2-SAL-03 | I | Implement ISalesFulfilmentReader via existing document and link reads | Use actual Fulfils/Invoices source direction and line keys, scope all reads; no fabricated progress. |
| M2-SAL-04 | I | Read original return and sealed amount snapshots for ISalesReturnFactsSource | Bind original approved document/line and actual sealed amount/tax/discount facts; missing provenance refuses. |
| M2-SAL-05 | I | Read cumulative returns, item, delivered lot/serial identities and serial status | Use existing lineage and tracking reads with company scope; return quantity/identity consistency, no new tracking write. |
| M2-SAL-06 | I | Complete real draft approval-preparation and representative-seal composition | Use existing credit-limit check and representative logic without touching protected approval path; actual consumer wiring remains Cloud. |
| M2-SAL-07 | V | Real quotation/order/fulfilment workflow regression | Actual draft + source/links through controlled registration; unknown/foreign source refuses and no stock/ledger/counter side effects. |
| M2-SAL-08 | V | Actual tracked return and representative-save regression | Use real approved read facts, sealed snapshot, stale concurrent modification and existing representative policy; replace source-only proof where actual call is available. |

Proposed exact new paths (candidate, **not an admission**):
- `src/backend/Hasm.Infrastructure/Sales/Master2SalesDraftAdapter.cs`
- `src/backend/Hasm.Infrastructure/Sales/Master2SalesFulfilmentAdapter.cs`
- `src/backend/Hasm.Infrastructure/Sales/Master2SalesReturnFactsAdapter.cs`
- `src/backend/Hasm.Infrastructure/Sales/Master2SalesApprovalComposition.cs`
- `tests/unit/Hasm.Infrastructure.Tests/Sales/Master2SALCompositionTests.cs`
- `tests/integration/Hasm.Database.IntegrationTests/Invariants/Master2SALCompositionPgTests.cs`

### P-QA — Cross-module release invariants — real PostgreSQL, not duplicate unit tests (8 slices)

Source anchors: T-QA-003, T-QA-002 eligible parts; SRS 19 and 21; RELEASE1-ACCEPTANCE C. Distinct from five M-QA classes: test the new real adapter compositions across modules. No production activation; test-only controlled composition where already permitted.

| ID | Kind | Deliverable | Acceptance |
|---|---|---|---|
| M2-QA-01 | V | Cross-company non-disclosure across new application adapters | Real company A/B data and same ids or foreign ids; scoped requests reveal neither content nor existence, no unauthorized writes. |
| M2-QA-02 | V | Read-only and non-posting invariant across sales/purchase/FX/report/recurring preparation | Compare relevant persistent rows, ledger/stock/counter snapshots before and after refused or pure operations; use actual DB, no invented effect. |
| M2-QA-03 | V | Concurrent retry and idempotent draft creation across approved draft adapters | Two service instances, actual unique/idempotency mechanism, replay returns existing result or approved refusal; no duplicate effects. |
| M2-QA-04 | V | Transaction rollback and cancellation across composed read/write operations | Inject failures at actual permitted write boundaries, assert no partial data/audit; no permanent fault in product. |
| M2-QA-05 | V | Runtime role and privilege isolation for new adapters | Use actual runtime roles on disposable DB, no grants or dictionary modifications; forbidden reads/writes fail. |
| M2-QA-06 | V | Financial and quantity consistency across persisted facts | Compare receipt clearing/GRNI and sales fulfilment/return source quantities with authoritative stored facts; no synthetic accounting entries. |
| M2-QA-07 | V | Artifact/export and audit redaction regression | Real approved designer output and observer payloads, malicious cells and secret-like metadata; verify actual produced artifacts, not just source strings. |
| M2-QA-08 | V | Whole-package strict test evidence and mutation verification | Actual new classes discovered, exact executed counts, no skipped facts, targeted mutation proofs where practical, no unapproved registry edits; record Cloud request for counts. |

Proposed exact new paths (candidate, **not an admission**):
- `tests/integration/Hasm.Database.IntegrationTests/Invariants/Master2CrossModule01Tests.cs`
- `tests/integration/Hasm.Database.IntegrationTests/Invariants/Master2CrossModule02Tests.cs`
- `tests/integration/Hasm.Database.IntegrationTests/Invariants/Master2CrossModule03Tests.cs`
- `tests/integration/Hasm.Database.IntegrationTests/Invariants/Master2CrossModule04Tests.cs`
- `tests/integration/Hasm.Database.IntegrationTests/Invariants/Master2CrossModule05Tests.cs`
- `tests/integration/Hasm.Database.IntegrationTests/Invariants/Master2CrossModule06Tests.cs`
- `tests/integration/Hasm.Database.IntegrationTests/Invariants/Master2CrossModule07Tests.cs`
- `tests/integration/Hasm.Database.IntegrationTests/Invariants/Master2CrossModule08Tests.cs`

## 4. Preparation and final admission checklist (Cloud lead)

1. Continue MASTER-01 uninterrupted. Obtain final delivery, independent review, required corrections and exact-head test evidence. Preserve all prior evidence; confirm current final owner decisions and authorized migrations, not stale commit messages.
2. Reconcile every proposed M2 slice against the actual final tree, active Cloud/Codex ownership and existing test inventory. Record disposition READY / ALREADY-DELIVERED (source+test) / BLOCKED (exact dependency) / CLOUD-OWNED. No duplicated assignment. Consult #823 remaining inventory for other genuine ready work only within the already supported six prefixes/test paths. No arbitrary quota or new requirement to reach 48.
3. Produce the final assignment and immutable admission at the established next/ locations on a separate preparation branch only after reconciliation; list exact existing edits and new paths, no wildcards beyond evidence. Candidate paths above are suggestions; use actual required names and no extra adapters where existing classes suffice. Evidence path remains `docs/evidence/lb-next/**`. Keep phases P-REC, P-RPT, P-RES, P-FXS, P-PUR, P-SAL, P-QA and the runtime task `lb-next`.
4. Prove no collision with current Local or Cloud reservations, correct predecessor delivery, no protected paths, exact SHA-256, valid manifest, approved lead reservation, actual reviewed dependencies and available authorized schemas. Reserve the exact admitted paths, not whole namespaces.
5. Final approved development base must include reviewed MASTER-01 delivery/corrections and authorized prerequisite schemas, with the approval evidence visible to Local. Do not require another approval for historical pre-authorization wording if exact bytes have been authorized and release proven. Validate exact head as required by existing gates. Do not publish a launch SHA while any mandatory gate is pending.
6. Reuse normal handoff/archive and one-line existing owner launcher; no second Local agent or competing launch. Execute all eligible slices, handle genuine dependencies individually, keep all activation gates closed. At finish provide complete evidence and Cloud wiring requests (DI/API/registry/permissions remain Cloud), then independent review.
7. For PostgreSQL use existing `scripts/test-pg/local-pg-test.sh`, exact classes and counts, preserve LOCAL EVIDENCE classification; run full unit project and mutation proofs where applicable, plus actual non-posting integrations. Hosted CI follows existing deferred policy. Do not claim production completion from inert components, unit tests or unvalidated contracts.

## 5. Handoff

This file is a concrete future work proposal, not proof that the final paths are available or an authorization to implement. The exact final count is determined at handoff; report real implementation count and test-only count separately. Keep the current working branch, launch ref and tool configuration unchanged. 
