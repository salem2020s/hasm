# Security notices (`/api/v1/me/security-notices`)

Status: WIRED, READ ONLY. In-app security notices of the authenticated user (Phase 4.1 S5a read side, D-102/D-575; contract `docs/api-contracts/security-notices.md`, not re-read for this file). The user is ALWAYS the session's user. The audience (own notices, plus the administrator audience only for a verified, active, non-emergency identity administrator) is decided by `SecurityNoticeService` from a user row whose integrity tag verifies. Marking a notice read needs a runtime database grant that is not authorized yet (D-597, V-40), so NO mark-read route exists (`src/backend/Hasm.Api/Preferences/SecurityNoticeEndpoints.cs:9-13`). Responses are no-store (global). Shared behaviour: [CONVENTIONS](../CONVENTIONS.md). No permission code.

## Routes
| METHOD | Path | Permission and scope | Success | Errors | Notes |
|---|---|---|---|---|---|
| GET | /api/v1/me/security-notices | authenticated session (own audience) | 200 `{items[]}` | 400 validation_failed (`invalid_value` for an unknown query key or malformed value, `out_of_range` for `take`), 401 unauthenticated, 403 forbidden, 409 service code | query `unread` (bool) and `take` (1 to the service maximum, default page size from the service; the service default is 50 and its maximum 200, `SecurityNoticeService.cs:73-74`; the service itself clamps a page size into 1..200 without an error (`:84`), while the endpoint reports a bad `take` as `out_of_range` before calling it); item fields id, createdAtUtc, code, textAr, textEn, forAdministrators, aboutYou, isRead, auditEventId (`:33-51`) |
| GET | /api/v1/me/security-notices/unread-count | authenticated session | 200 `{count,capped}` | 401, 403, 409 | `capped` is true when the count reaches the maximum page size (`:53-58`) |

## Request fields
There is no request body in this group (read only; no mark-read route). Inputs are the query keys `unread` and `take` only, as in the routes table; the unread count covers at most 200 notices (`:56`, `:134`).

## Sources
- `src/backend/Hasm.Api/Preferences/SecurityNoticeEndpoints.cs:9-59`
