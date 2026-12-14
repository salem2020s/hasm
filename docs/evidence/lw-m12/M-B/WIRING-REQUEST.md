# WIRING-REQUEST (M-B) for Hasm.Api/Program.cs

```
builder.Services.AddHasmBankReconciliationApi();   // with the other Add... calls
app.MapHasmBankReconciliationApi();                // inside the authenticated endpoint mapping section
```
No `IStatementSourceStore` is registered: import answers 501 until a decision (N-320-4) provides one.
