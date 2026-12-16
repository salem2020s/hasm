# API contract: Notification, Approval and Document Communication Center (NC), backend slices S1-S3

Status: implemented on `feature/3.13-nc-local` (D-576, plan `docs/PHASE-NOTIFICATION-CENTER.md`). Audience: the Codex UI track (NC-S5 indicator and panel, NC-S6 deep links and activity panel). Migration-free; no new dependency.

## General rules

- All routes are `GET`, authenticated (cookie for Web, bearer for Tauri, the same default policy as every company route), and answer `Cache-Control: no-store`. NC has NO write route: decisions use the source routes listed below; the watermark and mute settings use the existing preference route.
- The company is the session's selected company (`POST /api/v1/session/company`), never a parameter; the user is the session user, never a parameter. An unknown query parameter is `400 invalid_request` with `fields[0].field` naming it.
- Error body shape is the standard one: `{ "error": "<code>" }` (plus `fields` for 400). Codes used: `unauthenticated` (401), `company_not_selected` / `company_selection_changed` (409), `invalid_request` (400), and for the activity route the source's own codes (`forbidden` 403, `<source>_not_found` 404, `not_found` 404 for an unknown `docType`). All already have AR/EN texts; NC adds no new client-visible code.
- Times are ISO-8601 UTC. Amounts are exact decimal strings (invariant culture). Ids are GUID strings.
- Items are DERIVED from the source records on every request (nothing stored). Every source is read through its own permission-scoped list; a pending item appears in the inbox only when the source's own decide-path checks (same function as the decision) accept the caller right now. A source that fails or exceeds 10 s is listed in `unavailable` and contributes nothing (never a guessed count, never a 500 for the whole inbox). A source whose bounded scan (200 candidates) stopped early is listed in `truncated` (its counts are lower bounds).

### Source keys (`source`)

| key | records | decide route(s) (If-Match = item `revision`) | deep link |
|---|---|---|---|
| `journal` | journal entries | `POST /api/v1/company/journal/{id}/decision` body `{ "approve": bool, "comment": string? }` (comment required to reject) | `/accounting/journal/{id}` |
| `commercial` | commercial documents | `POST /api/v1/company/commercial-documents/{id}/approve`, `.../reject` body `{ "reason": string }` | `/commercial/documents/{id}` |
| `stock_document` | stock receipts, issues, transfers | `POST /api/v1/company/stock-documents/{id}/approve`, `.../reject` body `{ "note": string }` | `/inventory/stock-documents/{id}` |
| `stocktake` | stocktakes | `POST /api/v1/company/stocktakes/{id}/approve`, `.../reject` body `{ "note": string }` | `/inventory/stocktakes/{id}` |
| `cash_voucher` | cash and bank vouchers (inert until the D-214 gate opens: no item is offered while it is closed) | `POST /api/v1/company/cash-vouchers/{id}/approve` | `/accounting/cash-vouchers/{id}` |
| `cash_transfer` | cash and bank transfers (same D-214 gate) | `POST /api/v1/company/cash-transfers/{id}/approve` | `/accounting/cash-transfers/{id}` |
| `import` | import batches (`kind` = adapter code) | `POST /api/v1/company/imports/{id}/approve`, `.../reject` | `/company/imports/{id}` |
| `fiscal_reopen` | exceptional fiscal reopening requests (`kind` = `period`/`year`; `requestedBy` is always null because the source list exposes no user id) | `POST /api/v1/company/fiscal-reopen-requests/{id}/approve`, `.../deny` | `/company/fiscal-years` |
| `flow_mode` | company mode-policy drafts per business flow (`kind` = flow name) | `POST /api/v1/company/flow-mode/drafts/{id}/approve`, `.../reject` | `/company/flow-mode` |
| `commercial_accounting` | commercial-accounting mapping drafts (`kind` = `mapping`) | `POST /api/v1/company/commercial-accounting/drafts/{id}/approve`, `.../reject` | `/company/commercial-accounting` |
| `retention_policy` | attachment-retention policy drafts (`kind` = `retention_policy`, `number` = version, `documentDate` = effective from; no reject route) | `POST /api/v1/company/attachment-retention/policies/{id}/approve` | `/company/attachment-retention` |
| `low_stock` | alert source (not an approval) | none | `/inventory/stock-balances` |
| `cheque_due` | alert source (not an approval): one alert per open cheque due soon or overdue | none | `/cheques` |
| `receivable_due` | alert source (not an approval): one alert per open receivable or payable item overdue or due within 7 days (ADDED 2026-12-16, backend only, INERT until a receivable or payable document type is registered; the frontend renderer is Codex territory and must handle this source before types are registered) | none | `/accounting/receivables` |

Deep links have the form `<existing screen route>/<id>`; the screens do not route the `/<id>` segment yet (S6 adds it). The UI must verify the exact decide route against the source's existing screen code; the inbox never decides. After an own decision the client re-polls the summary. A deep link re-runs authorization on open (the source screen's own GET); an inaccessible or deleted document shows the neutral "not available" message (FR-NC-11).

