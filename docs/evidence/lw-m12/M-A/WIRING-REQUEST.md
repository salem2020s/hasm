# WIRING-REQUEST (M-A): `src/backend/Hasm.Api/Program.cs` (Cloud-owned, LW-M6 lines also edit it)

Add next to `builder.Services.AddHasmStockBalances();`:
```csharp
builder.Services.AddHasmPrintApi();
```
and with the other `Map...` calls:
```csharp
app.MapHasmPrintApi();
```
Prerequisites: `JournalService` and `CashVoucherService` are already registered (they are resolved lazily when printing). `AddHasmPrintApi` registers `PrintTemplateService`, the dictionaries, the scoped principal source and `IPrintAccess` (`SessionPrintAccess`).
Also: `EndpointAuthorizationInventoryTests` (Api.Tests) lists every mapped route: add the 9 routes of `/api/v1/company/print/*` there (all `RequireAuthorization`). Not edited by Local (existing test).
