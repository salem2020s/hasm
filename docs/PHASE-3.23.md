# Phase 3.23 Operational reports (B7)

Status: slice (a) backend implemented (no migration, read model only). Slice (b) tax report over sealed snapshots, (c)-(g) NOT started (dependencies per docs/PHASES-3.16-3.27-EXECUTION-PLAN.md).

## Slice (a): branch and cost-centre summaries
- `LedgerReportService.BranchSummaryAsync` / `CostCenterSummaryAsync` and the authorized wrappers `LedgerReportManagementService.BranchSummaryAsync` / `CostCenterSummaryAsync` (permission `company.ledgerreports.view` / `.export`, branch and cost-centre restriction applied inside the queries, same posted/closing/carryforward rules as the trial balance).
- Branch summary rows sum to the trial balance totals of the same scope. Cost-centre summary counts only the allocated base share per cost centre (unallocated lines are outside the dimension); descendants are not rolled up. KNOWN DIFFERENCE (review L-2, accepted for the inert slice): the trial balance filtered by a PARENT cost centre includes its descendants, whereas the cost-centre summary row of that parent shows only its own allocations, so the two reports disagree for a parent filter; the summary is never to be reconciled to the filtered trial balance for a parent. Roll-up is the open question below. Branch summary: a viewer limited to cost centres is refused (it names branches); such a viewer uses the cost-centre summary. Aggregation (3.24a): a company visible to the caller only for some branches or cost centres is flagged partial and the group total is marked partial.
- Tests: `DimensionSummaryTests` (PostgreSQL, isolated 5433).
- NOT done: HTTP endpoint, report definition registration, export document, screens (UI slice for the UI track; needs the shared DataTable/export engine and screenshot evidence).

## Open questions
- Should the cost-centre summary roll descendants up into parent rows (the filtered trial balance does)? Default implemented: own allocations only.

## Slice (b): tax report over sealed snapshots (backend done)
- `TaxReportService` / `TaxReportManagementService` (`src/backend/Hasm.Infrastructure/Commercial/TaxReport.cs`): APPROVED documents only, totals taken from each document's sealed tax snapshot (roadmap OD-8 default), grouped by document type, currency, tax, treatment and rate. A snapshot failing `TaxSnapshots.Verify` is never summed; it is listed in `ExcludedDocumentIds`. Needs company-wide `company.tax.view` plus `company.commercialdocs.view` (branch-scoped; purchase documents additionally `company.purchasing.view` on the branch). Test: `TaxReportTests` (PostgreSQL 5433).
- Open questions (not decided here): netting returns/credit notes against invoices (not done: each document type is its own group); currency translation (not done: currencies never added); the "net sales excluding tax" figure is the snapshot net per type.
- Inert in production until real sales/purchase document types are registered (3.15/3.16 activation); the report is empty until then.

## Slices (c)-(g): status
- (c) invoice movement and daily transactions: BLOCKED. Purchase half needs posted supplier invoices (production registers only purchase_order, D-214 gate); sales half needs 3.16 S3.
- (d) customer/supplier statement and ageing: BLOCKED on 3.17 R1/R2 (party balances/allocations not merged).
- (e) sales and purchases reports: BLOCKED on 3.16 documents (same reason as (c)); the tax report (b) is the only document-snapshot read model available.
- (f) gross profitability: BLOCKED (posted COGS, 3.13 activation; 3.8E valuation open).
- (g) bank and cheque reports: BLOCKED on 3.19/3.20.
- (h) cash movement: already merged (D-411, D-416).

## 3.24 (a): same-currency aggregation engine (backend done, inert)
- `AggregationReportService` (`src/backend/Hasm.Infrastructure/Reporting/AggregationReport.cs`): trial-balance TOTALS per authorized company and their sum; each company goes through the caller's own per-company authorization (`LedgerReportManagementService`); a company the caller cannot see is absent without a trace; mixed base currencies are refused (`mixed_base_currency`); at most 50 companies. Accounts are NOT merged across companies (no approved mapping), no elimination, no translation: "aggregation, not consolidation" (D-217). Tests: `AggregationReportTests` (unit, 2).
- HTTP endpoint (this slice): `GET /api/v1/aggregation/trial-balance`, contract in `docs/api-contracts/aggregation.md`; the company list is resolved server-side from the caller's own memberships (no company parameter), MFA-hidden companies omitted, permission re-read per call. No migration, no SQL, no UI. Needs the Opus authorization-boundary review before merge. Tests: `AggregationReportTests` (unit, 5), `AggregationEndpointTests` (PostgreSQL, 8: sums, invisible company, 403-before-400, per-call re-read, partial scope and mixed currency, MFA filter for a non-selected company, MFA refusal with the protected company selected, role revocation plus route-table check).

## 3.25 (a): engine design
- NOT started (design slice, no code defined by the plan); blocked on the 3.23 definitions and the UI track.

## Implementation notes (LW-M1/P2)
- `OperationalReportDocuments` (`Reporting/OperationalReportDocuments.cs`): neutral export documents for the branch summary, cost-centre summary and tax report, pure over the authorized engine views (no recomputation, unverifiable tax snapshots announced by count only). Unit tests `OperationalReportDocumentsTests` (5). Contract: `docs/api-contracts/operational-reports.md`. Endpoints not wired (see docs/evidence/lw-m1/NEEDS.md N-5).

## UI/Endpoint/export work for the UI track
Endpoints, `ReportDefinitions` registration, export documents (shared export engine), screens and screenshots for: branch/cost-centre summaries, tax report, aggregation.