Not yet covered by an adapter (follow-up): negative-stock exceptions and tracking reassignments (company); party proposals are identity administration in the system registry (administrator policy, not a company source) and belong with system approvals and security notices to S4 (after Phase 4.1 S5). Legal-hold release is a privileged action, not a pending request, and is not an inbox item.

## `GET /api/v1/company/inbox`  (waiting for my decision)

Query: `source` (optional, one source key), `offset` (default 0), `limit` (default 50, max 200). Order: `atUtc` descending, then `source`, then `id`.

```json
{
  "items": [ {
    "source": "journal", "id": "…", "kind": "normal", "state": "pending",
    "number": null, "documentDate": "2026-03-10", "branchId": "…",
    "amount": "100.000", "currency": "JOD",
    "requestedBy": "…", "atUtc": "2026-12-11T08:00:00+00:00",
    "stage": 1, "note": null, "revision": 2, "link": "/accounting/journal/…"
  } ],
  "total": 1, "offset": 0, "limit": 50,
  "unavailable": [], "truncated": []
}
```

Item fields (closed set, never more): `source`, `id`, `kind` (the source's own type: journal `normal|reversal|adjusting`, commercial doc type, stock `receipt|issue|transfer`, `stocktake`, voucher `receipt|payment`, `transfer`), `state` (`pending|approved|rejected`), `number` (official number or null), `documentDate` (`yyyy-MM-dd`), `branchId`, `amount` + `currency` (only where the source list shows an amount: journal base total, commercial gross total, voucher total, transfer amount; null for stock documents and stocktakes), `requestedBy` (submitter user id; the UI resolves the display name through its existing user lookup), `atUtc` (time of the last state change: submission for pending, decision for approved/rejected), `stage` (open stage of a staged plan, else null), `note` (rejection note, my-requests only), `revision` (send as `If-Match` to the source decide route), `link`.

## Limits (all inbox routes)

At most 2 inbox computations per user run at once in a server process; a further concurrent request gets `429 too_many_attempts` (an existing code with AR/EN text): poll sequentially. `/api/v1/me/inbox/companies` answers within about 15 s; companies not evaluated by then are reported `unavailable`.

## `GET /api/v1/company/inbox/my-requests`

Same query and body as the inbox. Items the caller created or submitted (through the same permission-scoped source lists): every pending one, and those approved or rejected in the last 30 days (window: the newest 200 records of each state in the company, then filtered by author; a request that moved on after approval, e.g. an approved journal entry that was posted, leaves the list) (`state`, `atUtc` = decision time, `note` = the source's rejection note where one is stored). Cash vouchers/transfers have no reject route; they appear as `pending` or `approved`.

## `GET /api/v1/company/inbox/alerts`

Query: `source` (optional, `low_stock`, `cheque_due` or `receivable_due`), `offset`, `limit` (max 200).

```json
{ "items": [ { "source": "low_stock", "key": "<itemId N>:<warehouseId N>", "link": "/inventory/stock-balances",
               "fields": { "itemId": "…", "itemCode": "A-1", "itemNameAr": "…", "itemNameEn": "…", "warehouseId": "…", "warehouseCode": "W1",
                           "warehouseNameAr": "…", "warehouseNameEn": "…", "baseUnitCode": "PCS", "minQuantity": "10", "onHandQuantity": "4", "shortfall": "6" } } ],
  "total": 1, "offset": 0, "limit": 50, "digest": "<32 hex>", "unavailable": [], "truncated": [] }
```

Low stock = the rows of `GET /api/v1/company/min-stock/low-stock` for the caller (warehouse-scoped `company.stockbalance.view`).

Cheque due (`source: "cheque_due"`) = exactly the rows of `GET /api/v1/company/cheques/due-soon` for the caller (branch-scoped `company.cheques.view`; open cheques only, so collected, returned and cancelled ones never appear; earliest due first; one bounded page is read and a longer list is reported in `truncated`). A caller holding the permission on no branch gets no alert. `key` = cheque id (32 hex, no dashes); `link` = `/cheques`. All `fields` values are strings (or null):

```json
{ "source": "cheque_due", "key": "<chequeId N>", "link": "/cheques",
  "fields": { "chequeId": "<guid>", "status": "overdue | dueSoon", "daysToDue": "-3", "direction": "Incoming | Outgoing",
              "state": "Portfolio | Deposited | UnderCollection | Collected | Returned | Cancelled | Endorsed",
              "branchId": "<guid>", "bankName": "…", "chequeNumber": "…", "partyId": "<guid> | null", "currency": "USD", "amount": "1500.00", "dueDate": "2026-12-20 | null" } }
```

Receivable due (`source: "receivable_due"`, ADDED 2026-12-16) = the rows of `GET /api/v1/company/receivables/open-items` (both `kind=receivable` and `kind=payable`) for the caller (branch-scoped `company.receivables.view`; open items only; an item with no due date never alerts; one bounded page per kind is read and a longer list whose last row is still inside the 7 day horizon is reported in `truncated`; due date first). While no receivable or payable document type is registered (production today) the source returns nothing. `key` = document id (32 hex, no dashes); `link` = `/accounting/receivables`. All `fields` values are strings (or null):

```json
{ "source": "receivable_due", "key": "<documentId N>", "link": "/accounting/receivables",
  "fields": { "documentId": "<guid>", "kind": "receivable | payable", "status": "overdue | dueSoon", "daysToDue": "-3", "docType": "…", "number": "INV-1 | null",
              "partyId": "<guid>", "branchId": "<guid>", "currency": "JOD", "openAmount": "100.250", "dueDate": "2026-12-20" } }
```

`status` is `overdue` when `daysToDue` < 0, else `dueSoon`. Nothing is stored; derived on every request.

## `GET /api/v1/company/inbox/summary`  (poll this)

No query parameters. Strong `ETag` over the body; send `If-None-Match: <etag>` and receive `304` (empty body) while nothing changed. Poll every 60 s while the window is visible, on focus, and after an own decision.

```json
{ "companyId": "…",
  "approvals": { "total": 2, "unread": 1 }, "myRequests": { "total": 3, "unread": 1 }, "alerts": { "total": 2, "unread": 2 },
  "unread": 4, "alertsDigest": "<32 hex>", "seenAtUtc": "2026-12-11T08:00:00+00:00", "muted": ["alerts"],
  "unavailable": [], "truncated": [] }
```

Unread rules: an approval item is unread when `atUtc` > `seenAtUtc` (all, when never seen); a request is unread when it was DECIDED after `seenAtUtc` (a pending own request is never unread); alerts are unread (all of them) when the current `alertsDigest` differs from the stored one; a muted category always has `unread: 0` (its `total` and its list are unchanged).

## Preferences (existing route, two new keys)

`PUT /api/v1/me/preferences/{key}?companyId=<selected company>` with `If-Match` (`"0"` to create, else the row revision) and body `{ "value": … }`; `GET` the same URL to read (404 when never set). Both keys REQUIRE `companyId` (400 without it), are per user, never shared.

- `notificationsSeen`: `{ "seenAtUtc": "yyyy-MM-ddTHH:mm:ssZ", "alertsDigest": "<32 lowercase hex>"? }`. "Mark all seen" = write the current time (second precision, `Z`) and the summary's `alertsDigest`.
- `notificationsMute`: `{ "categories": [ "approvals" | "myRequests" | "alerts" ... ] }` (unique; empty array = nothing muted).

(The plan's names `notifications.seen` / `notifications.mute` are stored as `notificationsSeen` / `notificationsMute` because the preference table's CHECK of system migration 0043 allows letters and digits only.)

## `GET /api/v1/me/inbox/companies`  (cross-company counts)

No company needs to be selected; no query parameters. Counts only, for the caller's own active memberships (at most 50), never item data.

```json
{ "companies": [
  { "companyId": "…", "nameAr": "…", "nameEn": "…", "status": "ok",
    "approvals": { "total": 1, "unread": 1 }, "myRequests": { "total": 0, "unread": 0 }, "alerts": { "total": 0, "unread": 0 }, "unread": 1, "unavailable": [] },
  { "companyId": "…", "nameAr": "…", "nameEn": "…", "status": "mfa_required" },
  { "companyId": "…", "nameAr": "…", "nameEn": "…", "status": "unavailable" } ] }
```

`mfa_required`: that company's MFA policy requires a second factor this session has not proven (the rule of company selection); `unavailable`: the company could not be evaluated within its bound. Neither carries counts.

## `GET /api/v1/company/documents/{docType}/{id}/activity`  (document activity panel)

`docType` = `journal`, `commercial`, `stock_document`, `stocktake`, `cash_voucher` or `cash_transfer` (any other value: 404 `not_found`). Authorization, refusal codes and the no-existence-oracle behaviour are exactly the source's own `GET` of that document (a caller who may not open it gets the same answer as for an unknown id, and no data).

```json
{ "docType": "journal", "id": "…", "status": "approved", "number": null, "revision": 2, "link": "/accounting/journal/…", "attachmentsSupported": false,
  "plan": [ { "stage": 1, "required": 1, "approved": 1, "roleId": null } ],
  "decisions": [ { "approver": "…", "approved": true, "atUtc": "…", "revision": 2, "stage": 1, "comment": "fine" } ],
  "events": [ { "atUtc": "…", "kind": "submitted", "actor": "…", "revision": 2, "note": null } ] }
```

`status` and `events[].kind` are the source's own state/event names in snake_case. `plan` is filled for journal entries and commercial documents with a staged plan; `decisions` lists recorded decisions (journal and staged commercial plans: each decision; others: the single decision on the record). `attachmentsSupported` is `false` for every document type today: the attachment module registers only parties and items as subjects, so no attachment is listed (never guessed).
