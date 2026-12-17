# Q-L11 STATUS

- Work item: Q-L11 (typed non-visual adapters for mapped write/operate routes)
- Implementation owner: Claude Local (CLI)
- Responsible: Q-L11 implementer agent under the Local lead
- Working branch: local/q-l11-ops-adapters
- Starting commit: d45d05eee1a8b66104d48b41e4f0be06dae04794 (origin/feature/batch-1-2-cloud)
- Functional scope: typed non-visual adapters for bank reconciliation session, print template management, recurring runs (reservations and sales documents DROPPED, see below); NEW folder src/frontend/packages/api-client/src/lw/ops/ only
- Shared-file reservations: none (routes.ts, index.ts, lw/index.ts untouched)
- Start (UTC): 2026-12-17T01:57Z
- Status: DELIVERED (typecheck and vitest executed; no real backend run)

## Duplicate check (executed `git grep` over src/frontend/packages and apps)
- Statement import: ALREADY a typed client (`index.ts` ~1155 upload + `lw/uploadTransport.ts`): not re-implemented.
- All reads of the families (R14 report, R16 session/lines/suggestions/difference/flags, R17 runs, R18/R19 print reads) already in `lw/routes.ts` + `reportTransport`: not repeated. Only `GET templates/{id}/versions/{n}` (not in routes.ts) is added.
- No existing write client for bank-rec session/match/void/review/flag, print template create/check/publish/retire/reactivate, recurring retry/preview in packages or apps (apps/web Lw26 pages only read through reportTransport).
- No Cloud file under `lw/` besides routes/report/upload/errors at the start commit.

## Dropped families (not mapped: do not invent)
- Reservations: `MapReservationEndpoints` is not called anywhere in src (ReservationEndpoints.cs:13 states it; Program.cs maps no reservation route); contract docs/api-contracts/reservations.md "none mapped today". Routes would answer 404.
- Sales documents: `MapSalesDocumentEndpoints` is called only from tests (Lw13), not from Program.cs; contract: INERT, every id 404 `sales_document_not_found`.
(Cloud request Q-L11-3.)

## Route table (backend file:line = `src/backend/Hasm.Api/Company/`)
| Adapter method | Method path | Source | Body / header | Success | Refusal and gate codes (source) |
|---|---|---|---|---|---|
| bankReconciliation.openSession | POST /bank-reconciliation/accounts/{id}/sessions | BankReconciliationEndpoints.cs:26,49-57 | no body (400 if any) | 201 session | 501 reconciliation_not_enabled (BankReconciliationApiSetup.cs:77); 403 forbidden (Require); manager/port codes |
| .match | POST /sessions/{id}/matches | :32,119-137 | {statementLineId, journalLineId, amount} (amount >0, 4 dp, <1e16: ReconciliationSessionManager.cs:153) | 201 match | session_not_found 404, session_reviewed/session_closed 409 (ReconciliationSessionRules.cs:36-38), match_invalid 400 |
| .voidMatch | POST /matches/{id}/void | :33,139-144 | no body | 200 match | match_not_found 404, session_* 409 |
| .review | POST /sessions/{id}/review | :34,146-153 | If-Match revision; no body | 200 {session,newFlags,openFlags} | 428 precondition_required, 400 invalid_request If-Match, 412 revision_conflict, 409 reviewer_not_independent (Manager.cs:182) |
| .acknowledgeFlag | POST /flags/{id}/acknowledge | :36,166-182 | {note} trimmed 1..500 | 200 flag | 400 invalid_request note |
| printTemplates.getVersion | GET /print/templates/{id}/versions/{n} | PrintTemplateEndpoints.cs:31,70-79 | n >= 1 | 200 version | 404 print_template_version_not_found, 501 print_not_enabled (PrintSetup.cs:84) |
| .create | POST /print/templates | :29,81-101 | {code, documentType, paper a4/a5/thermal, nameAr?, nameEn?} (PrintSetup.cs:120) | 201 template | 403 forbidden (Design) |
| .check | POST /{id}/check | :32,116-128 | {body: object} | 200 {valid, issues[{code,where}]} | 404 print_template_not_found, 400 body required_object/too_large |
| .publish | POST /{id}/versions | :33,130-142 | {body: object}, max 1048576 chars | 201 version | print_template_inactive 409, document_type_not_registered 400 (PrintTemplateLifecycle.cs:95-100), template_invalid 400 |
| .retire / .reactivate | POST /{id}/retire, /reactivate | :34-35,144-158 | If-Match revision; no body | 200 template | 400 invalid_if_match, 428 precondition_required, 412 revision_conflict |
| recurring.retryRun | POST /recurring/runs/{id}/retry | RecurringEndpoints.cs:26,60-70 | no body | NEVER success | 501 recurring_retry_not_available (always, after permission/shape checks), 501 recurring_not_enabled (RecurringApiSetup.cs:60), 403 forbidden |
| recurring.preview | POST /recurring/templates/{id}/preview | :27,79-114 | {rule{unit day/week/month/year, every, start, end?}, timeZoneId <=64, catchUpWindowDays 0..3660, maxCycles 1..1000} | 200 {today,truncated,cycles[]} | 400 invalid_request fields (invalid_time_zone, scan_limit_exceeded, recurring_rule_invalid) |

Response types come from the server body builders (ReconciliationApiModel.cs:36-73, PrintTemplateEndpoints.cs:38-44,127, RecurringApiModel.cs:55-59). Codes not read in source are not listed; an unlisted code passes through as `ApiError.code` unchanged.

## Files (all new, under src/frontend/packages/api-client/src/lw/ops/)
transport.ts, bankReconciliation.ts, printTemplates.ts, recurring.ts, index.ts, fakeTransport.testutil.ts, bankReconciliation.test.ts, printTemplates.test.ts, recurring.test.ts. No dependency, no existing file edited.

## Executed
- `flock -o /tmp/hasm-q-heavy.lock npm --prefix src/frontend run typecheck`: pass (web, api-client, ui, e2e).
- `npx vitest run src/lw/ops` in packages/api-client: 3 files, 21 tests passed (8 bank-rec, 7 print, 6 recurring).
- Whole api-client suite `npx vitest run`: 10 files, 175 tests passed.

## Self-review (adversarial)
- Contract drift: every path/body/limit re-read against the endpoint file above; amount rule mirrors Manager.cs:153; print body limit mirrors PrintTemplateService.cs:39 (compared on the JSON text, as the server compares GetRawText).
- Error mapping: no translation; `opsGate` only labels the 501 codes named in source, unknown 501 stays `isGated` from errors.ts.
- Abort: signal forwarded unchanged; an already-aborted signal rejects before the transport (nothing sent); no listeners registered, nothing to leak. All methods are `async`, so local guard errors reject (never throw synchronously).
- Guards throw `OpsBuildError` (programming signal), never mimic a server answer.

## NOT RUN
- No real backend or browser run; adapters are not wired to the shared client (Cloud request Q-L11-2); no e2e spec. Reservations and sales documents not implemented (not mapped).
