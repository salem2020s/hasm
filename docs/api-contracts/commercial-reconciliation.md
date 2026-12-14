# Commercial reconciliation report (Phase 3.13 S4-R1, LW-M13 M-A)

Status: endpoint authored by LW-M13, NOT wired in `Program.cs` until Cloud calls `AddHasmCommercialReconciliation()` and `MapCommercialReconciliationEndpoints()`. READ-ONLY. It is NOT a posting (D-214): no journal, stock, document or audit row is written.

## Route
`GET /api/v1/company/commercial-reconciliation?asOf=YYYY-MM-DD`

- The company comes only from the server-side session. Authentication: session cookie (401 `unauthenticated`; 409 `company_not_selected`).
- Permission: `company.reconciliation.view` at COMPANY scope (a branch grant is never enough: the report spans every branch). Missing = `403 forbidden`. The permission is judged before the query is validated.
- `asOf` (optional): ISO date `yyyy-MM-dd`; absent = the operative date (UTC date of the server clock). It dates ONLY the `stock_valuation` section; `physical_track` and `commercial_accounting` always read the CURRENT state.
- Any other query key, a repeated `asOf`, an empty or malformed value: `400 validation_failed` with `fields: [{ field, code: "invalid" }]` (`field` = `asOf`, or the unknown key). Nothing is silently dropped.
- Every response carries `Cache-Control: no-store`.

## Response 200
```
{ "asOf": "2026-06-30", "complete": true, "clean": true,
  "sections": [ { "name": "stock_valuation", "implemented": true, "unavailableReason": null, "isEmpty": true,
                  "findings": [ { "check": "inventory_valuation_differences", "count": 0, "sample": [] } ] }, ... ] }
```
Field names are the domain names of `CommercialReconciliationReport`, `ReconciliationSection` and `ReconciliationFinding` (not renamed). `sample` is a list of ids of the same company.

- `complete`: every section of the approved definition (`stock_valuation`, `physical_track`, `commercial_accounting`) is implemented. A section that is not implemented is shown with `implemented: false` and an `unavailableReason`.
- `clean`: `complete` AND every finding count is zero. A report that is not complete is NEVER clean (fail closed).
- `stock_valuation` has one finding whose `count` is a yes/no flag (1 = the period-close probe reports a blocker as of `asOf`), not a number of differences.
- The report runs in one repeatable-read, read-only transaction (consistent snapshot; PostgreSQL refuses any write in it) and is deterministic: two calls on unchanged data return the same body.

## Errors
| Status | error | When |
|---|---|---|
| 401 | `unauthenticated` | no or invalid session |
| 403 | `forbidden` | no company-wide `company.reconciliation.view` |
| 400 | `validation_failed` | bad `asOf`, repeated `asOf`, unknown query key |
| 409 | `company_not_selected` | no company selected in the session |

## Not in scope
No write, no acknowledge/resolve action, no export. Wiring is Cloud's (see `docs/evidence/lw-m13/WIRING-REQUEST.md`).
