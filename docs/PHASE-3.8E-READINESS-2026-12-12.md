# Phase 3.8E readiness check, 2026-12-12 (origin/main c8e69ec0)

Question: can an "official value as of a date" read model (RR-2, official book value only) be built from merged code, without 3.8D E4/E5, a migration or an open owner decision?

## Finding
The read model ALREADY EXISTS on main: `GET /api/v1/company/stock-balances?asOf=yyyy-MM-dd` (`StockBalanceService.BalancesAsync`, `StockBalanceEndpoints.cs`) returns per item and warehouse the exact quantity, value (SUM of direction x amount over the append-only costing entries with effective date <= asOf) and average unit cost, with the grand `totalValue`, warehouse-scoped RBAC applied inside the query, filters item/group/warehouse/search, paging. Back-dating is covered by `StockBalanceTests` (old-date case). `/stock-balances/reconciliation?asOf=` compares it with the GL. It needs no 3.8D artifact (reads the ledger by effective date, same basis as RR-1 per D-319) and no migration. Option C of OWNER-DECISION-PACKAGE-2026-12-04 (quantities and official book value only) is therefore already delivered by 3.8A.

A second "valuation" endpoint would duplicate this one, so it was NOT implemented (no artificial work).

## Blocker / gap table
| What | Status | Decision or phase |
|---|---|---|
| Informational columns of RR-2 (selling price, moving average, last purchase price as of a date) | Blocked: `PriceEntry` has no validity history, no default-price-list flag, no purchasing source (3.15), no moving average definition under FIFO | OR-21 / P1-14 (ODP-21 = B with C fallback; needs additive migration or per-column data), D-319 vs OD-4 |
| RR-10 cost-of-sales statement activation | Not in this slice: statement exists (3.3, OD-5/T-4 approved: "not applicable" until inventory data); activation needs posted inventory data | 3.14 posting behind D-214 gate |
| Export (Excel/PDF/CSV) of the balances/valuation | Needs a new export permission code and system-database preset change (Class B, individual authorization); who receives it is an RBAC policy not yet defined | ODP-01 Class B, protected migration |
| Several-warehouse selection, item/warehouse subtotals for balances | Possible without migration, but UI-driven; define contract with Codex first (not a new accounting rule) | no blocker; candidate small slice if the UI needs it |
| 3.8D E2a-E5 (replay, revaluation, conversion) | Open, closed by code gates | 3.8D (D-255/D-256); not needed for the official as-of value |
| Roadmap prerequisite 3.8D | Not needed for this read model (D-319 note) | roadmap data could be annotated |
