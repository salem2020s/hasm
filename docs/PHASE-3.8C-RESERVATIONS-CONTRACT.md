# Phase 3.8C reservations: the stock-allocation contract (design)

Status: DESIGN PROPOSAL (team, 2026-12-09), docs only. No code, no test, no migration file, no decision row, nothing activated. Backlog item A-10 (`docs/ROADMAP-BACKLOG-2026-12-08.md`, section 1). Nothing here is an owner decision; every business-visible choice the sources leave open is in section 11 with a fail-closed default and is marked OPEN. Pattern: `docs/PHASE-3.13-S4D-5B-DESIGN.md`.

Sources read: D-257 (owner, 2026-11-22), D-200 (Q2) and D-077 (quotes and orders have no effect), D-300 (d) (available quantity) in `docs/DECISIONS.md`; `docs/PHASE-3.8C-IMPLEMENTATION-PLAN.md` sections 9, 10, 11 (OQ-4); `docs/PHASE-3.8C-DESIGN.md` (T11, CT24, line 66 and line 254); `docs/ACCOUNTING-REFERENCE-PLAYBOOK.md` AR-04 (cost formula versus lot or serial identity); code named in section 3 with file and line. Items not read are marked NOT VERIFIED.

## 1. Conclusion

1. A reservation is a quantity of one item held in one warehouse for a named purpose. It has NO accounting effect: no journal, no cost entry, no ledger movement, no change of any cost position (AR-04: the cost ledger is independent of identity and holds; D-300 (e) pattern: "nothing writes stock, costing or ledger tables").
2. Available stock = physical on-hand of the cost position (the quantity of the stock balances report) minus the quantity of the ACTIVE reservations of that item and warehouse. Never below zero by construction (section 5).
3. "Never oversubscribe" (D-257) is enforced in the database transaction, not in the screen: creation takes the cost position lock `FOR UPDATE` (the same lock every stock posting takes), reads on-hand and the active sum, and inserts only if the new quantity fits. Stock-reducing postings must also respect reservations (section 6), otherwise a later issue could leave reserved quantity uncovered; that needs a change in the costing engine and is the main implementation risk.
4. No document reserves silently (D-257, D-200, D-077). A reservation exists only through the explicit reservation operation of section 4, by a user holding the reservation permission. Quotes, orders, deliveries and every other document keep their current behaviour.
5. Implementation does NOT fit without a migration (section 9): no reservation table or column exists today. An additive company migration is required (number allocated in `docs/INTEGRATION-STATUS.md` first). It is designed additively (new table, new permission codes, new triggers), but the engine change in item 3 is code in a protected-sensitive area (costing) and needs the comprehensive checks.
6. CT24 stays in force for the whole lot/serial/expiry track (plan section 10: "T11/CT24 stay in force through S6"). Reservations ship as a separate, later track; CT24's assertion set is not weakened, it stays scoped to the tracking types and tables it names (section 10).

## 2. Scope

In: the stock-allocation contract of D-257: creation, release, expiry, concurrency, warehouse restrictions, available-stock calculation.

Out (each needs its own decision or design): automatic reservation by any document (forbidden until specified, D-257); reserving by lot or serial (section 11, Q-R3); reservation of services or non-stock items; replenishment or purchase suggestions (D-300 (e)); backorder or allocation priority rules between competing demands; accounting of any kind; the UI (a separate Codex-track task after the API contract is registered in `docs/COORDINATION.md`; Claude owns the API and the database).

## 3. Current state (VERIFIED by reading)

