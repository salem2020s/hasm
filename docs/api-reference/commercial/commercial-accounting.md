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

## Request fields (create POST and update PUT body `{note,lines[]}`; `CommercialAccountingService.cs:71-153`; errors answer `400 validation_failed` with `fields[{field,code}]`; absent body gives `body` `required`)
Constants (`CommercialAccountingModel.cs:29-37`): `revenueTrigger` 1 invoice approval, 2 delivery approval; `taxTrigger` 0 no tax recognition policy declared; `discountPresentation` 1 gross with discount account, 2 net; draft status 1 draft, 2 submitted, 3 approved, 4 rejected, 5 cancelled.

| Field | Rule and codes |
|---|---|
| `note` | optional; trimmed; at most 500 characters, no control characters (`invalid_text`) |
| `lines[]` | required and not empty (`lines_required`); at most the line maximum (`too_many_lines`; the constant was NOT read) |
| `lines[i].docType` | required (`required`); must be a registered document type (`unknown_document_type`); one line per type (`duplicate_document_type`) |
| `lines[i].revenueTrigger` | 1 or 2 (`invalid_trigger`) |
| `lines[i].taxTrigger` | 0, 1 or 2 are the known values (`invalid_trigger` otherwise) BUT any value above 0 is refused with `tax_scenario_unsupported`: only 0 (no policy declared) is accepted for now (fail closed, `:88`) |
| `lines[i].discountPresentation` | 1 or 2 (`invalid_presentation`) |
| `lines[i].revenueAccountId`, `receivableAccountId` | required (`required`) |
| `lines[i].unbilledReceivableAccountId` | required when the revenue trigger is delivery approval (`unbilled_account_required`); not allowed when it is invoice approval (`unbilled_account_not_allowed`) |
| `lines[i].discountAccountId` | required for presentation 1 (`discount_account_required`); not allowed for presentation 2 (`discount_account_not_allowed`) |
| `lines[i].taxOutputAccountId` | required when `taxTrigger` > 0 (`tax_account_required`); not allowed when 0 (`tax_account_not_allowed`) |
| `lines[i].cogsAccountId` | optional; must equal the current inventory-accounting issue counter account, otherwise the equality judge returns a refusal code (`CommercialEffectJudge.JudgeCogsEquality`; a different COGS account needs the clearing mechanism, not delivered) |
| the six account ids of one line | must all be different (`revenueAccountId` `accounts_must_differ`) |
| account classes (database check, `:127-145`) | revenue account and discount account must be revenue accounts; receivable and unbilled receivable asset accounts; tax output a liability account; COGS an expense account (`account_class_mismatch`); each must exist (`account_not_found`), not be a group (`account_not_postable`), be active (`account_inactive`) and, if limited to one currency, that must be the base currency (`account_currency_not_base`) |
| reject body `{reason}` | required, 1 to 500 characters without control characters (`reason_required`, `:300`) |

The recreate route takes no body (`If-Match` is the attempt number).

## Notes
- Draft status values: `draft`, `submitted`, `approved`, `rejected`, `cancelled` (`:53`). Line fields: `docType,revenueTrigger,taxTrigger,discountPresentation,revenueAccountId,receivableAccountId,unbilledReceivableAccountId,discountAccountId,taxOutputAccountId,cogsAccountId` (`:57-58`); triggers and presentation are numbers.
- Accounting meaning of the triggers and accounts is NOT DESCRIBED here (the endpoint code does not state it).
- The recreate route can re-create a journal entry; its availability in production follows the surrounding posting gates, which are NOT DETERMINABLE from this file.

## Sources
- `src/backend/Hasm.Api/Company/CommercialAccountingEndpoints.cs:23-144`
- `src/backend/Hasm.Infrastructure/CommercialAccounting/CommercialAccountingService.cs:43`, `:441-497`
- `src/backend/Hasm.Infrastructure/CommercialAccounting/CogsReclassRecreateService.cs:93-103`
- `src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs:412-415`
