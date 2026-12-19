# Stock tracking, read side (`/api/v1/company/stock-tracking`)

Status: WIRED (`MapStockTrackingEndpoints`, `src/backend/Hasm.Api/Company/StockTrackingEndpoints.cs:39-50`). Shared behaviour: [CONVENTIONS](../CONVENTIONS.md). Tracking is a per-company gate; its activation is offline Admin only and is not an API (`:31-32`). Every call needs the company-wide, privileged `company.stocktracking.view` (settings change: `company.stocktracking.configure`), both in NO preset role according to the endpoint comment (`:30-31`). Existing contracts for the neighbouring routes mapped by the same method: `docs/api-contracts/tracking-reassignment.md`, `docs/api-contracts/expiry-correction.md`, `docs/api-contracts/tracking-reports.md`.

## Routes
| METHOD | Path | Permission and scope | Success | Errors | Notes |
|---|---|---|---|---|---|
| GET | /api/v1/company/stock-tracking/settings | `company.stocktracking.view` (company) | 200 `{expiringSoonDays,revision,isDefault,updatedAtUtc,updatedBy}` + ETag | 403 | `:73-78` |
| PUT | /api/v1/company/stock-tracking/settings | `company.stocktracking.configure` (company) | 200 settings + ETag | 400 invalid_if_match, 400 validation, 403, 412, 428 | body `{expiringSoonDays}`, 4 KiB (`:36-37`, `:80-86`) |
| GET | /api/v1/company/stock-tracking/balances | `company.stocktracking.view` | 200 `{total,expiringSoonDays,operativeDate,items[]}` | 400 validation_failed (invalid_value), 403 | query `itemId,warehouseId,asOf,skip(default 0),take(default 50),kind,state` (`:88-109`) |
| GET | /api/v1/company/stock-tracking/trace/lot | `company.stocktracking.view` | 200 `{total,subject,items[]}` | 400 validation_failed, 403, 404 | query `itemId,lotCode,skip,take` (`:120-127`) |
| GET | /api/v1/company/stock-tracking/trace/serial | `company.stocktracking.view` | 200 `{total,subject,items[]}` | 400 validation_failed, 403, 404 | query `itemId,serial,skip,take` (`:129-136`) |
| GET | /api/v1/company/stock-tracking/trace/line | `company.stocktracking.view` | 200 `{documentId,number,docType,status,lineNo,itemId,itemCode,baseQuantity,posted,reversed,total,items[]}` | 400 validation_failed, 403, 404 | query `documentId,lineNo,skip,take` (`:138-156`) |

## Notes
- Paging is `skip` and `take` (default 50) here, not `offset` and `limit`; they are parsed as digits only and a bad value is `400 validation_failed` with `invalid_value` (`:54-69`). The maximum `take` is 200 and the minimum 1 (a value outside gives `take` `out_of_range`; `TrackingBalanceRead.cs:117`, `:126`, `TrackingTraceRead.cs:42`, `:48`).

## Request fields
This group has ONE write body: PUT settings `{expiringSoonDays}` (`TrackingBalanceRead.cs:55-100`). `expiringSoonDays` must be an integer from 0 to 365 (`out_of_range`, `:56`, `:86`); the default while never changed is 30 (revision 0, `isDefault` true); `If-Match` is the settings revision; an unchanged value causes no revision bump and no audit event (`:94`). Everything else is a query parameter listed in the routes table. The query validators answer `400 validation_failed` with `invalid_value` for a malformed value.
- Nothing here posts, activates or reassigns anything (`:31`).

## Sources
- `src/backend/Hasm.Api/Company/StockTrackingEndpoints.cs:28-157`
- `src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs:337-338`
