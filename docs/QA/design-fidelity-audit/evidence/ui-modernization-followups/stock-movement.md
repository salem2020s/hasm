# Stock movement subtotals design

D1 design for the existing Inventory → Stock balances → Movement report. The query stays explicit. The design uses the existing report response and does not change calculation, filtering, permissions or export.

## Report layout

Keep the current date range, warehouse, item, group, search, zero filter and Run controls above the result. Add a shared Tabs row directly above the result table. Keep the existing detail table as the default view. Group and warehouse subtotals each get a result tab. The item tab shares the Detail pager and explicitly scopes membership to items on that page.

| Report tab | Arabic label | Rows displayed |
|---|---|---|
| Detail | التفاصيل | Current server page from `rows`. Keep the existing ledger action on each item–warehouse row. |
| By group | حسب المجموعة | `groups` for the whole filtered report. |
| By warehouse | حسب المستودع | `warehouses` for the whole filtered report. |
| Items on this page | مواد هذه الصفحة | One row per item represented in the current page. Each subtotal includes **all matching warehouses**, including its rows on other pages. The same item can appear on consecutive pages. |

Label the Items table with “Items on this detail page. Each subtotal covers all matching warehouses.” / “المواد الظاهرة في صفحة التفاصيل الحالية. يشمل كل مجموع فرعي جميع المستودعات المطابقة.” Detail and Items share the same server offset and the visible detail-page range. Switching tabs does not refetch or reset filters. On a new successful Run, reset the detail offset and replace the entire result together. Group and Warehouse do not use the detail pager. If those tables need pagination, paginate their complete in-memory response with the shared control.

Reuse the detail table’s two header rows, with Opening, Incoming, Outgoing and Closing each spanning Quantity and Value. Use the existing stock quantity and cost formatters, and server values in every cell. Each subtotal table has a row heading containing the bilingual name and isolated code. The amount columns stay numeric and directional. At 960×600, use the named table viewport with a keyboard scroll stop and keep tabs, filters and pagination reachable without horizontal page scroll. Scope labels wrap naturally in RTL and LTR. Keep the report-wide grand total accessible from Detail and leave the existing export controls labelled as movement report export.

## Contract and acceptance

| Contract check | UI behavior and verification |
|---|---|
| `warehouses` and `groups` cover the entire filtered snapshot. `items` membership is derived from distinct item IDs in `rows`, then calculated across matching warehouses in the same snapshot. | With one item split across two detail pages, show the same complete item subtotal on both pages. Changing the detail page can change the set of items. Warehouse and group figures stay identical for the same query. Never sum returned pages. |
| `totalsUnitCode`, `groups[].unitCode` and `warehouses[].unitCode` can be null. `items[].unitCode` names the item’s base unit. | A known unit displays formatted quantities including zero. For mixed units, render a dash in Quantity and retain all Value cells. Reuse the translated mixed-unit hint. For legacy undefined metadata, keep the separate “unit unavailable” hint, and for absent optional arrays show “Subtotals unavailable” instead of a zero-row claim. An explicitly empty array has a normal empty state. |
| Date and warehouse scope is established by the server, before aggregation. | Change the warehouse, item, date, and zero filters in fixtures and assert values match the replacement response. Previous results and permissions must not bleed across company changes. An item-only or warehouse-only subtotal row cannot open the item–warehouse ledger directly. |
| Export currently builds the established detail report, grand total and group subtotals. | Switching to Warehouse or Items does not change the export. A dedicated subtotal export would need a separate contract and review. |

[HTTP projection](../../../../../src/backend/Hasm.Api/Company/StockBalanceEndpoints.cs), [query and item-page membership](../../../../../src/backend/Hasm.Infrastructure/Inventory/StockBalance.cs), [current export](../../../../../src/backend/Hasm.Infrastructure/Inventory/StockMovementDocument.cs), [current report UI](../../../../../src/frontend/apps/web/src/pages/StockBalances.tsx).
