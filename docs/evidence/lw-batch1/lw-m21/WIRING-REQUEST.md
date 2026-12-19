# LW-M21 M-D wiring request (Cloud)

1. In the Company endpoint composition call `services.AddHasmAllocationWrites()` after `AddHasmAllocationRead()` (closed gate by default; `src/backend/Hasm.Api/LocalWork/AllocationEndpoints.cs`).
2. Map `app.MapAllocationEndpoints()` only when Cloud decides to expose the routes (they answer 501 `allocation_writes_not_enabled` while the gate is closed).
3. Endpoint matrix rows (4 POST routes) and a pin update are Cloud's; see `lw-m21/ENDPOINT-MATRIX-REQUEST.md` and `docs/api-contracts/lw-allocation-writes.md`.
4. Opening the gate (`IAllocationWriteGate.IsOpen = true`) is activation: separate reviewed PR; Local never opens it. Production also needs a reviewed `IAllocatableDocumentTypes` registration (today `NoAllocatableDocumentTypes`).
5. Register `allocation_writes_not_enabled` and `allocation_approval_not_authorized` in the error-code tables (messages AR/EN).
6. D-637: `company.allocations.allocate` only prepares/requests. Approval goes through the port `IAllocationApprovalAuthority`; the production default (`UnavailableAllocationApprovalAuthority`) denies everyone (403, fail closed). Cloud supplies the real independent financial-approval adapter in a reviewed PR; it must refuse the requester (no self-approval). Local does not implement or open it.

Cloud note (integration review L-d/L-f, 2026-12-15; Local text above is unchanged): the approved `IAllocationApprovalAuthority` supplied for item 6 MUST scope BOTH the target document branch and the source (voucher or document) branch of the allocation request being approved, and MUST fail closed (deny) when either branch is not covered or cannot be resolved. `AuthorizedAllocationService.ApproveAsync` has no permission code of its own (D-637) and relies entirely on that authority, so this is a wiring condition for activating approval.
