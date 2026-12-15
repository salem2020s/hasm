# MIGRATION-REQUEST-2 (LW-M19 M-C, reservations) — Cloud/owner; Local writes no schema and does not touch costing

Implements (inert, gate default OFF, in-memory port): `Inventory/Reservations/StockReservationModel.cs` per PHASE-3.8C-RESERVATIONS-CONTRACT.

Needed from Cloud (not done by Local):
1. Additive company migration: reservation table per contract 4.1 (numeric(28,10) quantity, status, expires_at timestamptz, revision guard trigger, TRUNCATE refused, partial index on active (item, warehouse)), runtime grants, permissions `company.reservations.view/create/release` (warehouse-scoped).
2. Production `IReservationStore` adapter: creation takes the cost-position `FOR UPDATE` lock, then reads on-hand and the active sum using `transaction_timestamp()` (contract 4.3/6.1).
3. Posting guard `stock_reserved` in `InventoryCostingService.AppendEntryAsync` plus the mandatory full-enumeration test (contract section 10) — protected costing area; comprehensive checks apply.
4. Warehouse deactivation refusal with active reservations (contract 4.6).
5. Owner answers still open: Q-R1..Q-R9 (notably Q-R2 numbers, Q-R7 interaction with negative-stock exception and reversals). Local used the contract's fail-closed defaults only.
No PG test class added (no schema). D-257 stays: nothing reserves implicitly.
