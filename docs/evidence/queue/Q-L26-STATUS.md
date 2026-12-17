# Q-L26 STATUS

- Work item: Q-L26 map the entity-lookup routes (N-4)
- Implementation owner: Claude Local (CLI)
- Responsible agent: Local agent A
- Working branch: local/q-l26-entity-lookup
- Scope: inventory of EntityLookupEndpoints; wire through a setup wrapper if WIRE-NOW; endpoint tests; pins/contract updates with reasons
- Reservations: Hasm.Api EntityLookup*Setup/Program.cs registration lines, wiring tests
- Status: DELIVERED (no code change: the routes were ALREADY MAPPED; the backlog row C3 is stale)

## Inventory (integration head ad2ff361a0ab)
- Already wired: `builder.Services.AddHasmEntityLookup()` (Program.cs line 78) and `app.MapEntityLookupEndpoints()` (line 219), added by commit `953ef0477` "map the N-4 entity lookup routes (N-4b), contract, route pin test, matrix discovery assertion". Setup wrapper `EntityLookupSetup` exists in `Hasm.Api/Company/EntityLookupEndpoints.cs` (singletons: `PostgresEntityLookupStore` over `CompanyDatabaseResolver`, `AccessEntityLookupPermissions`, `EntityLookupService`).
- Routes: GET `/api/v1/company/lookup/{kind}?q=&limit=&cursor=&scope=&lang=` and GET `/api/v1/company/lookup/{kind}/labels?ids=&scope=&lang=`; read-only, `RequireAuthorization`, `no-store`, company from the session only, unknown/repeated parameter or bad `limit`/`ids` -> 400, every refusal the same 403 `forbidden`, labels capped by `ListPaging.MaxIds` (100 per contract).
- Permissions: no new code; per-kind existing view codes judged inside the service. Migration: none needed. Contract `docs/api-contracts/entity-lookup.md` already says "Status: MAPPED (N-4b)" and matches the code (route table, 403 uniformity, 400 shape rule, 100-id cap): no mismatch found. Pins: `EntityLookupRouteTests` (positive pin of the two read-only routes), no "inert" pin remains. Opus need: none (read-only lookup of names/ids under existing view permissions).
- The stale statement is `docs/evidence/design/DESIGN-CLEARANCE-BACKLOG.md` row 3 / C3 ("EntityLookupEndpoints NOT mapped"): the report-kit pickers are therefore NOT blocked on mapping (Cloud request Q-L26-1).

## Executed (LOCAL EVIDENCE; flock -o, -nodeReuse:false, offline restore)
- Api.Tests filter `EntityLookup|EndpointAuthorizationInventory|PrivilegeRouteInventory`: 17 passed, 0 failed (covers 401 anonymous, 403 uniformity for every real kind on both routes with the store never called, route pin, services registered).
- PG: `local-pg-test.sh --class EntityLookupPostgresTests --expect EntityLookupPostgresTests=11` (11 facts counted from source before the run): LOCAL PG GATE PASS, 11/11, strict TRX (company isolation and paging live in this class).

## NOT RUN
Full Api/Infrastructure projects: no production or test file changed on this branch (docs only). Hosted CI.
