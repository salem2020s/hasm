# API contract: stock reservations (INERT)

Status: implemented INERT on the integration branch (D-647). Gate `ReservationGate(Enabled: false)` by default; routes are NOT mapped (`MapReservationEndpoints` is never called from `Program.cs`); no `ReservationService` or store is registered; there is NO production store, because no reservation table exists and no migration is authorized (exact-hash owner authorization, D-646 note). Owner basis: D-257, D-646 (Q-R1..Q-R9), Q-INV-006 Q-R7 ACCEPTED-CONDITIONAL. Business rules: `docs/PHASE-3.8C-RESERVATIONS-CONTRACT.md`.

## Code map
* `src/backend/Hasm.Infrastructure/Inventory/Reservations/ReservationModel.cs`: records, ports (`IReservationStore`, `IReservationPosition`, `IReservationAccess`, `IReservationPolicy`), codes, audit events 1134 (created) and 1135 (released).
* `.../ReservationService.cs`: create, release, list, available.
* `.../AccessServiceReservationAccess.cs`: production access adapter (warehouses where the user holds the code AND `company.stockbalance.view`). Unregistered.
* `src/backend/Hasm.Api/Company/ReservationEndpoints.cs`: endpoint class, unmapped.
* Tests: `tests/unit/Hasm.Infrastructure.Tests/Reservations/ReservationServiceTests.cs` (35 unit facts, run), `tests/integration/Hasm.Api.Tests/ReservationRoutesInertTests.cs` (1 fact, NOT RUN: needs the API test host).

## Routes (when activated; none mapped today)
| Method and path | Permission (warehouse scope) | Notes |
|---|---|---|
| `GET /api/v1/company/reservations?itemId&warehouseId&status=active (any other status value is 400)&offset&limit` | `company.reservations.view` (+ `company.stockbalance.view`) | restriction inside the query before total and paging; a mistyped filter is 400 |
| `GET /api/v1/company/reservations/available/{itemId}/{warehouseId}` | view | `{onHand, reserved, available}`: the single read model `onhand - active`, lock-free |
| `POST /api/v1/company/reservations` | `company.reservations.create` | body `{itemId, warehouseId, quantity, purposeRef?, reason, hours?}`; optional `Idempotency-Key` header |
| `POST /api/v1/company/reservations/{id}/release` | release code on the warehouse, or the creator (create code) | body `{reason}` |

## Reversal-shortfall resolution permissions (D-665; catalogue only, NOT wired)
The Q-R7 resolution workflow (docs/strategy/mig/RESERVATION-REVERSAL-RESOLUTION-DESIGN.md section 3) will use two separate warehouse-scoped codes: `company.reservations.resolve.request` (select reservations and reason) and `company.reservations.resolve.approve` (privileged; releases them so the reversal can post). The requester differs from the approver and from the reversal's author. No route enforces either code today and neither is in any preset.

## Behaviour
* Create decides INSIDE the position lock (read on-hand and the active sum after the lock, one transaction instant for expiry): active goods item only, not tracked (`tracking_reservation_not_supported`, Q-R3), no open negative obligation, warehouse active, quantity positive with at most 10 decimals, reason required (max 500), expiry mandatory (default 24 h, max 720 h, Q-R2; `expiry_invalid` as a `hours` field error), `insufficient_available_stock` when the quantity does not fit. Status: 200/201 mapped by the shared `CompanyConfigurationEndpoints.Map`; refusals are 409 with the stable code, validation 400, permission 403.
* Idempotency: keyed on the FULL request (item, warehouse, quantity, purpose, reason, requested span or "default"). The key is scoped to (company, actor) with a unique index on (created_by, idempotency_key); hours must be a whole number of minutes (tolerance 0.0001 minute). Same key, same actor and same request replays the stored row and consumes no availability; same key with any difference is `idempotency_key_reused`. Cross-pair races are closed by a unique index on the key (store returns false from `InsertAsync`).
* Release: reason required, audited once, idempotent (a non-active row returns its stored state; Expired and Consumed are returned as is). A row in a warehouse the caller cannot view is `reservation_not_found` (no disclosure). Release never takes the position lock and carries no If-Match: it is monotone and idempotent by compare-and-set (review L-3).
* No automatic consumption (Q-R4), one warehouse per reservation (Q-R5), no reservation by any document, no accounting effect, low-stock alert unchanged (Q-R6).
* There is deliberately NO override permission and no override route (Q-R7); the conflict-resolution design is `docs/strategy/RESERVATION-REVERSAL-CONFLICT-DESIGN.md` (design only).

## Schema need (migration NOT written, NOT authorized; for the draft in `claude/sql-drafts`)
Table `stock_reservation` (id, item, warehouse, `numeric(28,10)` quantity > 0, status, purpose_ref, reason, created_by/at, `expires_at timestamptz NOT NULL`, released_by/at/reason, idempotency_key with a UNIQUE index on (created_by, idempotency_key), request_fingerprint, revision) with a guard trigger (revision +1, immutable item/warehouse/quantity/creation stamps, status never returns to active, TRUNCATE refused), partial index on (item, warehouse) for active rows, runtime grants, the shared SQL expression `holds(expires_at) = status='active' AND expires_at > transaction_timestamp()`. Settings: no company-settings table exists, so default and maximum expiry are constants behind `IReservationPolicy`; a company setting needs a row or column (`reservation_default_hours`, `reservation_max_hours`) in the same migration or a settings migration. Warehouse deactivation refusal with active reservations is a code change in the warehouse service (contract 4.6, not done here).

## PostgreSQL facts: authored as a specification, NOT written as code, NOT RUN
These need the production store and the table, so they are listed with expected counts for the store slice (to be run only via `scripts/test-pg/cloud-validate.sh`; expected 12 facts in one class (fact 5 includes the cross-user case) `ReservationStorePostgresTests`):
1 two-session create race (N parallel, exactly those that fit); 2 create racing a stock issue on the same position (never both succeed; needs the guard); 3 create racing a release; 4 create racing a transfer-out, opposite lock orders, no deadlock; 5 same idempotency key from two sessions of the SAME user, one row, and from two different users, two rows (no cross-user replay, review M-1); 6 expiry by transaction instant, boundary equality; 7 long-transaction expiry case; 8 warehouse scope (A cannot see, create or release in B; branch assignment reaches nothing); 9 available equals the stock balance report minus active on randomized data; 10 audit event per create and release in the same transaction (rollback removes both); 11 guard trigger immutability and TRUNCATE refusal; 12 registry-wide scan: no document type, approval or conversion path creates a reservation.
