# WIRING-REQUEST (M-B) for Hasm.Api/Program.cs

```
builder.Services.AddHasmBankReconciliationApi();
builder.Services.AddHasmRecurringApi();
app.MapHasmBankReconciliationApi();
app.MapHasmRecurringApi();
```
(Add* with the other service registrations; Map* inside the authenticated mapping section.) No `IStatementSourceStore` is registered: import answers 501 until N-320-4 is decided.
