# Attachments (`/api/v1/company/attachments`)

Status: WIRED. Shared behaviour: [CONVENTIONS](../CONVENTIONS.md). Files are kept on the server and reached ONLY through these authorized endpoints. A download is always an attachment with the stored allow-listed type, `nosniff` and a sandboxing CSP, never inline. A sensitive file needs the sensitive permission and otherwise looks missing. Removal is revision-fenced with a reason; there is no DELETE route (`src/backend/Hasm.Api/Company/AttachmentEndpoints.cs:27-31`). Permissions are checked inside `AttachmentManagementService` (`AttachmentService.cs:659-756`). Action bodies are limited to 4 KiB (`:34`).

## Routes
| METHOD | Path | Permission and scope | Success | Errors | Notes |
|---|---|---|---|---|---|
| GET | /api/v1/company/attachments | `company.attachments.view` (company) plus the subject owner's view permission for `local_party` and `inventory_item` subjects | 200 `{items[],can}` | 400 invalid_request, 403, 404 | query `subjectKind,subjectId` both required; `sensitive` files are listed only for `company.attachmentssensitive.view` (`:77-86`; `AttachmentService.cs:659`, `:672-673`) |
| GET | /api/v1/company/attachments/capabilities | none beyond the session (answers the caller's own flags) | 200 `{view,upload,delete,sensitiveView,sensitiveUpload,allowedContentTypes}` | | `:69-75`; service `:662-667` |
| POST | /api/v1/company/attachments | `company.attachments.upload`; `company.attachmentssensitive.upload` when `sensitive=true`; plus the owner's view permission | 201 or 200 attachment + ETag (the status follows the shared `Map`; NOT RE-VERIFIED) | 400 invalid_request, 403, 408 upload_timeout, 413 file_too_large, 422 malware_detected, 503 upload_busy or scan_unavailable or storage/encryption not configured, 507 quota_exceeded | multipart/form-data with fields `subjectKind,subjectId,sensitive` and one file part; authorized BEFORE the body is read (`:123-183`; service `:677-680`) |
| GET | /api/v1/company/attachments/{id}/content | `company.attachments.view`; sensitive files need `company.attachmentssensitive.view` | 200 file bytes as attachment | 403, 404, 503 | headers `X-Content-Type-Options: nosniff`, `Content-Security-Policy: sandbox; default-src 'none'`, `Cache-Control: no-store`, `X-Hasm-Malware-Scan` (`:185-198`; service `:684-689`) |
| POST | /api/v1/company/attachments/{id}/remove | `company.attachments.delete` | 200 attachment + ETag | 400 invalid_if_match, 403, 404, 409, 412, 428 | body `{reason}`; revision in `If-Match` (`:236-242`; service `:723-727`) |
| POST | /api/v1/company/attachments/maintenance/rewrap | `company.attachmentssensitive.upload` | 200 `{rewrapped,skipped,failed,retainedUnderOtherKeys,oldKeysMayBeRetired}` | 403, 503 | `:200-205`; service `:696-698` |
| POST | /api/v1/company/attachments/maintenance/sweep | `company.attachmentssensitive.upload` | 200 `{removed}` | 403 | `:229-234`; service `:717-719` |
| POST | /api/v1/company/attachments/maintenance/verify | `company.attachmentssensitive.upload` | 200 verification counts | 403 | fields clean, checkedCount, ok, totalSensitive, totalBytes, missing, hashMismatch, keyUnavailable, unreadable, orphanFiles, keyIdsInUse (`:218-227`; service `:703-705`) |
| GET | /api/v1/company/attachments/usage | `company.attachmentssensitive.upload` | 200 usage | 403 | query `probe` (bool) probes the scanner; fields usedBytes, activeBytes, removedBytes, fileCount, quotaBytes, percent, level, scanner, scanning (`:207-216`; service `:710-712`) |

## Request fields
Read from `AttachmentService.cs:48-50,208-211,261-271,350-358,531-536`.

| Operation | Field | Rule | Codes |
|---|---|---|---|
| upload | `subjectKind` | must be a registered kind: `local_party` or `inventory_item` | 400 `subject_kind_invalid` |
| upload | `subjectId` | required GUID; the subject must exist in the company | `required`, `subject_not_found` |
| upload | `fileName` | cleaned by the file-name sanitiser; unusable names refused | `file_name_invalid` |
| upload | content type | must be one of: application/pdf, image/png, image/jpeg, text/plain, text/csv, the xlsx type, the docx type | `content_type_not_allowed` |
| upload | file | not empty; at most `MaxFileBytes` (default 25 MiB, configured value capped at 100 MiB); the leading bytes must match the declared type (PDF `%PDF-`, PNG and JPEG signatures, xlsx/docx ZIP signature; text and csv are not signature-checked) | `file_empty`, `file_too_large`, `content_type_mismatch` |
| upload | `sensitive` | true needs `company.attachmentssensitive.upload` | 403 |
| upload | (state) | quota and malware scan | 409 `quota_exceeded`, 422 `malware_detected` |
| remove | `reason` | required, trimmed, at most 500 characters | `required`, `too_long` |
| remove | `If-Match` | required revision | 428 `precondition_required` |
| remove | (state) | attachment must exist, not already removed; a sensitive file needs the sensitive permission | 404 `attachment_not_found`, 409 `already_removed`, 403 `forbidden` |
| download | (state) | removed is not found; quarantined or integrity-failed files are refused | 409 `attachment_quarantined`, `file_unavailable`, `integrity_failure` |

Not re-verified: the file-name sanitiser's exact length limit and the multipart parsing limits.

## Notes
- Attachment body: `id,subjectKind,subjectId,fileName,contentType,sizeBytes,sha256 (null when sensitive),isSensitive,revision,createdAtUtc` (`:52-55`).
- Quota, rescan and release-approval service methods exist (`AttachmentService.cs:733-756`) but have no route in this group; they are not documented as routes.
- Malware scanning mode is configuration-dependent; what a deployment does with scanning off is NOT DETERMINABLE here beyond the `X-Hasm-Malware-Scan` marker.
- Rows for which the exact success code was not read say so in the table.

## Sources
- `src/backend/Hasm.Api/Company/AttachmentEndpoints.cs:27-243`
- `src/backend/Hasm.Infrastructure/Attachments/AttachmentService.cs:659-756`
- `src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs:373-377`
