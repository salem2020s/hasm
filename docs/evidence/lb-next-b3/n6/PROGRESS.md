# P-SAL progress (LOCAL EVIDENCE)

| slice | status | source / tests |
|---|---|---|
| M-SAL-01 | DONE | Sales/MasterSalesDraftWorkflow.cs ConvertQuotationAsync; MasterSalesDraftWorkflowTests (6 incl. theory) |
| M-SAL-02 | DONE | Sales/MasterSalesFulfilmentService.cs; MasterSalesFulfilmentServiceTests (4) |
| M-SAL-03 | DONE | MasterSalesDraftWorkflow.CheckInvoiceLine over LineQuantityView; MasterSalesInvoiceBoundFlowTests (3) |
| M-SAL-04 | DONE | Sales/MasterSalesReturnApplication.cs; MasterSalesReturnApplicationTests (5) |
| M-SAL-05 | DONE | MasterSalesDraftWorkflow.ValidateTrackedDelivery; MasterSalesTrackingFlowTests (4) |
| M-SAL-06 | PARTIAL (proof by the existing Draft-only gate) | Behaviour today is protected by the existing GateAsync, which refuses every non-Draft document with document_not_draft; the SalesRepresentativeSeal call in SaveHeaderAsync is unreachable behind it at unit level, and MasterSalesManagementFlowTests proves only the pure seal/override components plus one STRUCTURAL source pin (not behavioural protection). The behavioural PostgreSQL test is pending under dependency N-8 (n6/REQUEST-sales-pg-seal-test.md) |
| M-SAL-07 | DONE | MasterSalesDraftWorkflow.PrepareApprovalAsync; MasterSalesApprovalPreparationTests (5 incl. theory) |

Sales namespace 147 passed, 0 skipped. Full Hasm.Infrastructure.Tests run: 7637 passed, 0 failed, 0 skipped.
No credit-limit, tax, expiry-on-return or commission rule was invented. Expiry on a tracked return is not decided (the existing planners do not decide it).

Cloud requests: adapters for ISalesDraftPort (CommercialDocumentService.CreateAsync), IQuotationReader, ISalesFulfilmentReader (CommercialDocumentService.GetAsync + DocumentLinkService.ListAsync), ISalesReturnFactsSource; the real approval call site already invokes ICreditLimitCheck inside CommercialDocumentService (protected, outside scope): M-SAL-07 proves the contract on the preparation composition only.
