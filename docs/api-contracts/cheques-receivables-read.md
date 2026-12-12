# API contract: cheque register read and receivables read (Phase 3.19 and 3.17 read slices)

Status: implemented on `feature/3.17-3.19-read-local` (migration-free, catalog-only permissions, no frontend). Audience: the Codex UI track and the Notification Center S7 alert adapters (`docs/PHASE-NOTIFICATION-CENTER.md` section 12). Nothing here writes, posts or audits.

## General rules

- All routes are `GET`, authenticated (cookie for Web, bearer for Tauri), `Cache-Control: no-store`. The company is the session's selected company and the user is the session user, never parameters. An unknown query parameter is `400 invalid_request` with `fields[0].field` naming it; a malformed value is `400 invalid_request` with that field and code `invalid`; an out-of-range value that the service validates (paging, days, buckets) is `400 validation_failed` with the field and code (`out_of_range`, `ageing_buckets_invalid`; `dueTo` before `dueFrom` is `out_of_range` on `dueTo`).
- Standard error shape `{ "error": "<code>" }`: `forbidden` (403), `cheque_not_found` (404, also for a cheque of a branch the caller does not hold: the existence of other branches is never revealed), `invariant_violation` (409, an approved document broke an open-item rule; the read fails closed and never corrects it), `unauthenticated` (401), `company_not_selected` (409).
- Permissions are BRANCH-scoped and re-read on every call. Lists, totals (`total`), due-soon and ageing count ONLY the branches the caller holds; a hidden branch is never counted, aged or named. Both permissions are ordinary (not privileged) and are in NO preset role: the Company Administrator is not widened, so nobody holds them until a reviewed preset migration or grant path exists (same state as the cash voucher codes, D-254).
- Amounts are exact decimal strings (invariant culture, up to 6 decimals, never a float). Dates are `yyyy-MM-dd`, times ISO-8601 UTC. Ids are GUID strings. Pagination: `offset` (default 0, max 100000), `limit` (default 50, max 200); `total` is the exact number of matching visible rows, also for a page past the end.

## Permissions (catalog only, no SQL)

| code | resource scope | meaning |
|---|---|---|
| `company.cheques.view` | branch | list, due-soon and detail of the cheque register |
| `company.receivables.view` | branch | open items and ageing |

TEAM decision under D-048 (classification pin): both are ORDINARY, like the view of cash vouchers and commercial documents; no write action exists on either resource. A reviewer who prefers "when in doubt, privileged" changes one line in `PrivilegedAccess.cs` and the pinned test.

## Cheques

### `GET /api/v1/company/cheques`
Query (all optional): `state` (`portfolio|deposited|under_collection|collected|returned|cancelled|endorsed`), `direction` (`incoming|outgoing`), `branchId`, `partyId`, `dueFrom`, `dueTo` (inclusive), `openOnly` (`true` = portfolio, deposited, under collection), `offset`, `limit`. Order: due date, cheque number, id.

```json
{ "items": [ { "id": "…", "direction": "incoming", "state": "portfolio", "branchId": "…", "bankName": "National Bank", "chequeNumber": "RD-0001",
  "partyId": "…|null", "currency": "JOD", "amount": "150.5", "issueDate": "2026-01-01", "dueDate": "2026-07-01", "revision": 1,
  "createdAtUtc": "…", "updatedAtUtc": "…" } ], "total": 3, "offset": 0, "limit": 50 }
```

### `GET /api/v1/company/cheques/due-soon`
Query: `asOf` (default today UTC), `days` (default 7, 0 to 366), `branchId`, `direction`, `offset`, `limit`. Returns OPEN cheques (portfolio, deposited, under collection) with `dueDate <= asOf + days`, overdue ones included, earliest first. Terminal states (collected, returned, cancelled) never appear. This is the source for the NC cheque alert adapter: the adapter must call the same service (`ChequeReadService.DueSoonAsync`) so the permission and branch scope are identical.

```json
{ "asOf": "2026-09-10", "days": 7, "horizon": "2026-09-17",
  "items": [ { "cheque": { … same body as the list … }, "daysToDue": -3, "overdue": true } ], "total": 4, "offset": 0, "limit": 50 }
```

### `GET /api/v1/company/cheques/{id}`
`{ "cheque": { … }, "transitions": [ { "id", "fromState", "toState", "actorId", "occurredAtUtc", "note" } ] }`, oldest transition first. No query parameters. 404 `cheque_not_found` for an unknown id or another branch.

## Receivables

Open items are the APPROVED commercial documents of the receivable (customer side) or payable (supplier side) document types, with the sealed gross total, the sealed due date (null when none is sealed: such an item is listed, never aged) and the allocated total of the approved allocation records. The type sets come from `IReceivableDocumentTypes`; production registers NO receivable or payable type yet (3.15 and 3.16), so every response is empty (inert) until a type registration supplies the sets. This is a deliberate fail-closed state, not a gap in the endpoint.

### `GET /api/v1/company/receivables/open-items`
Query: `kind` (required: `receivable|payable`), `partyId`, `branchId`, `offset`, `limit`. Only items with `openAmount > 0`. Order: due date (no due date last), document number, id.

```json
{ "kind": "receivable", "total": 3, "offset": 0, "limit": 50,
  "items": [ { "documentId": "…", "docType": "…", "number": "…|null", "partyId": "…", "branchId": "…", "currency": "JOD", "documentDate": "2026-06-15",
  "dueDate": "2026-07-15|null", "amount": "20", "allocated": "0", "openAmount": "20" } ] }
```

### `GET /api/v1/company/receivables/ageing`
Query: `kind` (required), `asOf` (default today UTC), `buckets` (comma list of strictly ascending positive day counts, at most 12, default `30,60,90`), `partyId`, `branchId`. Documents dated after `asOf` and items with nothing open are left out; amounts are never summed across currencies.

```json
{ "kind": "receivable", "asOf": "2026-08-20", "upperBoundsDays": [30,60,90], "bucketLabels": ["current","1-30","31-60","61-90","over_90"],
  "rows": [ { "partyId": "…", "currency": "JOD", "buckets": ["30","0","20","0","0"], "noDueDate": "0", "total": "50" } ],
  "currencyTotals": [ { "partyId": null, "currency": "JOD", "buckets": [ … ], "noDueDate": "…", "total": "…" } ] }
```
`buckets[i]` matches `bucketLabels[i]`; column 0 (`current`) is "not yet due" (due on or after `asOf`), `1-30` is 1 to 30 days past due, and so on; `noDueDate` is the open amount of items with no sealed due date (never aged). Rows are ordered by currency, then party id. Display text for the labels belongs to the client (AR and EN catalogs).

## Not covered

No write route (allocation, transition and registration have no authorized wrapper yet: Q-CHQ-4, R3 approval permissions). No party statement route (the statement needs a signed-amount convention per document type, Q-R1). No `company.receivables` or `company.cheques` preset role: a preset is a system migration and needs the owner. OPEN follow-up for the UI track: `cheque_not_found` and `ageing_buckets_invalid` are still on the "internal, no route" list of `src/frontend/apps/web/src/errorCodes.test.ts` (the Cheques/ and Receivables/ areas); now that routes exist they need AR/EN texts and removal from that list (the clients show the generic status message until then). This slice did not edit the frontend or that test. The other codes used are existing shared ones.
