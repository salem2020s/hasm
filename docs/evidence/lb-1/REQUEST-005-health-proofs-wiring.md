# REQUEST-005 full health check adapters and dispatch (item e) - PENDING-CLOUD

What: (1) implement `IUpdateHealthProofs` (Updates/UpdateFullHealthCheck.cs) with adapters outside `Updates/`: `CatalogPrivilegesAsync` (privilege/catalog proof; Cloud+Opus, shares logic with the `runtime_grants_after_migration` work), `AuditHeadsAsync` over audit-verify (system + each company stream, head equals anchored head), `KeyIdsAsync` over the key-id readers / key inventory (D-138), `NewBinaryHealthAsync` running the NEW tool's health mode.
(2) There is NO new-binary health command today: add a `Hasm.Admin/Program.cs` dispatch case (e.g. `update-health`), its `IsValid` entry and an `ApprovalRouting.AdminCommands` classification (enforced by `PrivilegeRoutingTests`).
(3) Compose: in `UpdateDatabasePorts.CreateAsync` (`UpdateDatabasePorts.cs` line ~21) replace `new UpdateDatabaseHealthCheck(ops)` by `new UpdateFullHealthCheck(ops, proofs)`; the health step journals `FailureCode` (via `IUpdateHealthFailureCode`) instead of `health_check_failed`. Add the proofs parameter to `CreateAsync` and its call in `Program.cs` (~1386).
(4) Remove `full_health_check` from `UnbuiltPrerequisites` in that change.
Behavior pinned by `UpdateFullHealthCheckTests`: order schema gate, catalog, audit, keys, binary; first failure stops; exception, null proof or blank code fail closed; no proof port is ever skipped.
