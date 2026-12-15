# Generic import framework (`/api/v1/company/imports`)

Status: WIRED. Shared behaviour: [CONVENTIONS](../CONVENTIONS.md). Company from the server session only. Every call is authorized inside `ImportManagementService` or `ImportTemplateService`: the generic import permission AND, where noted, the adapter's own business permission (upload permission or view permission of the adapter; the adapter codes themselves are NOT listed here). The upload body is the raw file (never multipart, never a path); there is NO download route for originals (`src/backend/Hasm.Api/Company/ImportEndpoints.cs:9-13`). State-changing batch routes require `If-Match` with the batch revision (`400 invalid_if_match` when unreadable; 412/428 per CONVENTIONS). Small action bodies are limited to 4 KiB; mapping 64 KiB; resolutions 512 KiB; upload = configured max file bytes plus 64 KiB (`:21-50`).

## Routes
| METHOD | Path | Permission and scope | Success | Errors | Notes |
|---|---|---|---|---|---|
| GET | /api/v1/company/imports/adapters | `company.imports.view` (company) | 200 `{adapters[],limits}` | 403 | `canUpload` is per adapter from `company.imports.upload`; limits include maxFileBytes, maxRows, maxColumns, formats xlsx/csv, encodings (`:67-76`; service `:25-26`) |
| GET | /api/v1/company/imports/templates | `company.imports.view` | 200 `{templates[]}` | 403 | query `adapter` (`:179`; template service `:136`) |
| GET | /api/v1/company/imports/templates/{adapter}/{name}/history | `company.imports.view` plus adapter view permission | 200 `{versions[]}` | 403 | unknown adapter is answered 403 (template service `:152`) |
| POST | /api/v1/company/imports/templates/{adapter}/{name}/retire | `company.imports.upload` plus adapter upload permission | 200 template | 400, 403, 404, 409 | body `{expectedVersion}` (`:175`, `:207`; template service `:223`) |
| POST | /api/v1/company/imports/{id}/mapping/template | `company.imports.upload` plus adapter upload permission | 200 template | 400, 403, 404, 409 | body `{name,expectedVersion}` (`:173`, `:193`; template service `:203-208`) |
| POST | /api/v1/company/imports/{id}/mapping/apply-template | `company.imports.upload` plus adapter upload permission | 200 `{name,version,mapping,unmatched}` | 400, 403, 404 | body `{name}` (`:200`; template service `:230-235`) |
| GET | /api/v1/company/imports/settings | `company.imports.view` | 200 `{settings,can}` + ETag | 403 | `can.configure` from `company.imports.configure` (`:308-316`; service `:197`) |
| PUT | /api/v1/company/imports/settings | `company.imports.configure` | 200 settings + ETag | 400, 403, 409, 412, 428 | fields retentionDays, pendingExpiryDays, revision, configured (`:306`, `:318`; service `:200`) |
| POST | /api/v1/company/imports/maintenance/run | `company.imports.configure` | 200 `{expired,purged,rewrapped}` | 403 | `:328`; service `:204` |
| POST | /api/v1/company/imports/maintenance/rewrap | `company.imports.configure` | 200 rewrap outcome | 403 | adds skipped, failed, remainingUnderOtherKeys, unknownKeys, keyIdsInUse, oldKeysMayBeRetired (`:343-347`; service `:208`) |
| GET | /api/v1/company/imports/ | `company.imports.view` | 200 `{imports[]}` | 400 invalid_status, 403 | query `status,adapter,limit,offset` (defaults 50 and 0, not clamped here; `:78-85`; service `:57`) |
| POST | /api/v1/company/imports/ | `company.imports.upload` plus adapter upload permission | 201 batch + ETag | 400 or 422 validation (`unknown_adapter` when the adapter is unknown), 403, 413 file_too_large | raw body; query `adapter,fileName`; header `Idempotency-Key` optional (`:87-104`; service `:37-41`) |
| GET | /api/v1/company/imports/{id} | `company.imports.view` | 200 batch + ETag | 403, 404 import_not_found | `:106`; service `:53` |
| POST | /api/v1/company/imports/{id}/stage | `company.imports.upload` plus adapter upload permission | 200 batch | 400, 403, 404, 409, 412, 428 | body `StageInput` (fields NOT RE-VERIFIED) (`:113`; service `:80`) |
| POST | /api/v1/company/imports/{id}/cancel | `company.imports.cancel` plus adapter upload permission | 200 batch | 400, 403, 404, 409, 412, 428 | `:121`; service `:186` |
| POST | /api/v1/company/imports/{id}/renew | `company.imports.upload` plus adapter upload permission | 200 batch | 400, 403, 404, 409, 412, 428 | `:129`; service `:192` |
| GET | /api/v1/company/imports/{id}/rows | `company.imports.view` | 200 `{headers,total,offset,rows[]}` | 403, 404 | query `offset,limit,status` (defaults 0 and 100; `:137`; service `:65`) |
| GET | /api/v1/company/imports/{id}/events | `company.imports.view` | 200 `{events[]}` | 403, 404 | `:147`; service `:73` |
| GET | /api/v1/company/imports/{id}/fields | `company.imports.view` | 200 `{resolutions,fields[],options}` | 403, 404 | `:157`; service `:87` |
| GET | /api/v1/company/imports/{id}/mapping/suggestion | `company.imports.view` | 200 `{mapping}` | 403, 404 | `:214`; service `:95` |
| PUT | /api/v1/company/imports/{id}/mapping | `company.imports.upload` plus adapter upload permission | 200 batch | 400, 403, 404, 409, 412, 428 | body is a JSON mapping object (`:221`; service `:101`) |
| POST | /api/v1/company/imports/{id}/dry-run | `company.imports.upload` plus adapter upload permission | 200 batch | 400, 403, 404, 409, 412, 428 | `:229`; service `:107` |
| POST | /api/v1/company/imports/{id}/resolutions | `company.imports.upload` plus adapter upload permission | 200 batch | 400, 403, 404, 409, 412, 428 | body `{resolutions[]}` (`:237-245`; service `:113`) |
| GET | /api/v1/company/imports/{id}/plan-check | `company.imports.view` | 200 `{fresh,currentPlanHash,approvedPlanHash,blocking}` | 403, 404 | `:247`; service `:119` |
| POST | /api/v1/company/imports/{id}/submit | `company.imports.submit` plus adapter upload permission | 200 batch | 400, 403, 404, 409, 412, 428 | `:254`; service `:125` |
| POST | /api/v1/company/imports/{id}/withdraw | `company.imports.submit` plus adapter upload permission | 200 batch | 400, 403, 404, 409, 412, 428 | `:262`; service `:131` |
| POST | /api/v1/company/imports/{id}/approve | `company.imports.approve` | 200 batch | 400, 403, 404, 409, 412, 428 | body `{comment}`; the adapter view permission is also checked (`:270-278`; service `:141`, `:172`) |
| POST | /api/v1/company/imports/{id}/reject | `company.imports.approve` | 200 batch | 400, 403, 404, 409, 412, 428 | body `{comment}` (`:280-286`; service `:151`) |
| POST | /api/v1/company/imports/{id}/apply | `company.imports.apply` plus adapter upload permission | 200 batch | 400, 403, 404, 409, 412, 428 | the approver must still hold the permissions (service `:165-172`); WHAT gets written is the adapter's behaviour and is NOT DESCRIBED here |
| GET | /api/v1/company/imports/{id}/decisions | `company.imports.view` | 200 `{decisions[]}` | 403, 404 | `:296`; service `:180` |

