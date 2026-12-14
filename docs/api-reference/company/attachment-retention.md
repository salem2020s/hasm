# Attachment retention (`/api/v1/company/attachment-retention`)

Status: WIRED, preview only. The retention POLICY (versions), LEGAL HOLDS and a read-only eligibility PREVIEW for removed attachments. NOTHING here deletes anything. While the retention basis (D-109) is owner-pending every preview item answers `retention_basis_pending` (`src/backend/Hasm.Api/Company/AttachmentRetentionEndpoints.cs:9-14`). Shared behaviour: [CONVENTIONS](../CONVENTIONS.md). Permissions are checked inside `AttachmentRetentionManagementService` (`AttachmentRetentionService.cs:329-371`). Changes use `If-Match` with the revision. Author and approver, and placer and releaser, must differ (enforced by the service and PostgreSQL). Body limits: 64 KiB for create bodies, the action limit for approve/revoke/release (`:17`, `:27-31`). No DELETE route.

## Routes
| METHOD | Path | Permission and scope | Success | Errors | Notes |
|---|---|---|---|---|---|
| GET | /api/v1/company/attachment-retention/capabilities | none beyond the session (own flags) | 200 `{view,configure,hold,approve,execute,basisConfirmed}` | | `:59-65`; service `:329` |
| GET | /api/v1/company/attachment-retention/policies | `company.attachmentretention.view` (company) | 200 `{policies[]}` | 403 | `:67-72`; service `:337` |
| POST | /api/v1/company/attachment-retention/policies | `company.attachmentretention.configure` | 201 policy + ETag + Location | 400, 403, 409 | body `RetentionPolicyInput` (fields NOT RE-VERIFIED); Location `.../policies/{id}` (`:74-80`; service `:345`) |
| POST | /api/v1/company/attachment-retention/policies/{id}/approve | `company.attachmentretention.approve` | 200 policy + ETag | 400 invalid_if_match, 403, 404, 409, 412, 428 | body `{shorteningAcknowledgement}`; revision in `If-Match` (`:82-88`; service `:348`) |
| POST | /api/v1/company/attachment-retention/policies/{id}/revoke | `company.attachmentretention.approve` | 200 policy + ETag | 400, 403, 404, 409, 412, 428 | body `{reason}` (`:90-96`; service `:364`) |
| GET | /api/v1/company/attachment-retention/holds | `company.attachmentretention.view` | 200 `{holds[]}` | 403 | query `includeReleased` (`:98-103`; service `:339`) |
| POST | /api/v1/company/attachment-retention/holds | `company.attachmentretention.hold` | 201 hold + ETag + Location | 400, 403, 409 | body `LegalHoldInput` (fields NOT RE-VERIFIED) (`:105-111`; service `:367`) |
| POST | /api/v1/company/attachment-retention/holds/{id}/release | `company.attachmentretention.approve` | 200 hold + ETag | 400, 403, 404, 409, 412, 428 | body `{reason}` (`:113-119`; service `:370`) |
| GET | /api/v1/company/attachment-retention/preview | `company.attachmentretention.view` | 200 `{total,basisConfirmed,reasonCounts,items[]}` | 400 invalid_request naming the field, 403 | query `offset,limit` (strict paging), `subjectKind`, `subjectId` (needs a kind); filter errors `subject_kind_invalid`, `required`, `invalid_value` (`:121-154`; service `:342`) |

## Notes
- `company.attachmentretention.execute` is only reported in `capabilities`; no route in this group uses it.
- Policy body fields: `id,version,status,effectiveFrom,shortensAnyPeriod,shorteningAcknowledgement,note,draftedBy,draftedAtUtc,approvedBy,approvedAtUtc,revokedBy,revokedAtUtc,revokeReason,endedAtUtc,revision,rules[{subjectKind,sensitivity,months,indefinite}]`; hold body fields `id,scope,subjectKind,subjectId,attachmentId,reason,reference,placedBy,placedAtUtc,releasedBy,releasedAtUtc,releaseReason,isActive,revision` (`:46-57`). `status` and `scope` are numbers; their meanings are NOT DESCRIBED here.
- The retention legal basis is an owner decision that is still pending; this document does not state any retention period.

## Sources
- `src/backend/Hasm.Api/Company/AttachmentRetentionEndpoints.cs:9-155`
- `src/backend/Hasm.Infrastructure/Attachments/AttachmentRetentionService.cs:329-371`
- `src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs:416-420`
