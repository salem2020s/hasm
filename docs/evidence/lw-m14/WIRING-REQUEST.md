# LW-M14 WIRING-REQUEST (for Cloud; Local never edits Program.cs)

Every group below is a pair of functions that exist and are tested but are NOT called anywhere. Nothing is wired by Local. Order follows the existing `Program.cs` style (services first, then maps). Each `AddHasm...` must come after the registration named in "after".

## Services (`builder.Services...`)
| Milestone | Line | After |
|---|---|---|
| M-A | `builder.Services.AddHasmDocumentMovementReport();` | commercial composition and report exporter |
| M-B | `builder.Services.AddHasmDailyTransactionReport();` | M-A |
| M-C | `builder.Services.AddHasmPrintSources();` | `builder.Services.AddHasmPrintApi();` (right after; it decorates the registered source and dictionary provider; idempotent) |
| M-D | `builder.Services.AddHasmCommercialPrintSource();` | `AddHasmPrintSources()` |
| M-E | `builder.Services.AddHasmBankReconciliationReport();` | `AddHasmBankReconciliationApi()` and `AddHasmCashAccounts()` |
| M-F | `builder.Services.AddHasmAllocationRead();` | `AddHasmReceivablesRead()` |
| M-G | `builder.Services.AddHasmTrackingReports();` | `AddHasmStockTracking()` |
| M-H | `builder.Services.AddHasmNumberingRegister();` | numbering service |
| M-I | `builder.Services.AddHasmDocumentFlow();` | commercial composition |

## Maps (`app...`)
```
app.MapDocumentMovementEndpoints();          // GET /api/v1/company/document-reports/movement
app.MapDailyTransactionEndpoints();          // GET /api/v1/company/document-reports/daily-transactions
app.MapPrintStandardTemplateEndpoints();     // GET /api/v1/company/print/standard-templates[/{documentType}/{paper}/{language}]
app.MapBankReconciliationReportEndpoints();  // GET /api/v1/company/bank-reconciliation/accounts/{bankAccountId}/report
app.MapAllocationReadEndpoints();            // GET /api/v1/company/receivables/allocation-suggestion, /allocations/{id}, /documents/{documentId}/allocations
app.MapTrackingReportEndpoints();            // GET /api/v1/company/stock-tracking/reports/balances|expiry-register|trace
app.MapNumberingRegisterEndpoints();         // GET /api/v1/company/numbering-register, /summary
app.MapDocumentFlowEndpoints();              // GET /api/v1/company/commercial-documents/{id}/flow
```
M-C adds no route (the existing print route serves the new types).

## Caveats
- Do NOT wire before the ACTIVATION BOUNDARY decisions in `CLOUD-REQUESTS.md` (new export/view codes) are taken. The routes use existing view permissions only as a temporary fail-closed boundary.
- Production composition registers only `purchase_order` (commercial) and `NoAllocatableDocumentTypes` (allocation); the surfaces are empty for other types by design.
- `Lw14RouteHardeningTests` mounts all eight map groups together on the real host; it shows the groups do not collide.
