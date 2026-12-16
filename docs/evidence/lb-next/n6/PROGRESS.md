# P-SAL progress (LOCAL EVIDENCE)

| slice | status | source / tests |
|---|---|---|
| M-SAL-01 | DONE | Sales/MasterSalesDraftWorkflow.cs ConvertQuotationAsync; MasterSalesDraftWorkflowTests (6 incl. theory) |
| M-SAL-02 | DONE | Sales/MasterSalesFulfilmentService.cs; MasterSalesFulfilmentServiceTests (4) |
| M-SAL-03 | DONE | MasterSalesDraftWorkflow.CheckInvoiceLine over LineQuantityView; MasterSalesInvoiceBoundFlowTests (3) |
| M-SAL-04 | DONE | Sales/MasterSalesReturnApplication.cs; MasterSalesReturnApplicationTests (5) |
| M-SAL-05 | DONE | MasterSalesDraftWorkflow.ValidateTrackedDelivery; MasterSalesTrackingFlowTests (4) |
| M-SAL-06 | DONE | SalesDocumentService.SaveHeaderAsync now routes the representative through SalesRepresentativeSeal (GateAsync returns the status); MasterSalesManagementFlowTests (8 incl. theory). The store path needs PostgreSQL to run; compile + source check only here (N-1 covers PG) |
| M-SAL-07 | DONE | MasterSalesDraftWorkflow.PrepareApprovalAsync; MasterSalesApprovalPreparationTests (5 incl. theory) |

Sales namespace 147 passed, 0 skipped. Full Hasm.Infrastructure.Tests run: 7637 passed, 0 failed, 0 skipped.
No credit-limit, tax, expiry-on-return or commission rule was invented. Expiry on a tracked return is not decided (the existing planners do not decide it).

Cloud requests: adapters for ISalesDraftPort (CommercialDocumentService.CreateAsync), IQuotationReader, ISalesFulfilmentReader (CommercialDocumentService.GetAsync + DocumentLinkService.ListAsync), ISalesReturnFactsSource; the real approval call site already invokes ICreditLimitCheck inside CommercialDocumentService (protected, outside scope): M-SAL-07 proves the contract on the preparation composition only.
