# N-4b entity lookup route mapping report (2026-12-15)

Branch `claude/n4b-lookup-route-mapping` (from `origin/feature/batch-1-2-cloud`). Author: Claude Cloud implementation agent (Sonnet). NOT independently reviewed (Opus review follows). No SQL, migration, protected file, permission code or catalogue change.

## What mapping requires (classification)
| Item | Needed | Class | Done |
|---|---|---|---|
| DI `AddHasmEntityLookup()` (store, permissions, service) | yes | non-protected, `Program.cs` | yes |
| `app.MapEntityLookupEndpoints()` (group `RequireAuthorization()`) | yes | non-protected, `Program.cs` | yes |
| `EndpointAuthorizationInventoryTests` (protected + 401), `PrivilegeRouteInventoryTests` (non-GET only), `NotificationCenterRouteTests`, `ApiReferenceConformanceTests` (undocumented routes only counted) | no row needed; run, green | non-protected tests | verified |
| `EndpointReadPermissionMatrixTests` (PG project): the 401 / 403 / non-member loops discover the new GETs automatically (`{kind}` is filled with `balance-sheet`, an unknown kind, so a member without permission gets the uniform 403 before any input is judged; labels with no `ids` is a valid empty list, then 403) | no `Query` or `OpenToAnyMember` entry needed; discovery assertion added | non-protected test file | added, PG not run |
| `EndpointPermissionMatrixTests` / constraint matrices | mutating routes only: not affected | non-protected | n/a |
| Permission catalogue, presets, `PrivilegedAccess`, `ApprovalRouting` | no new code, read-only routes | protected | untouched |
| OpenAPI / route-inventory generated file, error-code scan | none gate routes (`docs/api-reference/ROUTE-INDEX.md` is generated documentation, undocumented routes are only counted; the contract `docs/api-contracts/entity-lookup.md` now covers them) | non-protected | contract added |
| `.github/workflows/backend.yml` expected-count registry, `tools/verify/pg-shard-weights.json` | only for the PG fact class `EntityLookupPostgresTests` (11) from the existing patch `pg-tests-n4-entity-lookup.patch`, a separate step; mapping itself needs no registry change | protected (backend.yml registry bookkeeping is DP-02 standing, shard weights are `tools/verify`) | untouched; no patch file needed |

Review M-1 follow-up: `EntityLookupRefusalMappingTests` (2 facts, no database) drive the real service and the live result mapper for all 11 real kinds and every refusal cause; mutation M3 (refusal as 404 unknown_kind) turns both red; real-kind paths added to the PG matrix (build only).

Result: the protected set required BY MAPPING is empty, so the routes are live and no `n4b-route-registry.patch` was produced.

## Tests run (nice, Api.Tests only, no PostgreSQL)
`EntityLookupRouteTests` (new: exact pinned 2 GET routes, all authenticated, no write method; registrations; anonymous 401 for 3 paths incl. an unknown kind), plus `EndpointAuthorizationInventoryTests`, `NotificationCenterRouteTests`, `PrivilegeRouteInventoryTests`, `ApiReferenceConformanceTests`, `ReservationRoutesInertTests`: 23 passed, 0 failed. `Hasm.Database.IntegrationTests` compiled; the matrix facts are NOT executed (PostgreSQL: `scripts/test-pg/cloud-validate.sh`, lead). Company scoping and uniform 403 over real data stay proven by the existing `EntityLookupTests` (unit) and the PG matrix run.
