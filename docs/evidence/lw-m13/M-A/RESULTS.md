# M-A RESULTS: commercial reconciliation report endpoint

Delivered: `CommercialReconciliationEndpoints.cs` (DI helper `AddHasmCommercialReconciliation`, `MapCommercialReconciliationEndpoints`, public `Body` and `ParseQuery`), test support `Lw13EndpointTestSupport.cs`, tests, contract `docs/api-contracts/commercial-reconciliation.md`.

Commands and results:
- `dotnet build tests/integration/Hasm.Database.IntegrationTests/Hasm.Database.IntegrationTests.csproj --no-restore -v q` : 0 errors (existing warnings only; no warning from Lw13 files after fixes).
- `dotnet test ... --no-build --filter FullyQualifiedName~CommercialReconciliationBodyTests` : Passed 3, Failed 0.
- `dotnet test ... --no-build --filter FullyQualifiedName~Lw13RoutesNoDatabaseTests` : Passed 2, Failed 0 (route mounted behind authentication: 401 anonymous/forged, 405 wrong method).
- `local-pg-test.sh --class CommercialReconciliationEndpointTests --expect ...=4` : REFUSED, class not discoverable (NEEDS N-1). The 4 PostgreSQL tests are NOT VERIFIED.

NOT VERIFIED: the real-PostgreSQL class `CommercialReconciliationEndpointTests` (4 facts: auth/permission matrix, empty-company report + repeatable + nothing written, strict query, cross-company).
Decisions (D-048): default `asOf` = UTC date of the injected clock; permission judged before the query validation; unknown query keys refused.
