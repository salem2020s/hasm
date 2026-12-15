# LW-M21 M-D wiring request (Cloud)

1. In the Company endpoint composition call `services.AddHasmAllocationWrites()` after `AddHasmAllocationRead()` (closed gate by default; `src/backend/Hasm.Api/LocalWork/AllocationEndpoints.cs`).
2. Map `app.MapAllocationEndpoints()` only when Cloud decides to expose the routes (they answer 501 `allocation_writes_not_enabled` while the gate is closed).
3. Endpoint matrix rows (4 POST routes) and a pin update are Cloud's; see `lw-m21/ENDPOINT-MATRIX-REQUEST.md` and `docs/api-contracts/lw-allocation-writes.md`.
4. Opening the gate (`IAllocationWriteGate.IsOpen = true`) is activation: separate reviewed PR; Local never opens it. Production also needs a reviewed `IAllocatableDocumentTypes` registration (today `NoAllocatableDocumentTypes`).
5. Register `allocation_writes_not_enabled` in the error-code tables (messages AR/EN).
