# M-G DONE: tracking exports and expiry register

## Statuses
- IMPLEMENTED: yes (counts below). WIRED: not wired. OPERATIONAL: no (not claimed by Local).

## Delivered
- `Inventory/TrackingReports/`: `TrackingReportReader` (one-snapshot report read over a warehouse set, same query and state derivation as `TrackingBalanceService`), `TrackingReportManagementService` (view gate; export scope = requested or all warehouses intersected with `company.stockbalance.export` holdings; partial scope; paged complete trace), `TrackingReportDocuments` (+ `TrackingReportDefinitions`, separate list).
- `Hasm.Api/Company/TrackingReportEndpoints.cs`: `AddHasmTrackingReports()`, `MapTrackingReportEndpoints()` with `balances`, `expiry-register`, `trace`.
- Contract `docs/api-contracts/tracking-reports.md`.

## D-048 decisions
- JSON reads use the existing company-scope view gate (same as the existing routes); only exports apply the warehouse intersection. The register default (no `state`) = `expired` + `expiring_soon`, rows with an effective expiry only, soonest first (existing vocabulary only).
- The query is replicated in the reader (the existing service has one warehouse and a 200 cap, so a complete multi-warehouse snapshot needs its own read); a PG test pins equality with the existing service for six filter sets. Hard cap 50 000 rows (`export_too_large`).
- The tracking gate has no read-side refusal in the merged services: OFF = empty (no code invented).

## Tests (executed, seen)
- Unit `TrackingReportUnitTests` 2/2 passed.
- PostgreSQL `TrackingReportEndpointTests` 5/5 and `TrackingReportIsolationTests` 1/1: executed == expected == passed, 0 failed, 0 skipped (`--expect` given). Covered: equality with the existing read (six filter sets), register states and ordering, warehouse intersection with partial scope header and notice, empty intersection 403, requested non-exportable warehouse 403, csv/xlsx/pdf, 230-row export complete/ordered/deterministic, JSON 200 cap paging, trace equality, trace export restriction, 404 codes, field-named 400s, tracking OFF empty, isolation, hostile input, 405, reads write nothing.

## ACTIVATION BOUNDARY
Permissions now: `company.stocktracking.view` + `company.stockbalance.export` (temporary fail-closed boundary). Proposed: `company.stocktracking.export` (privileged, warehouse scope). Routes remain functions only until Cloud/owner decide. Expiry correction, reassignment and posting are untouched.

## NOT VERIFIED
A trace spanning several warehouses with a mixed scope (the test data keeps each lot in one warehouse); very large (> 50 000 rows) behaviour.
