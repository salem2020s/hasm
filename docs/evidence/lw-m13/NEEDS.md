# LW-M13 NEEDS (blockers and Cloud/owner items)

## N-1 (all milestones): the local PostgreSQL gate cannot discover test classes under `tests/integration/Hasm.Database.IntegrationTests/Lw13/`
- Where: `scripts/test-pg/local-pg-gate.js` `discoverSource()` reads only the TOP LEVEL `*.cs` files of the test project (`fs.readdirSync(srcDir)`, no recursion). The package brief fixes the only writable test directory as `Lw13/*`.
- Evidence: `bash scripts/test-pg/local-pg-test.sh --class CommercialReconciliationEndpointTests --expect CommercialReconciliationEndpointTests=4` -> `local-pg-gate: CommercialReconciliationEndpointTests: not a test class in the source` (exit 2, nothing built or started).
- Consequence: NO real-PostgreSQL class of this package could be EXECUTED by Local. They are authored, compile (`dotnet build --no-restore`), and are NOT VERIFIED against PostgreSQL. Every PG class count in the evidence files is the source-derived count, not an executed count.
- Done instead: (1) test classes use the project namespace `Hasm.Database.IntegrationTests` (the gate filter is `FullyQualifiedName~Hasm.Database.IntegrationTests.<Class>.`, a `.Lw13` namespace would not match either); (2) a no-database test class `Lw13RoutesNoDatabaseTests` (plain facts, executed with `dotnet test --filter`) proves that the routes are mounted behind the host authentication (401/405), and plain classes prove body mapping and parsers; (3) everything that needs a session or a company database is in PG classes, to be run by Cloud.
- How Cloud/owner can unblock: make `discoverSource()` recurse into subdirectories (walk `srcDir` recursively), or add the Lw13 files to a top-level path; then run each class with `local-pg-test.sh --class <Class> --expect <Class>=<N>`. The `PG-REGISTRY-REQUEST.md` lists the classes and counts.

## N-2: test-host route mounting
- Routes are not in `Program.cs` (Cloud wires them). The tests mount them with an `IStartupFilter` (`Lw13MountFilter`: `UseRouting` + `Map...` on the global route builder). The `Map...Endpoints` methods therefore take `IEndpointRouteBuilder` (a `WebApplication` is one: Cloud writes `app.MapXEndpoints();` as for the existing groups).
