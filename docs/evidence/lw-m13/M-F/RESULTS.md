# M-F RESULTS

Delivered: both routes, strict body, DI helper, contract.

Commands and results (seen):
- `dotnet build tests/integration/Hasm.Database.IntegrationTests --no-restore -v q | grep -E "error|Lw13"` (builds the Api project too): no errors.
- `dotnet test ... --no-build --filter FullyQualifiedName~SalesDocumentBodyTests`: 11 passed.
- `dotnet test ... --no-build --filter FullyQualifiedName~SalesDocumentRoutesNoDatabaseTests`: 1 passed.

NOT VERIFIED (N-1): `SalesDocumentEndpointTests` (2 facts) and `SalesDocumentIsolationTests` (1 fact) are authored and compile but were NOT executed. The test registry override (a later `AddSingleton<ICommercialDocumentTypeRegistry>` wins) is the same mechanism as `RegisterTestType`, unexecuted for this class.

Also added in M-E/M-F: `DirectHolder`/`CookieOfDirect` in `Lw13HttpTestBase` (permission rows inserted directly, as PHolder/SHolder do), because the mapping and sales codes are in no preset; M-E tests were switched to it.
