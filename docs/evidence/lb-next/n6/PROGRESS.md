# P-SAL progress (LOCAL EVIDENCE)

| slice | status | evidence |
|---|---|---|
| M2-SAL-01 | DONE (unit) | `Master2SalesDraftAdapter : ISalesDraftPort` over boundary `IMaster2SalesDraftService` (+ `Master2CommercialDocumentDraftService` -> `CommercialDocumentService.CreateAsync`). Master2SalesDraftAdapterTests 5/5 (incl. composition into `MasterSalesDraftWorkflow.ConvertQuotationAsync`). Result is the service result unchanged (same instance); only empty actor/company refuse locally (`sales_draft_scope_invalid`); input type has no price/tax member (asserted). Mutation: scope guard removed and key nulled: 3 tests failed; reverted. |
| M2-SAL-02 | DONE (unit) | `Master2QuotationReader : IQuotationReader` over delegate `Master2QuotationDocumentRead` (= `CommercialDocumentService.GetAsync(companyId, id)`) and an explicit `Master2QuotationBranchScope` (absent/empty scope reads nothing and does not touch the store). Master2QuotationReaderTests 6/6. Unknown, other company, non-quotation, out-of-branch: all null. Status comes from the stored document. Mutation: branch check removed failed 1 test; reverted. The branch scope is a constructor input because `IQuotationReader` has no caller argument: Cloud wiring builds one reader per authorized caller scope. |
| M2-SAL-07 | NOT-STARTED | Stage 2 |
| M2-SAL-08 | NOT-STARTED | Stage 2 |
