# M-E RESULTS

Delivered: all 10 routes (reads, draft writes, approve/reject), strict bodies, no delete route, DI helper, contract.

Commands and results (seen):
- `dotnet build src/backend/Hasm.Api --no-restore -v q | grep -E "error|PurchaseAccountingEndpoints"`: no errors.
- `dotnet build tests/integration/Hasm.Database.IntegrationTests --no-restore -v q | grep -E "error|Lw13"`: no errors.
- `dotnet test ... --no-build --filter FullyQualifiedName~PurchaseAccountingBodyTests`: 18 passed.
- `dotnet test ... --no-build --filter FullyQualifiedName~PurchaseAccountingRoutesNoDatabaseTests`: 1 passed.

NOT VERIFIED (N-1: the local PG gate does not discover classes under `Lw13/`): `PurchaseAccountingEndpointTests` (3 facts) and `PurchaseAccountingIsolationTests` (1 fact) are authored and compile but were NOT executed. The exact error strings of the migration-0066 account rule (beyond the field name) are asserted only for structure codes.

Decisions (D-048): revision fence is 428/400/412 per repo convention (not 409 stale_revision); a body failure for a caller without the permission answers 403 first (service probed with a null input, which writes nothing).