## Request fields
Read from `ImportModel.cs:41,49`, `ImportService.cs:266-292,406-407`, `ImportMapping.cs:35-70`, `ImportTemplateService.cs:49,210-238`.

| Body | Field | Rule | Codes |
|---|---|---|---|
| stage | `sheet` | optional int, default 0, must be 0..sheets-1 | `invalid_worksheet` |
| stage | `headerRow` | optional int, default 1, 1..1000 | `invalid_header_row` |
| stage | `encoding` | optional, default `utf-8`, trimmed and lower-cased (documented values utf-8, utf-16, windows-1256; the accepted set is decided in the file reader and was NOT re-verified) | `file` + reader code |
| stage | `delimiter` | optional; one character, or the two characters `\t` meaning tab; empty = detect | `invalid` |
| stage | (state) | `expectedRevision` from `If-Match` required; batch status must be uploaded, staged, mapped, validated or failed; original must still exist | 428 `precondition_required`, 412 `revision_conflict`, 409 `batch_not_stageable`, 409 `original_unavailable`, 409 `original_corrupted` |
| settings PUT | `retentionDays` | required int, 1..`MaxRetentionDays` (default 3650) | `out_of_range` |
| settings PUT | `pendingExpiryDays` | required int, 1..`MaxRetentionDays` | `out_of_range` |
| settings PUT | (defaults) | when never configured the effective values are 30 and 30; an unchanged PUT returns the current settings with no new revision and no event | |
| mapping PUT | root | must be a JSON object with a `fields` object | `mapping` `required`, `mapping.fields` `required` |
| mapping PUT | `options.decimalSeparator`, `options.thousandsSeparator`, `options.dateFormat` | each must be in the fixed allowed list (list NOT re-verified here); thousands separator may not equal the decimal separator | `invalid`, `same_as_decimal` |
| template save | `name` | cleaned name; invalid is refused | `name_invalid` |
| template save | `mapping.fields` | at least one field | `required` |
| template retire / apply | `name` | cleaned name | `name_invalid` |

Not re-verified: the `comment` rules of approve and reject, the `resolutions[]` item shape, and `expectedVersion` handling.

## Notes
- Batch body fields: `id,adapter,adapterVersion,status,fileName,fileKind,fileSize,fileSha256,keyId,options,sheets[],rowCount,rowsHash,planHash,revision,createdBy,createdAtUtc,updatedAtUtc,submittedBy,submittedAtUtc,expiresAtUtc,terminalAtUtc,originalAvailable,rowsAvailable,purgeAfterUtc,mapping,plan,result` (`:56-63`).
- "Plus adapter permission" is as read from the `Authorized(..., adapterUpload: true)` argument; the exact adapter permission code per adapter is NOT DETERMINABLE here.
- Status codes per route beyond the shared mapping were not re-read individually.

## Sources
- `src/backend/Hasm.Api/Company/ImportEndpoints.cs:14-348`
- `src/backend/Hasm.Infrastructure/Imports/ImportManagementService.cs:23-208`
- `src/backend/Hasm.Infrastructure/Imports/ImportTemplateService.cs:134-235`
- `src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs:427-433`
