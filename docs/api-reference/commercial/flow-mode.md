# Flow-mode policy (`/api/v1/company/flow-mode`)

Status: WIRED as a configuration workflow; drafting and approving a policy activates NOTHING: "no document type has a flow yet, so documents behave exactly as before" (`src/backend/Hasm.Api/Company/FlowModePolicyEndpoints.cs:22-26`). Shared behaviour: [CONVENTIONS](../CONVENTIONS.md). Company-scoped `company.flowmode.view`, `.configure`, `.approve`, held by no preset role according to the endpoint comment. Changes use `If-Match` with the revision. No delete route and no route that writes a type's flow. Body limit 16 KiB (`:30`).

## Routes
| METHOD | Path | Permission and scope | Success | Errors | Notes |
|---|---|---|---|---|---|
| GET | /api/v1/company/flow-mode/policies | `company.flowmode.view` (company) | 200 policies | 403 | query `flow`; service `FlowModePolicyService.cs:314` (`:82-85`) |
| GET | /api/v1/company/flow-mode/effective | `company.flowmode.view` | 200 policy body | 403, 404 | service `:321` |
| GET | /api/v1/company/flow-mode/drafts | `company.flowmode.view` | 200 `{drafts[]}` | 403 | query `flow,status`; permission judged before the filters (`:75-80`; service `:298`) |
| POST | /api/v1/company/flow-mode/drafts | `company.flowmode.configure` | 201 draft + ETag + Location | 400, 403, 409 | body `{flow,allowDirect,allowSeparate,reason,acknowledgementText}` (`:31`, `:40`; service `:327`) |
| GET | /api/v1/company/flow-mode/drafts/{id} | `company.flowmode.view` | 200 draft + ETag | 403, 404 | service `:308` |
| PUT | /api/v1/company/flow-mode/drafts/{id} | `company.flowmode.configure` | 200 draft + ETag | 400, 403, 404, 409, 412, 428 | service `:330` |
| POST | /api/v1/company/flow-mode/drafts/{id}/submit | `company.flowmode.configure` | 200 draft + ETag | 400 invalid_if_match, 403, 404, 409, 412, 428 | service `:333` |
| POST | /api/v1/company/flow-mode/drafts/{id}/approve | `company.flowmode.approve` | 200 policy body | 400, 403, 404, 409, 412, 428 | service `:339` |
| POST | /api/v1/company/flow-mode/drafts/{id}/reject | `company.flowmode.approve` | 200 draft + ETag | 400, 403, 404, 409, 412, 428 | body `{reason}`, 16 KiB (`:45`; service `:354`) |
| POST | /api/v1/company/flow-mode/drafts/{id}/cancel | `company.flowmode.configure` | 200 draft + ETag | 400, 403, 404, 409, 412, 428 | service `:336` |

## Notes
Draft status values: `draft`, `submitted`, `approved`, `rejected`, `cancelled` (`:49`). Draft body fields: `id,flow,allowDirect,allowSeparate,reason,acknowledgementText,status,revision,createdBy,createdAtUtc,lastEditedBy,updatedAtUtc,submittedBy,submittedAtUtc,decidedBy,decidedAtUtc,decisionReason` (`:53-58`). Policy body fields: `id,flow,version,allowDirect,allowSeparate,reason,acknowledgementText,createdBy,...,contentHash` (`:60-64`). Success statuses for create (201) follows the `CreatedEtag` pattern of the sibling group and was not re-read for this file.

## Sources
- `src/backend/Hasm.Api/Company/FlowModePolicyEndpoints.cs:22-85`
- `src/backend/Hasm.Infrastructure/FlowMode/FlowModePolicyService.cs:290-354`
- `src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs:406-408`
