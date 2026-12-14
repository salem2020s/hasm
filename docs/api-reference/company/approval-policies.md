# Approval policies (`/api/v1/company/approval-policies`)

Status: WIRED. Shared behaviour: [CONVENTIONS](../CONVENTIONS.md). Configurable approval policies (document type, source, branch, base-currency threshold, number of approvers, optional stages). Company from the session only; authorized inside `ApprovalPolicyManagementService`; `If-Match` with the policy revision. Approving a document itself is not part of this group (`src/backend/Hasm.Api/Company/ApprovalPolicyEndpoints.cs:10-13`). Body limit 256 KiB for create/update, the action limit for activate/deactivate (`:16`, `:25-26`). No DELETE route.

## Routes
| METHOD | Path | Permission and scope | Success | Errors | Notes |
|---|---|---|---|---|---|
| GET | /api/v1/company/approval-policies | `company.approvalpolicies.view` (company) | 200 `{policies[],documentTypes,can}` | 403 | `can` = create, update, activate (`:38-56`; service `ApprovalPolicyManagementService.cs:14`) |
| POST | /api/v1/company/approval-policies | `company.approvalpolicies.create` | 201 policy + ETag + Location | 400 or 422 validation, 403, 409 | a stage bound to a role needs an active company role holding the document type's approve permission, else field error `role_cannot_approve` on `stages[i].roleId` (`:65-74`; service `:23-37`) |
| GET | /api/v1/company/approval-policies/{id} | `company.approvalpolicies.view` | 200 policy + ETag | 403, 404 `approval_policy_not_found` | `:58-63`; service `:18-20` |
| PUT | /api/v1/company/approval-policies/{id} | `company.approvalpolicies.update` | 200 policy + ETag | 400, 403, 404, 409, 412, 428 | body `ApprovalPolicyDetailsInput` (`:84`; service `:42-43`) |
| POST | /api/v1/company/approval-policies/{id}/deactivate | `company.approvalpolicies.activate` | 200 policy + ETag | 400 invalid_if_match, 403, 404, 409, 412, 428 | `:86`; service `:47` |
| POST | /api/v1/company/approval-policies/{id}/activate | `company.approvalpolicies.activate` | 200 policy + ETag | 400, 403, 404, 409, 412, 428 | `:88`; service `:50` |

## Notes
- Policy body: `id,docType,source,branchId,minAmount (string, 4 decimals),requiredApprovals,nameAr,nameEn,isActive,revision,createdAtUtc,updatedAtUtc,journalType,rateOverride,softClosed,closingKind,isStaged,stages[{stage,required,roleId}]` (`:29-36`).
- Stage-role permission check: cash voucher uses `company.cashvouchers.approve`, cash transfer uses `company.cashtransfers.approve`, every other type uses `company.journal.approve` (service `:27`).
- What each `source`, `closingKind` or `rateOverride` value means is NOT DESCRIBED here.

## Sources
- `src/backend/Hasm.Api/Company/ApprovalPolicyEndpoints.cs:10-90`
- `src/backend/Hasm.Infrastructure/Ledger/ApprovalPolicyManagementService.cs:14-50`
- `src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs:286-289`