| # | Fact | Evidence |
|---|---|---|
| F1 | No reservation, allocation or reserved-quantity column or table exists in source or migrations; the only hits for "reservation" are comments stating that something is NOT a reservation. | `grep -rniE "reservation|reservedquant"` over `src` returns only comments: `CompanyDatabase/Migrations/0045_company_execution_integrity.sql:25` ("CommercialLineSource ... is not a link and not a reservation: no derived quantity reads it"), `0047_company_min_stock.sql:7`, `Inventory/MinStock.cs:30`, `Commercial/CommercialDocumentService.Sources.cs:71` |
| F2 | Latest company migration in the tree is 0063. | `src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/0063_company_stocktake_tracking_count.sql` |
| F3 | Physical on-hand is the signed sum of the cost ledger entries per item and warehouse (the stock balances report); the low-stock alert reads the same figure through the position and the (position, seq) index. | `Inventory/StockBalance.cs:86-87` (`SUM(e.Direction * e.Quantity)` grouped by item, warehouse), `Inventory/MinStock.cs:186-187` |
| F4 | `availableQuantity` is `null` with reason `reservations_not_implemented` today, and D-300 (d) records a DEPENDENCY on this contract to define it. | `Inventory/MinStock.cs:30,46`, `Api/Company/MinStockEndpoints.cs:66`, D-300 (d) |
| F5 | The costing engine locks every cost position it touches with `SELECT ... FOR UPDATE`, in the deterministic order warehouse, then item, inside the caller's transaction. | `Costing/InventoryCostingService.cs:204-206` (order), `:227` (the lock), `:29` (documented contract), `:239-246` (`LockPositionsInWorkAsync`) |
| F6 | Stock never goes negative: an issue above on-hand is refused `insufficient_stock`; an outflow also checks the position after the movement. | `Costing/InventoryCostingService.cs:261`, `:378` |
| F7 | While a negative-stock obligation is open for an item and warehouse the position holds nothing and inflows are refused (`negative_obligation_open`). | `Costing/InventoryCostingService.cs:262-267` |
| F8 | Tracked (lot, serial, expiry) items: the position lock comes first, then lot rows (guarded UPDATE that refuses an overdraft) and serial rows `FOR UPDATE` in a deterministic (item, lot or serial) order. | `Inventory/TrackingLedger.cs:16-18`, `:136-137`, `:155`, `:188` |
| F9 | Warehouse visibility is warehouse-scoped (`company.stockbalance.view`, applied inside every query before paging) and a deactivated warehouse is a real state (`IsActive`). A BRANCH assignment of `company.stockbalance` reaches no warehouse. | D-300 (c); `Inventory/StockBalance.cs:72-74`; `Inventory/MinStock.cs:105,187` |
| F10 | CT24 exists as two tests scoped to the tracking types and tables. | `tests/integration/Hasm.Database.IntegrationTests/TrackedReceiptTests.cs:359-369`, `TrackingActivationTests.cs:124-129`; design lines `docs/PHASE-3.8C-DESIGN.md:66`, `:254` |
| F11 | Quotes and orders reserve nothing (owner D-200 Q2, as built D-077); `CommercialLineSource` is advisory only. | D-200, D-077; `0045_company_execution_integrity.sql:25` |

NOT VERIFIED: the exact lock sequence of every stock-posting caller (documents, adjustments, stocktakes, transfers) beyond `InventoryCostingService` and `TrackingLedger`; the permission catalog layout for a new warehouse-scoped code (`Access/PermissionCatalog.cs` not read in detail); whether any runtime grant rule would block a new table (`CompanyDatabase/CompanyRuntimePrivileges.cs:96` shows the per-table grant list pattern only).

## 4. The contract

### 4.1 Reservation record (proposal)

One row per reservation: id, item, warehouse, base-unit quantity (positive, decimals of the base unit, same precision as stock quantities, `numeric(28,10)` as for D-300), status (`active`, `released`, `expired`, `consumed`), purpose reference (free reference to an approved document line the user names, or none), reason text, created by and at, expiry instant (see 4.3), released by and at, revision. Status changes are append-style: a row never returns to `active`; a correction is a new reservation. The row is guarded by a trigger in the style of D-300 (revision rises by one, item, warehouse, quantity and creation stamps immutable, TRUNCATE refused). Goods items only (`ItemType = 1`, as D-300 (b)); services refused.

### 4.2 Creation

