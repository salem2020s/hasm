# Notification and approval inbox (`/api/v1/company/inbox`, `/api/v1/company/documents/.../activity`, `/api/v1/me/inbox/companies`)

Status: WIRED, READ-ONLY. The inbox adds NO decision route (FR-NC-3); decisions use each source's own endpoint with its own `If-Match`, MFA and refusal codes. The company is the session's selected company (never a parameter) and the user is the session's user. Responses are no-store by the global middleware. Source: `src/backend/Hasm.Api/Inbox/InboxEndpoints.cs:42-62`; contract `docs/api-contracts/notification-center.md` (not re-read for this file). Shared behaviour: [CONVENTIONS](../CONVENTIONS.md).

Permissions: there is NO single inbox permission. Each approval source and alert source decides what the caller may see inside its own management service (`InboxService` has no permission code of its own: no `Codes.` reference in `InboxService.cs`). The permission column below therefore says "per source".

Sources registered (`:20-32`): journal, commercial documents, stock documents, stocktakes, cash vouchers, cash transfers, fiscal reopen, imports, flow-mode policy, commercial-accounting, attachment-retention policy (approvals); low-stock and cheque-due (alerts).

## Routes
| METHOD | Path | Permission and scope | Success | Errors | Notes |
|---|---|---|---|---|---|
| GET | /api/v1/company/inbox | per source (company) | 200 `{items[],total,offset,limit,unavailable,truncated}` | 400 invalid_request naming the field, 429 too_many_attempts | items waiting for the caller's decision; query `source,offset,limit` only (other keys are refused); default limit 50, max 200 (`:92-98`, `:72-83`) |
| GET | /api/v1/company/inbox/summary | per source | 200 counts + strong ETag, or 304 | 400 for any query key, 429 too_many_attempts | `If-None-Match` with the current tag answers 304 without a body; fields companyId, approvals, myRequests, alerts, unread, alertsDigest, seenAtUtc, muted, unavailable, truncated (`:127-154`) |
| GET | /api/v1/company/inbox/my-requests | per source | 200 page as above | 400, 429 | the caller's own submitted requests (`:100-106`) |
| GET | /api/v1/company/inbox/alerts | per source (alert sources) | 200 `{items[],total,offset,limit,digest,unavailable,truncated}` | 400, 429 | `source` must be `low_stock` or `cheque` style source keys (exact key strings NOT RE-VERIFIED) (`:108-123`) |
| GET | /api/v1/company/documents/{docType}/{id}/activity | the VIEW permission of the document type's own service (journal, commercial document, stock document, stocktake, cash voucher, cash transfer) | 200 activity | 403, 404 not_found | an unknown `docType` answers 404 not_found (`DocumentActivityService.cs:99-100`); body docType, id, status, number, revision, link, attachmentsSupported, plan[], decisions[], events[] (`:156-167`) |
| GET | /api/v1/me/inbox/companies | session only (the caller's own active memberships) | 200 `{companies[]}` | 400 for any query key, 401 unauthenticated, 429 | counts per company (at most 50); a company needing MFA the session has not proven is `status: mfa_required` without counts; a company that fails or exceeds the 15 s overall bound is `status: unavailable` (`:169-202`) |

## Request fields
There is no request body in this group (read only). Inputs are query keys only: `source`, `offset`, `limit` on the list routes (any other key is `400 invalid_request` naming the field; `source` must be one of the registered approval source keys exposed by `InboxService.ApprovalSourceKeys`, `InboxService.cs:42`; an unknown one is refused), and none on summary and companies. The key strings of the alert sources (low stock, cheque due) were NOT re-verified here.

## Notes
- The seen watermark and the mute settings are written through `/api/v1/me/preferences` keys `notificationsSeen` and `notificationsMute` (see [preferences](preferences.md) when present), not through this group.
- Per-source permission codes are documented with each source's own reference file; they are not repeated here.
- `429 too_many_attempts` is returned when the same user already has the maximum number of concurrent inbox computations (`:204-212`).

## Sources
- `src/backend/Hasm.Api/Inbox/InboxEndpoints.cs:15-213`
- `src/backend/Hasm.Infrastructure/Inbox/DocumentActivityService.cs:60-102`
