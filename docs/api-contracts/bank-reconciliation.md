# Bank reconciliation API (phase 3.20, LW-M12 M-B, no close)

Base `/api/v1/company/bank-reconciliation`. Company and actor come only from the server session; no body or query field can name them. Every response is `Cache-Control: no-store`. Unknown query or body properties: `400 invalid_request` with `fields[{field,code}]`. JSON bodies max 64 KiB. Status: WIRED by the Cloud intake (nobody holds the permissions until a role is granted); `501 reconciliation_not_enabled` while the permissions `company.reconciliation.import|match|review|acknowledge` are not registered. Close, decide-line, MT940/CAMT and correction/reopen do NOT exist (owner/lead-reserved). Current state of the V-36 conditions in code: 1, 3, 4, 5 are enforced by `ReconciliationSessionManager` (see V-57); condition 2 is enforced up to the `IStatementSourceStore` port, whose production implementation is not registered (import stays `501 statement_source_store_not_configured`).

| Method and path | Permission | Notes |
|---|---|---|
| POST `/accounts/{bankAccountId}/sessions` | match | no body; 201 session, `ETag` = revision; one open session per account: `409 session_already_open` with body `{error, existingSessionId}` (C2 R-1; the id of the open session of THIS account, read after the permission check; `null` only if it was closed in between) |
| GET `/sessions/{id}` | view | session with `state` open/reviewed/closed, `ETag` |
| POST `/accounts/{id}/statements` | import | body = raw canonical CSV bytes, `Content-Type` text/csv, text/plain, application/csv or application/octet-stream (else 415); max 10 MiB (413); `501 statement_source_store_not_configured` until a source store is registered; 201 created / 200 all duplicates; same bytes again for the same account: `409 statement_file_already_imported` with body `{error, importId, importedAtUtc}` (C2 R-4; the ORIGINAL import of that account and file hash, never another account's; no line or file content; `null` only if it cannot be found) |
| GET `/accounts/{id}/statement-lines/unmatched?limit&offset` | view | limit 1..1000 (default 200) |
| GET `/accounts/{id}/suggestions?dateWindowDays&maxGroupSize&allowPartial` | view | defaults 3, 2, false; ranges 0..31, 1..6 |
| GET `/accounts/{id}/difference` | view | exact decimals per currency |
| POST `/sessions/{id}/matches` `{statementLineId, journalLineId, amount}` | match | 201 match |
| POST `/matches/{id}/void` | match | no body |
| POST `/sessions/{id}/review` | review | `If-Match: "<revision>"` required (428/412); reviewer must differ from opener (409 `reviewer_not_independent`); response `{session,newFlags,openFlags}` |
| GET `/flags?bankAccountId&onlyOpen` | view | default onlyOpen=true |
| POST `/flags/{id}/acknowledge` `{note}` | acknowledge | note 1..500 chars |

Errors: manager codes one to one (`principal_required`/`permission_denied` surface as 403 `forbidden`; `session_not_found`/`match_not_found` 404; `session_reviewed`, `session_closed`, `reviewer_not_independent` 409; revision mismatch 412 `revision_conflict`; other engine codes in `error`).

## PROPOSED-INERT: close and reopen (D-648, `docs/strategy/RECONCILIATION-CLOSE-REOPEN-DESIGN.md`)

NOT implemented as routes, not wired, gate OFF (`501 reopen_not_enabled`), permission codes not in the catalogue; needs a migration request (design section 10). Shape for review only; same session-derived company and actor rules as above.

| Method and path | Permission | Notes |
|---|---|---|
| POST `/sessions/{id}/close` | close | `If-Match` revision; reviewer cannot close (existing rule); stores the evidence seal; 200 session |
| POST `/sessions/{id}/reopen-requests` `{reason}` | reopen | reason 20..500 chars; 201 request bound to the seal; `session_not_closed`, `period_final_closed`, `reopen_already_requested`, `evidence_seal_mismatch` |
| POST `/reopen-requests/{id}/decision` `{approve, note}` | approve | approver must differ from requester (409 `approver_not_independent`); note 1..500 |
| POST `/reopen-requests/{id}/execute` | reopen | creates a SUCCESSOR open session; the closed session is never changed; never reopens a fiscal period |
| POST `/reopen-requests/{id}/cancel` `{note}` | reopen | cancels a Pending or Approved request; 409 `request_not_cancellable`|
| GET `/sessions/{id}/reopen-requests` | view | history, immutable |

Errors: `request_not_found` 404; `request_not_pending`, `request_not_approved`, `request_expired` 409; `reason_invalid`, `note_invalid` 400.
