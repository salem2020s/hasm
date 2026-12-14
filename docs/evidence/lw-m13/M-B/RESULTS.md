# M-B RESULTS: 3.27 M3 template download endpoint

Delivered: `MigrationTemplateEndpoints.cs` (`MapMigrationTemplateEndpoints`, public `ListBody`, `FindTemplate`, `FileName`, `ParseDownloadQuery`), unit tests `tests/unit/.../Lw13/MigrationTemplateDownloadTests.cs`, integration-project tests `MigrationTemplateEndpointTests.cs` (3 classes), contract.

Commands and results:
- `dotnet build` unit project and integration project (`--no-restore -v q`): 0 errors.
- `dotnet test tests/unit/Hasm.Infrastructure.Tests ... --filter FullyQualifiedName~Lw13`: Passed 14, Failed 0.
- `dotnet test tests/integration/Hasm.Database.IntegrationTests ... --filter FullyQualifiedName~MigrationTemplateEndpointBodyTests`: Passed 23. `~MigrationTemplateRoutesNoDatabaseTests`: Passed 9 (401 for anonymous/forged incl. hostile paths, 405 for wrong methods).
- PostgreSQL class `MigrationTemplateEndpointTests` (4 facts): NOT EXECUTED (NEEDS N-1). NOT VERIFIED.

Decisions (D-048): permission `company.imports.upload` company scope (brief default); permission judged before code/query; exact case-sensitive code; list takes no query.
