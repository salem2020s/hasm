# F-180: Unpaged full-collection endpoints are used by the UI to look up one record (price entries, tax assignments, customer-group assignments)

- **Finding ID:** F-180
- **Severity:** Medium
- **Classification:** Confirmed defect (scalability: unbounded response and unbounded rendering; no data-correctness effect)
- **Area:** 5 Performance / scalability
- **Source commit:** 3dfb0f15bc244dc202b387bff3e3d8ab585c56a0

## Affected components
- `src/backend/Hasm.Infrastructure/Pricing/PricingConfigService.cs:246-262` (`LoadEntries` / `ListEntriesAsync`), endpoint `src/backend/Hasm.Api/Company/PricingEndpoints.cs:92-93`
- `src/backend/Hasm.Infrastructure/Pricing/PricingConfigService.Groups.cs:127-142` (`LoadAssignments` / `ListAssignmentsAsync`), endpoint `PricingEndpoints.cs:106-107`
- `src/backend/Hasm.Infrastructure/Taxes/TaxConfigService.cs:305-318` (`ListItemClassesAsync`, `ListPartyClassesAsync`, `ListAssignments`), endpoints `src/backend/Hasm.Api/Company/TaxEndpoints.cs:89,91`
- Frontend consumers: `src/frontend/apps/web/src/pages/TaxClassPicker.tsx:26-28`, `src/frontend/apps/web/src/pages/Pricing.tsx:60` and `:432`, table `Pricing.tsx:505-523`

## Evidence
Backend, no LIMIT, no paging parameters, one row per item / party / price entry:
```
// TaxConfigService.cs:313
new NpgsqlCommand($"SELECT {subjectCol}, {classCol} FROM {table} ORDER BY {subjectCol}", conn);
// PricingConfigService.cs:250
$"SELECT {EntryCols} FROM {PE.Table}{where} ORDER BY {PE.PriceListId}, {PE.UnitId}, {PE.MinQuantity}, {PE.Id}..."   // where = list id only
// PricingConfigService.Groups.cs:130  (every customer party)
$"{AssignmentSelect}... ORDER BY r.{PRT.PartyId}"
```
Frontend: the per-record tax-class picker downloads the assignment of EVERY item (or party) in the company just to find one subject:
```
// TaxClassPicker.tsx:26-28
const [cl, asg] = await Promise.all([auth.api.listTaxClasses(), kind === "item" ? auth.api.listItemTaxClasses() : auth.api.listPartyTaxClasses()]);
setCurrent(asg.assignments.find((a) => a.subjectId === subjectId)?.classId ?? "")
```
Pricing page loads all customer-group assignments on every load (`Pricing.tsx:60`) and renders every price entry of a list in a plain `<table>` with per-row edit inputs (`Pricing.tsx:505-523`, `entries.map(...)`), no pagination, no virtualization (no virtualization exists anywhere in `src/frontend`).
Other list endpoints in the same codebase were already moved to bounded server paging (`ListParameters`, default 50, max 500; groups at `PricingEndpoints.cs:96-103`), so these remain the inconsistent unpaged ones. A price list holds one row per item x unit x quantity tier, and tax/customer-group assignments scale with the item and customer master data.

## Impact
With tens of thousands of items or customers, opening one item's or party's tax picker transfers and parses the whole assignment table (O(items) per open), the Pricing screen loads all customer assignments up front, and selecting a large price list renders thousands of DOM rows with inline editors. Slow screens, large JSON payloads, and memory pressure on the Windows desktop client. This also contradicts the owner-approved universal-pagination direction (D-362, server maximum 500).

## Recommended action
Add bounded `search/offset/limit` (+ `total`) to price entries; add by-subject lookup (`GET .../item-classes/{itemId}`) or by-ids filter for tax assignments and customer-group assignments (the by-ids pattern already exists for units/items/customers); switch the price-entry table to the shared `DataTable` + `Pagination`.

## Owner approval required
No for the endpoint and UI work (routine, reversible, no migration); covered by the approved pagination decision (page sizes 25/50/100/200, server max 500).

## Confidence
High (code read end to end; no benchmark run).

## Proposed verification tests
- API test: seed 2,000 price entries / 5,000 assignments, assert default page size and `total`; assert out-of-range limit is refused.
- Component test: TaxClassPicker issues a single-subject request (mock asserts no full-list call).
- Playwright smoke: Pricing with a large list renders at most one page of rows.

## Duplicate check
Searched OWNER-DECISION-PACKAGE-2026-12-05, INTEGRATION-STATUS, DECISIONS, ROADMAP, RESTART-HANDOFF for unbounded / not paged / full list / pagination: only the already-delivered bounded pickers (#84-#106) and R4 display decisions; these specific endpoints are not listed as known limitations. No other finding in the findings directory covers them.
