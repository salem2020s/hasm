# Commercial accounting mapping (`/api/v1/company/commercial-accounting`)

Status: WIRED as a configuration workflow; it POSTS NOTHING and activates nothing: "no application path reads it for a journal yet" (`src/backend/Hasm.Api/Company/CommercialAccountingEndpoints.cs:24-26`). Shared behaviour: [CONVENTIONS](../CONVENTIONS.md). Company-scoped `company.commercialaccounting.view`, `.configure`, `.approve` and `.recreate`, held by no preset role according to the endpoint comment (`:24-25`). Changes use `If-Match` with the revision. There is no delete route. Body limit 64 KiB (`:31`).

## Routes
| METHOD | Path | Permission and scope | Success | Errors | Notes |
|---|---|---|---|---|---|
| GET | /api/v1/company/commercial-accounting/versions | `company.commercialaccounting.view` (company) | 200 `{versions[]}` | 403 | service `CommercialAccountingService.cs:461`; `:88-93` |
| GET | /api/v1/company/commercial-accounting/effective | `company.commercialaccounting.view` | 200 version body | 403, 404 | `:95-100`; service `:465` |
| GET | /api/v1/company/commercial-accounting/drafts | `company.commercialaccounting.view` | 200 `{drafts[]}` | 403 | query `status`; permission judged before the filter (`:81-86`; service `:448`) |
| POST | /api/v1/company/commercial-accounting/drafts | `company.commercialaccounting.configure` | 201 draft + ETag + Location | 400, 403, 409 | body `{note,lines[]}` (`:32-33`, `:104-110`; service `:470`) |
| GET | /api/v1/company/commercial-accounting/drafts/{id} | `company.commercialaccounting.view` | 200 draft + ETag | 403, 404 | `:102`; service `:456` |
| PUT | /api/v1/company/commercial-accounting/drafts/{id} | `company.commercialaccounting.configure` | 200 draft + ETag | 400, 403, 404, 409, 412, 428 | `:112-113`; service `:473` |
| POST | /api/v1/company/commercial-accounting/drafts/{id}/submit | `company.commercialaccounting.configure` | 200 draft + ETag | 400 invalid_if_match, 403, 404, 409, 412, 428 | `:114`; service `:476` |
| POST | /api/v1/company/commercial-accounting/drafts/{id}/approve | `company.commercialaccounting.approve` | 200 version body | 400 invalid_if_match, 403, 404, 409 version_conflict, 412, 428 | creates an immutable version (`:118-124`; service `:482`; `:43`) |
| POST | /api/v1/company/commercial-accounting/drafts/{id}/reject | `company.commercialaccounting.approve` | 200 draft + ETag | 400, 403, 404, 409, 412, 428 | body `{reason}` (`:116`; service `:497`) |
| POST | /api/v1/company/commercial-accounting/drafts/{id}/cancel | `company.commercialaccounting.configure` | 200 draft + ETag | 400, 403, 404, 409, 412, 428 | `:115`; service `:479` |
| POST | /api/v1/company/commercial-accounting/documents/{id}/cogs-reclass/recreate | `company.commercialaccounting.recreate` (company) | 200 `{documentId,attempt,journalEntryId,previousJournalEntryId}` + ETag (attempt) | 400 invalid_if_match, 403, 404, 409 recreate_retry or reclass_not_cancelled or the effect-inconsistent code, 412, 428 | `If-Match` = the attempt number the caller saw; manual re-creation of a cancelled cost of goods sold reclassification journal (`:49-50`, `:126-132`; service `CogsReclassRecreateService.cs:93-103`) |

## Notes
- Draft status values: `draft`, `submitted`, `approved`, `rejected`, `cancelled` (`:53`). Line fields: `docType,revenueTrigger,taxTrigger,discountPresentation,revenueAccountId,receivableAccountId,unbilledReceivableAccountId,discountAccountId,taxOutputAccountId,cogsAccountId` (`:57-58`); triggers and presentation are numbers.
- Accounting meaning of the triggers and accounts is NOT DESCRIBED here (the endpoint code does not state it).
- The recreate route can re-create a journal entry; its availability in production follows the surrounding posting gates, which are NOT DETERMINABLE from this file.

## Sources
- `src/backend/Hasm.Api/Company/CommercialAccountingEndpoints.cs:23-144`
- `src/backend/Hasm.Infrastructure/CommercialAccounting/CommercialAccountingService.cs:43`, `:441-497`
- `src/backend/Hasm.Infrastructure/CommercialAccounting/CogsReclassRecreateService.cs:93-103`
- `src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs:412-415`
