# Party registry (`/api/v1/company/parties`, `/api/v1/admin/parties`)

Status: WIRED (`MapPartyEndpoints`, `src/backend/Hasm.Api/Company/PartyEndpoints.cs:45-63`). Shared behaviour: [CONVENTIONS](../CONVENTIONS.md). Company routes: the local parties of the session company and the shared identities it is linked to, with company-wide `company.parties.*` permissions. Admin routes: the central approval queue, identity administrators only (policy `AdministratorPolicy` plus `AuthenticatedPolicy`, re-checked in the deciding transaction) (`:34-37`, `:58`). No endpoint returns a balance, another company's local data or the companies linked to a shared identity (`:37`). Sensitive identifiers (`taxNumber`, `registrationNumber`) appear only in the admin proposal bodies (`:206`).

## Routes
| METHOD | Path | Permission and scope | Success | Errors | Notes |
|---|---|---|---|---|---|
| GET | /api/v1/company/parties/capabilities | session; reports `company.parties.*` held company-wide | 200 `{view,create,update,submit,configure}` | 401 | `:123-129`; service `PartyService.cs:553-554` |
| GET | /api/v1/company/parties | `company.parties.view` (company) | 200 `{total,parties[],registryUnavailable}` | 400 invalid_request, 403 | query `search,linkState,offset(default 0),limit(default 50),active(true\|false),withoutRole(customer\|supplier)`; filters applied in SQL before paging (`:131-145`; service `:560`) |
| POST | /api/v1/company/parties | `company.parties.create` (company) | 201 party + ETag + Location | 400, 403, 409 | body 64 KiB; unique code conflict at `PartyService.cs:140` (`:154-160`; service `:570`) |
| POST | /api/v1/company/parties/sync | `company.parties.configure` (company; see note) | 200 `{delivered,applied,failed,waiting,registryUnavailable}` | 403, 503 | no body (`:178-183`) |
| POST | /api/v1/company/parties/reconcile | `company.parties.configure` (company) | 200 `{repairRequested,registryUnavailable,findings[]}` | 403 | query `repair` (true to repair) (`:185-194`; service `:586`) |
| GET | /api/v1/company/parties/{id} | `company.parties.view` (company) | 200 party + ETag | 403, 404 | `:147-152`; service `:564` |
| PUT | /api/v1/company/parties/{id} | `company.parties.update` (company) | 200 party + ETag | 400, 403, 404, 409, 412, 428 | `If-Match` (`:162-168`; service `:573`) |
| POST | /api/v1/company/parties/{id}/propose | `company.parties.submit` (company) | 200 party + ETag | 400 invalid_if_match, 403, 404, 409, 412 shared_revision_conflict, 428 shared_revision_required | body `SharedIdentityInput`; 412 carries `currentSharedRevision` (`:100-101`, `:170-176`; service `:576`) |
| GET | /api/v1/admin/parties/proposals | identity administrator (policy) | 200 `{total,proposals[]}` | 401 unauthenticated, 403, 503 registry_unavailable | query `status,offset,limit` (`:200-208`) |
| GET | /api/v1/admin/parties/proposals/{id} | identity administrator (policy) | 200 proposal + ETag | 401, 403, 404, 503 | `:210-214` |
| POST | /api/v1/admin/parties/proposals/{id}/approve | identity administrator (policy) | 200 proposal + ETag | 400 invalid_if_match, 401, 403, 409, 412, 428, 503 | body `{linkTo}` (a shared identity id to link instead of creating) (`:42`, `:216-221`) |
| POST | /api/v1/admin/parties/proposals/{id}/reject | identity administrator (policy) | 200 proposal + ETag | 400 invalid_if_match, 401, 403, 409, 412, 428, 503 | body `{note}` (`:223-228`) |
| GET | /api/v1/admin/parties/search | identity administrator (policy) | 200 `{identities[]}` | 401, 403, 503 | query `term` (`:230-234`) |

## Request fields (validators `PartyValidation`, `PartyModel.cs:99-179`; errors answer `400 validation_failed` with `fields[{field,code}]`; texts are trimmed and NFC-normalised, empty becomes absent)
### Create POST and update PUT (`LocalPartyInput`, `TryLocal`, `:139-153`)
| Field | Rule and codes |
|---|---|
| `code` | required (`required`); upper-cased; `^[A-Z0-9][A-Z0-9._-]{0,29}$` (`invalid_code`); a duplicate is a conflict |
| `displayName` | required (`required`); at most 200 characters (`too_long`); no control characters (`invalid_characters`) |
| `notes` | optional; at most 1000 characters, same codes |
| `isActive` | optional boolean, default true |
| `identity` | REQUIRED on create (every new local party proposes its shared identity; the `identity.` prefixed fields below); on update any `identity` gives `identity` `use_propose` |

### Shared identity (create `identity`, and the `propose` body; `SharedIdentityInput`, `TryIdentity`, `:156-179`)
| Field | Rule and codes |
|---|---|
| `kind` | required (`required`); 1 organization or 2 individual (`invalid_kind`) |
| `legalNameAr` | required (`required`); at most 200 characters |
| `legalNameEn` | optional; at most 200 characters |
| `taxNumber`, `registrationNumber` | optional; inner spaces removed, upper-cased; letters, digits, `.`, `/`, `-`, 1 to 50 characters (`invalid_identifier`) |
| `status` | only a change proposal may set it: 1 active or 2 inactive; a new identity must be active; other values give `invalid_status` |
| `note` | optional; at most 500 characters (justifies the proposal) |
| `viewedSharedRevision` | the shared revision the user saw; a CHANGE proposal must carry it and it must still be current (`428 shared_revision_required`, `412 shared_revision_conflict` with `currentSharedRevision`) |
A missing identity object gives `identity` `required`.

### Enums (persisted, never renumbered; `PartyModel.cs:7-29`)
`PartyKind` 1 organization, 2 individual; `GlobalPartyStatus` 1 active, 2 inactive; `linkState` 1 pending central decision, 2 linked, 3 proposal rejected; request kind 1 new identity, 2 change; request status 1 pending delivery, 2 delivered, 3 completed; request outcome 1 approved, 2 rejected, 3 refused by the registry; proposal status 1 pending, 2 approved, 3 rejected; resolution 1 created, 2 linked, 3 changed.

### Admin bodies
Approve `{linkTo}` (a shared identity id to link instead of creating) and reject `{note}`: their rules are in the central approval service and were NOT re-read here.

## Notes
- A central-registry database failure is `503 {"error":"registry_unavailable"}` (`:95`, `:104-108`).
- The permission needed by `sync` is evaluated in `PartyManagementService.SyncAsync`; it was NOT RE-VERIFIED line by line (the catalog offers `company.parties.configure` for reconcile).
- Party fields: list rows carry `id,code,displayName,isActive,linkState,legalNameAr,legalNameEn,hasOpenRequest,revision,updatedAtUtc` (`:142`). Real values must never be used in examples.

## Sources
- `src/backend/Hasm.Api/Company/PartyEndpoints.cs:34-235`
- `src/backend/Hasm.Infrastructure/Parties/PartyService.cs:546-586`
- `src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs:352-356`
