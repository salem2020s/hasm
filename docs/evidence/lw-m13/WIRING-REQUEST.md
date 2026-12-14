# WIRING REQUEST (Cloud edits `Program.cs`)

Order style of the existing groups: services first, then `app.Map...`. All Map methods take `IEndpointRouteBuilder` (call on `app` as usual).

```csharp
// services
builder.Services.AddHasmCommercialReconciliation();   // M-A
builder.Services.AddHasmInterBranch();                // M-C
builder.Services.AddHasmPurchaseDocuments();          // M-D
builder.Services.AddHasmPurchaseAccounting();         // M-E
builder.Services.AddHasmSalesDocuments();             // M-F  (inert: no sales type is registered)
// M-B (templates) needs no service registration

// endpoints
app.MapCommercialReconciliationEndpoints();   // M-A  /api/v1/company/commercial-reconciliation
app.MapMigrationTemplateEndpoints();          // M-B  /api/v1/company/data-migration/templates
app.MapInterBranchEndpoints();                // M-C  /api/v1/company/inter-branch/clearing-balance
app.MapPurchaseDocumentEndpoints();           // M-D  /api/v1/company/purchase-documents
app.MapPurchaseAccountingEndpoints();         // M-E  /api/v1/company/purchase-accounting
app.MapSalesDocumentEndpoints();              // M-F  /api/v1/company/sales-documents
```

Prerequisites already registered by the existing composition (the helpers resolve them): `CompanyDatabaseResolver`, `CompanyAuditedTransactions`, `AccessService`, `TimeProvider`, `ICommercialDocumentTypeRegistry`, `PricingConfigService`, `LedgerReportManagementService` (M-C), `ICommercialPhysicalEffectRegistry` (M-A). Milestones are independent: any subset may be wired. M-D and M-F need the two existing pins updated first (NEEDS N-3).
