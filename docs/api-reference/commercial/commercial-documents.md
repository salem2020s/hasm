# Commercial documents (`/api/v1/company/commercial-documents`)

Status: WIRED as a framework; the production registration registers NO accounting effect (`src/backend/Hasm.Api/Company/CommercialEndpoints.cs:22-23`) and the type and link-pair registries are what the host composes (`/types` lists the registered document types, "empty in production until 3.15/3.16" per the code comment `:57`). Which document types the production composition registers on this branch is NOT DETERMINABLE FROM THIS FILE: read the registry registration in `Program.cs` or the composition code (`GET /types` shows it at run time). Shared behaviour: [CONVENTIONS](../CONVENTIONS.md). Existing contracts: `docs/api-contracts/sales-documents.md`, `purchase-documents.md`, `commercial-reconciliation.md` (Purchase* routes are not documented here).

Authorization is branch-scoped `company.commercialdocs.*` inside `CommercialDocumentManagementService` (`:42-45`). Changes use `If-Match` with the document revision. There is no DELETE route. A request body carries no price, tax, cost or snapshot field: unknown fields are ignored (`:45`).

## Routes
| METHOD | Path | Permission and scope | Success | Errors | Notes |
|---|---|---|---|---|---|
| GET | /api/v1/company/commercial-documents | `company.commercialdocs.view` (branch grants filter the rows) | 200 `{documents[],total}` | 400 invalid_request (partyId, currency, search), 403 | query `status(1-5),docType,branchId,limit(default 50),offset,partyId,currency(3 letters),search`; route is mapped with the path `"/"` (`:55`, `:92-101`; service `CommercialDocumentManagementService.cs:75-81`) |
| POST | /api/v1/company/commercial-documents | `company.commercialdocs.create` (branch of the document) | 200 document body (+ ETag) | 400, 403, 409 | route mapped as `"/"`; body 1 MiB; idempotent replay carries `replayed` (`:56`, `:109-110`; service `:95-115`) |
| GET | /api/v1/company/commercial-documents/types | `company.commercialdocs.view` or `company.commercialdocs.create` held anywhere | 200 `{types[],linkPairs[],shortCloseTypes[]}` | 403 | names only (`:57`, `:105-106`; service `:57-60`) |
| GET | /api/v1/company/commercial-documents/{id} | `company.commercialdocs.view` (document branch) | 200 document + ETag | 403, 404 | `:107-108`; service `:64-65` |
| GET | /api/v1/company/commercial-documents/{id}/approvals | `company.commercialdocs.view` | 200 `{plan[],decisions[]}` | 403, 404 | approval plan of the current revision (`:102-104`; service `:48-50`) |
| PUT | /api/v1/company/commercial-documents/{id} | `company.commercialdocs.update` | 200 document + ETag | 400, 403, 404, 409, 412, 428 | `If-Match` (`:111-112`; service `:122-124`) |
| POST | /api/v1/company/commercial-documents/{id}/submit | `company.commercialdocs.submit` | 200 document + ETag | 400 invalid_if_match, 403, 404, 409, 412, 428 | `:113-114`; service `:142-144` |
| POST | /api/v1/company/commercial-documents/{id}/withdraw | `company.commercialdocs.submit` | 200 document + ETag | same | `:115-116`; service `:150-152` |
| POST | /api/v1/company/commercial-documents/{id}/approve | `company.commercialdocs.approve` | 200 document + ETag | same | separate approve permission (`:44`, `:117-118`; service `:161-163`) |
| POST | /api/v1/company/commercial-documents/{id}/reject | `company.commercialdocs.approve` | 200 document + ETag | same | body `{reason}` (`:119-120`; service `:175-177`) |
| POST | /api/v1/company/commercial-documents/{id}/cancel | `company.commercialdocs.cancel` | 200 document + ETag | same | body `{reason}` (`:121-122`; service `:208-210`) |
| POST | /api/v1/company/commercial-documents/links | `company.commercialdocs.update` on the TARGET document's branch | 200 link body | 400, 403, 404, 409 | links are append-only; no PUT or DELETE; no `If-Match` (`:66-67`, `:125-126`; service `DocumentLinkManagementService.cs:40-48`) |
| GET | /api/v1/company/commercial-documents/{id}/links | `company.commercialdocs.view` | 200 `{links[]}` | 403, 404 | `:127-128`; service `:63-65` |
| GET | /api/v1/company/commercial-documents/{id}/line-quantities | `company.commercialdocs.view` | 200 `{lines[]{lineNo,ordered,fulfilled,invoiced,returned,remainingToFulfil,remainingToInvoice,remainingToReturn,shortClosed,open}}` | 403, 404 | `:129-131`; service `:88-90` |
| POST | /api/v1/company/commercial-documents/{id}/short-close | `company.commercialdocs.close` on the document branch (D-201) | 200 short-close body | 400, 403, 404, 409, 412, 428 | `If-Match`; body `ShortCloseInput` (`:70`, `:133-134`; service `:73-75`) |
| GET | /api/v1/company/commercial-documents/{id}/short-closes | `company.commercialdocs.view` | 200 `{shortCloses[]}` | 403, 404 | `:135-136`; service `:81-83` |

## Notes
- Status and mode are emitted as numbers (`(short)`), not names (`:76`); event kinds likewise (`:79`).
- A document of an unviewable branch answers like an unknown id by the shared `Authorized` pattern (not re-read per route).
- `exchangeRate`, `totalNet`, `totalTax`, `totalGross`, `quantity` JSON types are set by the view records: NOT DETERMINABLE from the endpoint file.

## Sources
- `src/backend/Hasm.Api/Company/CommercialEndpoints.cs:22-137`
- `src/backend/Hasm.Infrastructure/Commercial/CommercialDocumentManagementService.cs:48-210`
- `src/backend/Hasm.Infrastructure/Commercial/DocumentLinkManagementService.cs:40-90`
- `src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs:360-366`
