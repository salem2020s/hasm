# Fiscal calendar, reopen requests and year-end closing (`/api/v1/company/fiscal-years`, `fiscal-periods`, `fiscal-reopen-requests`, `fiscal-closing`)

Status: WIRED (`MapFiscalEndpoints`, `src/backend/Hasm.Api/Company/FiscalEndpoints.cs:36-54`; `MapFiscalClosingEndpoints`, `FiscalClosingEndpoints.cs:19-30`). Shared behaviour: [CONVENTIONS](../CONVENTIONS.md). Existing contract: none.

## Routes
| METHOD | Path | Permission and scope | Success | Errors | Notes |
|---|---|---|---|---|---|
| GET | /api/v1/company/fiscal-years | `company.fiscalyears.view` (company) | 200 `{years[],today,closeChecksImplemented,closeChecksNotApplicable,can{...}}` | 403 | `today` is null until the company time zone is chosen (`FiscalEndpoints.cs:70-98`) |
| POST | /api/v1/company/fiscal-years | `company.fiscalyears.create` (company) | 201 year body, `ETag`, `Location` | 400, 403, 409 | body `FiscalYearInput`, 16 KiB (`:107-113`) |
| GET | /api/v1/company/fiscal-years/{id} | `company.fiscalyears.view` (company) | 200 year body + ETag | 403, 404 | `:100-105` |
| POST | /api/v1/company/fiscal-years/{id}/close | `company.fiscalyears.close` (company) | 200 year body + ETag | 403, 404, 409, 412, 428 | `If-Match` (`:123-124`) |
| POST | /api/v1/company/fiscal-years/{id}/reopen-requests | `company.fiscalreopen.create` (company) | 201 request body, ETag, Location | 400, 403, 404, 409, 412, 428 | body `ReasonInput` (`:168-169`) |
| POST | /api/v1/company/fiscal-periods/{id}/soft-close | `company.fiscalperiods.close` (company) | 200 period body + ETag | 403, 404, 409, 412, 428 | `:125-126` |
| POST | /api/v1/company/fiscal-periods/{id}/reopen | `company.fiscalperiods.reopen` (company) | 200 period body + ETag | 403, 404, 409, 412, 428 | reopens a soft close (`:127-128`; permission comment `PermissionCatalog.cs:100`) |
| POST | /api/v1/company/fiscal-periods/{id}/final-close | `company.fiscalperiods.finalclose` (company) | 200 period body + ETag | 403, 404, 409, 412, 428 | `:129-130` |
| POST | /api/v1/company/fiscal-periods/{id}/reopen-requests | `company.fiscalreopen.create` (company) | 201 request body, ETag, Location | 400, 403, 404, 409, 412, 428 | body `ReasonInput` (`:166-167`) |
| GET | /api/v1/company/fiscal-reopen-requests | `company.fiscalreopen.view` (company) | 200 `{requests[]}` | 403 | each request carries `mine`, `canApprove`, `canCancel` (`:134-153`) |
| POST | /api/v1/company/fiscal-reopen-requests/{id}/approve | `company.fiscalreopen.approve` (company) | 200 request body + ETag | 403, 404, 409, 412, 428 | self-approval refused by the service and by PostgreSQL (`PermissionCatalog.cs:103-104`); service `FiscalCalendarManagementService.cs:64-82` |
| POST | /api/v1/company/fiscal-reopen-requests/{id}/deny | `company.fiscalreopen.approve` (company) | 200 request body + ETag | 400, 403, 404, 409, 412, 428 | body `{note}` (`:172-173`; service `:86`) |
| POST | /api/v1/company/fiscal-reopen-requests/{id}/cancel | `company.fiscalreopen.create` (company) | 200 request body + ETag | 403, 404, 409, 412, 428 | requester cancels own pending request (`:174-175`; service `:89`) |
| GET | /api/v1/company/fiscal-closing/settings | `company.fiscalclosing.view` (company) | 200 `{settings{equityAccountId,...,requireApproval,revision,configured},can{...}}` + ETag | 403 | `FiscalClosingEndpoints.cs:58-70` |
| PUT | /api/v1/company/fiscal-closing/settings | `company.fiscalclosing.configure` (company) | 200 settings + ETag | 400 invalid_if_match, 403, 412, 428 | body limit 8 KiB (`:17`, `:72-78`) |
| GET | /api/v1/company/fiscal-closing/years | `company.fiscalclosing.view` (company) | 200 `{years[]{yearId,name,startDate,endDate,closings[],carryforwards[]}}` | 403 | `:80-88` |
| GET | /api/v1/company/fiscal-closing/years/{yearId}/preview | `company.fiscalclosing.view` (company) | 200 preview with `closingLines`, `openingLines`, `checks[]`, `canClose`, `canCarryForward`, `evidenceHash` | 403, 404 | amounts are 4-decimal strings (`:51-56`, `:90-95`) |
| POST | /api/v1/company/fiscal-closing/years/{yearId}/close | `company.fiscalclosing.create` and `company.journal.create` (company) | 201 closing body | 403, 404, 409 closing_already_exists | generates an ordinary journal entry (`:97-104`; service `FiscalYearClosingService.cs:455-457`, `:304`) |
| POST | /api/v1/company/fiscal-closing/years/{yearId}/carry-forward | `company.fiscalclosing.create` and `company.journal.create` (company) | 201 carry-forward body | 403, 404, 409 carryforward_already_exists | `:106-113`; service `:460`, `:334` |
| POST | /api/v1/company/fiscal-closing/years/{yearId}/reverse-opening | `company.fiscalclosing.reverse` (company) | 200 `{entryId,status,type,revision,entryDate}` | 400, 403, 404, 409 | body `YearEndReversalInput` (`:117-122`; service `:464-466`) |
| POST | /api/v1/company/fiscal-closing/years/{yearId}/reverse-closing | `company.fiscalclosing.reverse` (company) | 200 `{entryId,status,type,revision,entryDate}` | 400, 403, 404, 409 | `:124-129`; service `:479-481` |

## Order of checks
`If-Match` syntax (400 `invalid_if_match`) precedes the permission check on every revisioned route (`FiscalEndpoints.cs:115-121`, `:155-164`). The fiscal-closing close, carry-forward and reversal routes take no `If-Match`.

## Body notes
Period states: `open`, `soft_closed`, `final_closed` (`FiscalEndpoints.cs:59`). Year body: `id,name,startDate,endDate,periodType,timeZone,closed,closedAtUtc,revision,createdAtUtc,periods[]` (`:63-68`). Dates are `yyyy-MM-dd`.

## Gated or inert
`closeChecksImplemented` is false while some module close-check is not implemented; the code comment says the UI must not present a close as verified then (`FiscalEndpoints.cs:83-85`). Closing entries are ordinary journal entries approved, posted and reversed through [journal](journal.md) (`FiscalClosingEndpoints.cs:11-13`).

## Not included
Accounting treatment of year-end closing: NOT DESCRIBED here (not stated by the endpoint code).

## Sources
- `src/backend/Hasm.Api/Company/FiscalEndpoints.cs:36-175`
- `src/backend/Hasm.Api/Company/FiscalClosingEndpoints.cs:19-129`
- `src/backend/Hasm.Infrastructure/CompanyConfiguration/FiscalCalendarManagementService.cs:19-89`
- `src/backend/Hasm.Infrastructure/Ledger/FiscalYearClosingService.cs:438-481`
- `src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs:260-268`, `:423-426`
