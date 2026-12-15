# LW-M23 M-C wiring request (T-CASH-005, named amendment: ports only)

Delivered (inert, nothing wired): `src/backend/Hasm.Infrastructure/Cheques/Register/AuthorizedChequeService.cs` — permission wrapper over the existing `ChequeRegisterService` with a closed `IChequeWriteGate`. Tests: `tests/unit/Hasm.Infrastructure.Tests/Lw23/AuthorizedChequeServiceTests` (4 passed, static pins). No PostgreSQL behavioural test yet (open).

Codes (final catalogue, no new code, no preset grant): `company.cheques.register` (ordinary), `company.cheques.transition` (privileged), BRANCH scope. Order: 403 when held nowhere; 404 `branch_not_found` / `cheque_not_found` when the branch is not covered; 501-class `cheque_writes_not_enabled` (PreconditionFailed) while the gate is closed; then the unchanged service.

For Cloud: (1) HTTP routes (`POST /cheques`, `POST /cheques/{id}/transitions`) and the Add/Map functions are NOT written (policy routes not started); (2) register `cheque_writes_not_enabled`; (3) the gate stays closed until a reviewed decision; (4) no cheque state, identity or uniqueness change: Q-CASH-004/005/006 need Cloud's forward-fix migrations (recorded, not built); endorsement stays refused by the service.
