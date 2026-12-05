# F-220 Minimum-stock thresholds cannot be set anywhere in the application (low-stock widget can never show a result)

- **Finding ID:** F-220
- **Severity:** Medium
- **Classification:** Confirmed defect (approved feature delivered half: read side only)
- **Area:** 4 - features implemented technically but not reachable/usable by end users
- **Source commit:** 3dfb0f15bc244dc202b387bff3e3d8ab585c56a0

## Affected components
- `src/backend/Hasm.Api/Company/MinStockEndpoints.cs:34-37` (GET low-stock, GET thresholds, PUT thresholds/{itemId}/{warehouseId}, DELETE thresholds/...)
- `src/frontend/packages/api-client/src/index.ts:1311` (only `listLowStock` exists; no list/set/clear threshold function)
- `src/frontend/apps/web/src/widgets/LowStockWidget.tsx`, `src/frontend/apps/web/src/widgets/registry.tsx:17`
- `src/backend/Hasm.Infrastructure/Inventory/MinStock.cs:210-229` (set/clear requires `company.items.update`)

## Evidence
Backend registers four routes:
```
g.MapGet("/low-stock", LowStock);
g.MapGet("/thresholds", List);
g.MapPut("/thresholds/{itemId:guid}/{warehouseId:guid}", Put)...
g.MapDelete("/thresholds/{itemId:guid}/{warehouseId:guid}", Delete)...
```
The api-client has exactly one min-stock function (`index.ts:1311`: `.../min-stock/low-stock`). `grep -rn "min-stock\|minStock\|MinStock" src/frontend/apps/web/src --include=*.tsx` (non-test) finds only `widgets/LowStockWidget.tsx` and `widgets/registry.tsx`. No item editor tab, stock-balance column or screen sets a threshold (the item editor tabs are General/Units/Tracking/Barcodes, `InventoryItems.tsx:400`). D-300 states "UNSET = NO ROW ... an unset threshold disables the alert", so with no way to create a row the widget (`registry.tsx:17`, gated on `company.stockbalance.view`) always renders empty for every UI-only user.

## Impact
Owner decision P3 / D-296 (minimum stock level per item and warehouse) is not usable end-to-end: the alert is permanently off unless someone calls `PUT /api/v1/company/min-stock/thresholds/...` by hand. No document (ROADMAP W2-S6, D-307, INTEGRATION-STATUS OWNER-2026-11-30-P3) records a threshold-maintenance screen as deferred or planned.

## Recommended action
Add a threshold editor in the shared frontend (e.g. a "Minimum stock" tab in the item editor, or a column/inline action in Stock balances), with api-client functions for list/set/clear using `If-Match` revisions; Arabic RTL / English LTR, same on Web and Tauri. Until then, record it in ROADMAP/INTEGRATION-STATUS as an open slice.

## Owner approval required
No for the screen (feature already approved by D-296); routine UI slice under D-048.

## Confidence
High (grep of all frontend sources plus route table).

## Proposed verification tests
- api-client contract test for list/set/clear thresholds (If-Match, 412 conflict).
- Component test: setting a threshold below on-hand makes the item appear in the Low-stock widget (AR RTL and EN LTR).
- Playwright smoke: set threshold, post an issue, widget shows the item.

## Duplicate check
Grepped docs/OWNER-DECISION-PACKAGE-2026-12-05.md, INTEGRATION-STATUS.md, DECISIONS.md, ROADMAP.md, RESTART-HANDOFF.md for `min-stock|minstock|low-stock|threshold`: only the backend slice (D-300) and widget (D-307) are recorded; no threshold UI is recorded as deferred. No other file in docs/QA/findings/2026-12-05/ covers it.