Preconditions, all refused with stable codes in the same transaction: item is an active goods item; warehouse exists and is active; caller holds the reservation permission on that warehouse; quantity positive within precision; available (section 5) is at least the quantity (`insufficient_available_stock`); item is not tracked, unless Q-R3 is answered (default: tracked items refused, `tracking_reservation_not_supported`); no open negative-stock obligation for the pair (F7; default refuse). An idempotency key follows the engine pattern (same key and content replays, same key other content `idempotency_key_reused`; `InventoryCostingService.cs:29` documents the engine's rule; the reservation reuses the convention, NOT the engine).

Explicit only: the operation is invoked by a user action naming item, warehouse and quantity. No document transition, approval, save or conversion calls it (D-257, D-200).

### 4.3 Expiry

A reservation has a mandatory expiry instant (company setting `reservation_default_hours`, per-reservation override within a company maximum; OPEN values Q-R2). Expiry is a derived state: a reservation counts toward the active sum only while `expires_at > now()`, evaluated inside the same statement that computes available (section 5), so an expired reservation stops holding stock without any job having run. A housekeeping step may later mark rows `expired` for display; correctness never depends on it. A reservation without an expiry is refused in the default design (Q-R2).

### 4.4 Release

Release is explicit by the creator or a user with the release permission on the warehouse, reason required, audited, idempotent (releasing a non-active reservation returns the stored state). Release only lowers the active sum; it cannot oversubscribe anything.

### 4.5 Consumption

Whether a reservation is consumed by a later posting (a delivery or issue that fulfils it) is a business workflow the sources do not define; it is Q-R4. Default (fail closed): no automatic consumption; a user releases the reservation and then posts the issue, and the issue is subject to section 6.

### 4.6 Warehouse restrictions

A reservation names exactly one warehouse; it never moves with a transfer; cross-warehouse allocation does not exist (Q-R5 default). Creation, release and reads are warehouse-scoped exactly as stock balances (F9): visibility is applied inside every query before paging and totals; a branch assignment reaches no warehouse (existing behaviour, unchanged). A warehouse cannot be deactivated while it has active reservations (default; the existing deactivation path must gain the check, NOT VERIFIED where it lives).

## 5. Available stock

`available(item, warehouse) = onhand − Σ quantity of reservations with status active and expires_at > now()`, where `onhand` is the physical position quantity (F3, F5).

* Single read model, one SQL expression, used by creation, by the posting guard of section 6 and by every display (the stock balance report, the low-stock widget). D-300 (d): the widget then shows available instead of "not tracked (no reservations yet)"; the alert rule itself stays on PHYSICAL on-hand unless the owner decides otherwise (Q-R6; D-300 (b) is an approved rule and is not changed here).
* Reads that display available take no lock; only creation and the posting guard take the position lock (F5), which is what makes them exact.
* Invariant R1: for every item and warehouse and at every commit, `Σ active reservations <= onhand`. Reservation never reduces `onhand`.

## 6. Concurrency and lock order

The single serialization point is the cost position row, the lock every stock posting already takes (F5).

1. Reservation creation: begin transaction; ensure the position exists; `SELECT ... FOR UPDATE` on the position (the engine's `LockPositionsInWorkAsync`-style call, `InventoryCostingService.cs:239-246`); compute onhand and the active sum; insert if it fits. Multiple pairs in one operation (not offered by default) lock in the engine order warehouse, then item (`:206`).
2. Release and expiry never take the position lock (they only lower the sum), so they cannot deadlock with postings; a release racing a creation at worst makes the creator refuse conservatively (the creator saw the lock, then the released row, then fits).
3. Stock-reducing postings (issue, transfer-out, adjustment decrease, stocktake shortage, reversal of a receipt): after the engine took the position lock, and BEFORE the entry is appended, the posting path must verify `onhand_after >= active reservations` and otherwise refuse `stock_reserved` (new code). The natural place is beside the existing `insufficient_stock` check (`InventoryCostingService.cs:261` and `:378`). Tracked-item postings keep the order: position lock, then lot and serial rows (F8); reservations add no lock beyond the position.
4. Lock order overall: position lock (warehouse, item) -> (tracked only) lot and serial rows in the existing order -> reservation rows touched by the operation, by id ascending. No reservation operation may take a position lock after a reservation row lock.
5. A posting that is NOT allowed to be refused (for example a reversal that the system must complete) is Q-R7; default: refuse with `stock_reserved` and let the user release first. Fail closed, never silently release.
6. Isolation: READ COMMITTED as elsewhere; correctness comes from the lock plus reading the sum after the lock, not from SERIALIZABLE.

## 7. Idempotency, audit, permissions

Audit events per create and release (new event numbers allocated at implementation, like 1132/1133 in D-300). Permissions: new codes `company.reservations.view`, `.create`, `.release` scoped to warehouses like `company.stockbalance` (names are a proposal; allocation in the permission catalog at implementation, NOT VERIFIED against `PermissionCatalog.cs`). Viewing reservations needs `company.stockbalance.view` on the warehouse as well. Neither client may bypass them (shared server rules, CLAUDE.md).

## 8. Interaction with existing capabilities

* Lots, serials, expiry (3.8C): unchanged; reservations of tracked items are out by default (Q-R3). CT24 keeps asserting no reserved quantity on tracking types.
* Commercial documents (3.13): quotes, orders, deliveries, invoices create no reservation; `CommercialLineSource` is never read as a reservation (F11).
* Stock adjustments and stocktakes: shortages are subject to section 6 item 3.
* Negative stock: the obligation rule (F7) is unchanged; reservations never create or settle an obligation.
* Backup, restore and company migration: the new table is ordinary company data (classification at implementation).

## 9. Does implementation fit without a migration? NO

Evidence: F1 (no table or column), F2 (0063 is the latest), and `Inventory/MinStock.cs:30,46` (available is `null` because nothing stores reservations). A reservation record needs durable, concurrency-safe storage with a guard trigger and a runtime grant (`CompanyRuntimePrivileges.cs:96` shows grants are per table), so one additive company migration is required: a new table, an index on (item, warehouse) filtered to active rows, guard triggers, grants. It adds no column to an existing table and drops or alters nothing, so no migration-guard exception is expected (NOT VERIFIED against `docs/MIGRATION-GUARD.md`; to be checked when written). The posting guard of section 6 item 3 is application code in the costing path (comprehensive checks apply: accounting/posting, inventory costing). A database-level backstop (a deferred constraint trigger on the cost entry table comparing onhand and reservations) would add a trigger on a hot table; it is NOT proposed by default (plan section 12 names that risk for S2b) and is Q-R8.

## 10. Mandatory tests (when implemented; PostgreSQL on the isolated 5433 cluster only, counts pinned and never lowered)

* CT24 stays exactly as written and passing through S6 (plan section 10); a new reservation test set lives outside the tracking-type scope of CT24, and CT24's name filter is not widened or removed. Whether CT24 is later re-scoped when the reservation track merges is a protected-safeguard decision for the lead and reviewer, not made here.
* T11 negative-space tests: no document type, approval, conversion or save path creates a reservation (a registry-wide scan like the S3h source scan, and a test that approving every document type leaves the reservation table empty).
* Two-session concurrency tests (real second connection, 5433): (a) N parallel reservations whose total exceeds available: exactly those that fit succeed, the sum never exceeds onhand; (b) a reservation racing an issue on the same position: either the issue is refused `stock_reserved` or the reservation is refused `insufficient_available_stock`, never both succeed; (c) a creation racing a release; (d) a creation racing a transfer-out, both lock orders (warehouse, item) opposite for two items, no deadlock; (e) the same idempotency key from two sessions yields one row. A 16-way property test of R1 after every step, as CT21 does for T1.
* Expiry: a reservation stops holding stock at its instant with no job having run (clock injected); boundary equality.
* Warehouse scope: a holder scoped to warehouse A cannot see, create or release in B; deactivation refusal; branch assignment reaches nothing.
* Available-stock read equals `onhand - active` against the stock balance report on randomized data; the low-stock alert still uses physical on-hand (Q-R6).
* Posting guard: every stock-reducing path (issue, transfer, adjustment, stocktake, reversal) refuses `stock_reserved`; tracked items unaffected by default.
* Security and audit: permission matrix, audit events, optimistic concurrency (If-Match), no audit-less write.
* UI (separate slice): AR and EN, screenshots at the three sizes, shared components; not part of this document.

## 11. Questions for the owner (OPEN; each has a fail-closed recommended default)

| # | Question | Recommended default if unanswered |
|---|---|---|
| Q-R1 | Who may create and release reservations (roles, per warehouse), and may one user release another's? | Warehouse-scoped permission pair; release by creator or by holder of the release code; nothing else. |
| Q-R2 | Is an expiry mandatory, and what are the default period and the maximum? | Mandatory; company-configurable default 24 hours (a technical default, no accounting effect), maximum 30 days; no reservation without expiry. |
| Q-R3 | May tracked (lot, serial, expiry) items be reserved, and at item or lot or serial level? | Refused for tracked items until a separate lot/serial allocation design (needs AR-04-style care: lot picked need not equal cost layer). |
| Q-R4 | Is a reservation consumed by a fulfilling document, and by which document types? | No automatic consumption; manual release then issue. Any linkage is a new workflow the owner must specify (D-257). |
| Q-R5 | Cross-warehouse allocation or reallocation on transfer? | None; one warehouse per reservation, not moved by transfers. |
| Q-R6 | Does the low-stock alert (approved on physical on-hand, D-300 (b)) keep using physical on-hand, with available shown beside it? | Yes: alert unchanged, available displayed. |
| Q-R7 | May any stock-reducing posting override a reservation (for example a privileged audited override), or must every posting refuse? | Never override; refuse `stock_reserved`. |
| Q-R8 | Database backstop (deferred trigger on cost entries) in addition to the application guard? | No; application guard under the position lock, proven by the two-session tests (revisit if review finds a bypass). |
| Q-R9 | Phase boundary (plan OQ-4): split roadmap 3.8C from a new reservations phase? | Split (recommendation of the plan); roadmap change is the lead's or owner's act. |

## 12. Dependencies and risks

Dependencies: none for lot/serial/expiry work (D-257: must not block it); the S4d and 3.13 tracks are untouched; the implementation needs the allocated company migration number and an owner answer to Q-R1 to Q-R3 at least (defaults above let work start fail-closed). Risks: (1) the posting guard touches the costing hot path, so every posting caller must be enumerated (the plan's S2.0 enumeration pattern) and none may bypass it; (2) forgetting a stock-reducing path would let reservations be oversubscribed by a posting: the per-path tests of section 10 are the control; (3) clock dependence of expiry: injected clock in tests, database time in production; (4) scope creep into allocation priority, backorders and document-driven reservation, all refused by D-257 until separately specified and reviewed.

## 13. Status

Docs-only proposal. Independent review: pending. `node tools/verify/check-docs.js` run result is stated in the PR. No owner decision is claimed.
