# LW-M14 CLOUD-REQUESTS (consolidated; one section per milestone)

All routes are functions only until Cloud wires them. The existing view/export/print permission used by Local in each milestone is a TEMPORARY FAIL-CLOSED boundary and NOT a permanent authorization of the new function.

## M-A document movement report
- Wiring: `builder.Services.AddHasmDocumentMovementReport();` / `app.MapDocumentMovementEndpoints();`
- ACTIVATION BOUNDARY: uses `company.commercialdocs.view` + (`company.purchasing.view` | `company.sales.view`) per branch for read and export. Proposed new code: `company.documentreports.export` (document reports, not privileged, branch scope; separates download of complete datasets from viewing). Routes stay unmapped until decided.
- Endpoint matrix rows and PG registry: see ENDPOINT-MATRIX-REQUEST.md / PG-REGISTRY-REQUEST.md (written in M-J).

## M-B daily transaction report
- Wiring: `builder.Services.AddHasmDailyTransactionReport();` / `app.MapDailyTransactionEndpoints();`
- ACTIVATION BOUNDARY: same permissions as M-A (document view + purchasing/sales view per branch). Proposed: the same `company.documentreports.export` code for exports. Routes stay unmapped until decided.

## M-C print sources I
- Wiring: `builder.Services.AddHasmPrintSources();` immediately AFTER `AddHasmPrintApi()` (no route is added; the print route already serves every registered type).
- ACTIVATION BOUNDARY: `company.printtemplates.print` + each family's own view permission and scope (temporary, fail-closed). Proposed optional codes: a print code per family (`company.stockdocs.print`, `company.stocktake.print`, `company.cashtransfers.print`; warehouse/warehouse/branch scope; not privileged) if the owner wants separate control.
## M-D print sources II
- Wiring (after `AddHasmPrintSources()`): `builder.Services.AddHasmCommercialPrintSource();` and `app.MapPrintStandardTemplateEndpoints();`
- ACTIVATION BOUNDARY: `company.printtemplates.print` + document view (print); `company.printtemplates.design` (catalogue); master-data view permissions decide names (id only otherwise). Temporary fail-closed boundary. No new code strictly needed; the optional per-family print codes of M-C apply. Label-resolver default (N-326-10) needs Cloud security review.

## M-E bank reconciliation report
- Wiring (after `AddHasmBankReconciliationApi()` and `AddHasmCashAccounts()`): `builder.Services.AddHasmBankReconciliationReport();` / `app.MapBankReconciliationReportEndpoints();`
- ACTIVATION BOUNDARY: `company.reconciliation.view` (temporary fail-closed, also for exports). Proposed: `company.reconciliation.export` (not privileged, company scope). Open item: list-matches read (NEEDS N-E-1).

## M-F allocation read surface
- Wiring: `AddHasmAllocationRead()` after `AddHasmReceivablesRead()`; `MapAllocationReadEndpoints()`.
- ACTIVATION BOUNDARY: `company.receivables.view` (branch) is a temporary fail-closed boundary. Proposed code: `company.allocations.view` (not privileged, branch scope). Routes stay functions only until decided. Production composition gives `allocatableTypes: none` (empty suggestion).
- Decision for Cloud: the open amount of a voucher or credit document is computed nowhere; the suggestion takes it as an unverified input.

## M-G tracking reports and expiry register
- Wiring: `AddHasmTrackingReports()` after `AddHasmStockTracking()`; `MapTrackingReportEndpoints()`.
- ACTIVATION BOUNDARY: `company.stocktracking.view` (read) + `company.stockbalance.export` (export, warehouse scope) is a temporary fail-closed boundary. Proposed code: `company.stocktracking.export` (privileged, warehouse scope). Routes stay functions only until decided.
- D-048 default for review: the warehouses concerned by an export = requested or all, intersected with the caller's export warehouses; `X-Hasm-Partial-Scope` header and notice when anything is excluded.

## M-H numbering register
- Wiring: `AddHasmNumberingRegister()` (needs the ledger setup's `NumberingService`); `MapNumberingRegisterEndpoints()`.
- ACTIVATION BOUNDARY: `company.numbering.view` is a temporary fail-closed boundary (also for exports). Proposed code: `company.numbering.export` (not privileged, company scope). Routes stay functions only until decided.

## M-I document flow
- Wiring: `AddHasmDocumentFlow()` after the commercial setup; `MapDocumentFlowEndpoints()`.
- ACTIVATION BOUNDARY: `company.commercialdocs.view` (+ purchasing/sales view per type) is a temporary fail-closed boundary. Optional proposed code: `company.commercialdocs.flow` (not privileged, branch scope). Routes stay functions only until decided.

## (M-C note) 
- Cash transfers print only once approval exists (D-214 closed): in production every transfer answers 409 print_document_not_final.
