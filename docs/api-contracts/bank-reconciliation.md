# Bank reconciliation API (phase 3.20, LW-M12 M-B, no close)

Base `/api/v1/company/bank-reconciliation`. Company and actor come only from the server session; no body or query field can name them. Every response is `Cache-Control: no-store`. Unknown query or body properties: `400 invalid_request` with `fields[{field,code}]`. JSON bodies max 64 KiB. Status: WIRED by the Cloud intake (nobody holds the permissions until a role is granted); `501 reconciliation_not_enabled` while the permissions `company.reconciliation.import|match|review|acknowledge` are not registered. Close, decide-line, MT940/CAMT and correction/reopen do NOT exist (owner/lead-reserved).

| Method and path | Permission | Notes |
|---|---|---|
| POST `/accounts/{bankAccountId}/sessions` | match | no body; 201 session, `ETag` = revision |
| GET `/sessions/{id}` | view | session with `state` open/reviewed/closed, `ETag` |
| POST `/accounts/{id}/statements` | import | body = raw canonical CSV bytes, `Content-Type` text/csv, text/plain, application/csv or application/octet-stream (else 415); max 10 MiB (413); `501 statement_source_store_not_configured` until a source store is registered; 201 created / 200 all duplicates; same bytes again: `409 statement_file_already_imported` |
| GET `/accounts/{id}/statement-lines/unmatched?limit&offset` | view | limit 1..1000 (default 200) |
| GET `/accounts/{id}/suggestions?dateWindowDays&maxGroupSize&allowPartial` | view | defaults 3, 2, false; ranges 0..31, 1..6 |
| GET `/accounts/{id}/difference` | view | exact decimals per currency |
| POST `/sessions/{id}/matches` `{statementLineId, journalLineId, amount}` | match | 201 match |
| POST `/matches/{id}/void` | match | no body |
| POST `/sessions/{id}/review` | review | `If-Match: "<revision>"` required (428/412); reviewer must differ from opener (409 `reviewer_not_independent`); response `{session,newFlags,openFlags}` |
| GET `/flags?bankAccountId&onlyOpen` | view | default onlyOpen=true |
| POST `/flags/{id}/acknowledge` `{note}` | acknowledge | note 1..500 chars |

Errors: manager codes one to one (`principal_required`/`permission_denied` surface as 403 `forbidden`; `session_not_found`/`match_not_found` 404; `session_reviewed`, `session_closed`, `reviewer_not_independent` 409; revision mismatch 412 `revision_conflict`; other engine codes in `error`).
