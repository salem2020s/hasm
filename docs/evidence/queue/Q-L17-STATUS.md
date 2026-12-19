# Q-L17 STATUS

- Work item: Q-L17 backend wiring and functional completion
- Implementation owner: Claude Local (CLI)
- Responsible agent: Local agent A (under the Local lead)
- Working branch: local/q-l17-backend-wiring
- Starting commit: 8778874d3505 (origin/feature/batch-1-2-cloud HEAD)
- Scope: (1) register PgAdvisoryRecurringLeaseStore and host RecurringTickDriver (OFF by default; retry route stays 501, D-663); (2) inventory of written-but-unwired backend services (docs/evidence/queue/q-l17/WIRING-INVENTORY.md) and wiring of WIRE-NOW items, one commit each, Opus-review items in separate marked commits.
- Reservations (single writer): src/backend/Hasm.Api/Program.cs, src/backend/Hasm.Api/**/*ApiSetup.cs, Map/Add registration lines, new wiring tests.
- Not touched: protected files, migrations, PermissionCatalog/presets/PrivilegedAccess, D-214 posting, D-569 licensing, backend.yml registry, Codex UI.
- Start UTC: 2026-12-17
- Status: DELIVERED (Cloud owns review, Opus items, registry, integration)

## Delivered (commits on this branch)
1. Q-L2 wiring: `src/backend/Hasm.Api/Company/RecurringSchedulerApiSetup.cs` (`AddHasmRecurringScheduler`, called from Program.cs): `PgAdvisoryRecurringLeaseStore` (one dedicated unpooled, already-open system-DB connection per lease), `RecurringScheduler` over `RecurringRunLedgerStore` with the UNREGISTERED document factory (nothing is produced), `RecurringTickDriver` (companies = Ready companies; `SqlRecurringTemplateStore` per company), `RecurringTickHostedService` OFF by default (`Recurring:Scheduler:Enabled` must be exactly "true" AND `Recurring:Scheduler:ActorUserId` a valid id; interval clamp 30 s..24 h). Retry route untouched (501). All singletons; nothing connects at start-up.
2. Offline drafts: `src/backend/Hasm.Api/LocalWork/OfflineDraftsApiSetup.cs` (`AddHasmOfflineDrafts`, `MapHasmOfflineDrafts`), the two dry-run routes now mapped; no write, no new permission code, licence gate not touched. Pins changed deliberately: `OfflineDraftTests.Contract_routes_exist_in_the_endpoint_class_and_it_is_mapped_through_the_setup_wrapper`; `OfflineDraftEndpointsInertTests` (3) replaced by `OfflineDraftEndpointsWiringTests` (6).
3. Inventory: `docs/evidence/queue/q-l17/WIRING-INVENTORY.md` (everything else BLOCKED with reason). No Opus-marked wiring commit was made: every accounting item is BLOCKED.

## Executed (LOCAL EVIDENCE, offline restore, `flock -o`, `-nodeReuse:false -p:UseSharedCompilation=false`)
- Expected written first: `RecurringSchedulerWiringTests` 3, `OfflineDraftEndpointsWiringTests` 6, PG `PgAdvisoryRecurringLeaseTests=5` (file has 5 facts; Q-L2 STATUS said 4, Cloud M-1 added one), `RecurringRequeuePgTests=3`.
- Api.Tests filter (new wiring classes + EndpointAuthorizationInventory + PrivilegeRouteInventory): 19 passed, 0 failed (after fixing my own 401 probe to send the CSRF header `X-Hasm-Request`).
- Infrastructure.Tests filter `OfflineDraft|Recurring`: 351 passed, 0 failed, 0 skipped.
- `local-pg-test.sh --class PgAdvisoryRecurringLeaseTests --class RecurringRequeuePgTests --expect ...=5 / =3`: LOCAL PG GATE PASS (strict TRX).
- Full Hasm.Api.Tests: 499 passed, 0 failed, 0 skipped.
- Full Hasm.Infrastructure.Tests: 8411 passed, 1 FAILED, 2 skipped (the two skips are Windows-only NTFS tests). Failure: `PhysicalEventSchemaDerivationTests.No_application_code_writes_or_reads_the_physical_event_tables_production_is_inert_until_the_wiring_slices` names `Hasm.Infrastructure/Purchasing/SqlGrniReadSession.cs`, a file this branch does not touch (diff vs the integration head touches only Hasm.Api + tests); judged pre-existing on the integration head but NOT verified on a clean checkout of it. Cloud request filed.

## NOT RUN
Hosted CI; enabling the scheduler against a real company database (no factory, no actor approved); authenticated success path of the offline-draft routes through the HTTP host (service-level PG tests exist: `OfflineDraftDatabaseTests`, not re-run here); Rust/desktop/frontend.

## Pre-existing failure confirmed (follow-up)
Clean detached worktree of integration head `fc05fa42d13a` (origin/feature/batch-1-2-cloud, no Q-L17 change): `dotnet test tests/unit/Hasm.Infrastructure.Tests --filter FullyQualifiedName~PhysicalEventSchemaDerivationTests` (offline restore, flock -o, -nodeReuse:false): Failed 1, Passed 6, Total 7; the failing test is `No_application_code_writes_or_reads_the_physical_event_tables_production_is_inert_until_the_wiring_slices` (same as on the Q-L17 branch). It is therefore PRE-EXISTING on the integration head, not caused by Q-L17 (supersedes "not verified on a clean checkout").
