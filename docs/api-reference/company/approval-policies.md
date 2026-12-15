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
- Separation of duties is NOT configurable: an approver is never the creator or submitter of the document (`ApprovalModel.cs:15`). `source` selects which documents a policy covers: `manual`, `automatic` or `any` (`:8-11`, `:69-79`). `journalType`, `rateOverride`, `softClosed` and `closingKind` are optional RISK CONDITIONS (null or empty or `any` means no condition): `journalType` `normal`, `reversal` or `adjusting`; `closingKind` `closing` (year-end closing entries and their reversals) or `opening` (opening-balance entries and their reversals); `rateOverride` true for a manual exchange-rate override; `softClosed` for a soft-closed period (`:100-125`).

## Request fields (records and validator in `src/backend/Hasm.Infrastructure/Ledger/ApprovalModel.cs:35-220`)
Field errors are `{field,code}` pairs (stage errors use the field `stages[i].required`, `i` counting from 0). A missing body gives `body` `required`. Create uses `ApprovalPolicyInput`; update uses `ApprovalPolicyDetailsInput` (the same fields WITHOUT `docType`, which never changes).

| Field | Type | Rule and code |
|---|---|---|
| `docType` (create only) | string | required (`required`); lower-cased; `^[a-z][a-z_]{0,39}$` AND a type that uses approval policies, uses single-step policies, or is a registered commercial type; otherwise `unknown_document_type` (`:155-159`) |
| `source` | string | required (`required`); `manual`, `automatic` or `any`, case-insensitive (`invalid_value`) |
| `branchId` | GUID, optional | null = every branch |
| `minAmount` | decimal | required (`required`); not negative (`must_not_be_negative`); at most 9 999 999 999 999 999 (`out_of_range`); at most 4 decimals (`too_many_decimals`); BASE-currency amount threshold |
| `requiredApprovals` | integer | required (`required`) unless stages are given (then it is ignored and stored as 1; a staged policy's total is the sum of its stages); 1 to 5 (`out_of_range`) |
| `nameAr`, `nameEn` | string | at least one required (both report `name_required`); at most 200 characters each (`too_long`) |
| `journalType` | string, optional | `normal`, `reversal`, `adjusting`, empty or `any` (`invalid_value`) |
| `closingKind` | string, optional | `closing`, `opening`, empty or `any` (`invalid_value`) |
| `rateOverride`, `softClosed` | boolean, optional | risk conditions |
| `stages` | array, optional | each `{required, roleId}`: `required` integer 1 to 1000 distinct approvers (`required` when absent, `out_of_range`); `roleId` optional GUID (an empty GUID counts as none); stages complete strictly in order; any number of stages |

Cross-field rules:
- A policy of a REGISTERED COMMERCIAL document type carries none of the journal-only conditions: `journalType`, `rateOverride`, `softClosed` and `closingKind` each answer `not_applicable` (`:178-184`; create only).
- Cash voucher and cash transfer policies decide the SINGLE approval step (PA-5, D-545): more than one stage or a total other than 1 gives `single_step_only` on `stages` (or on `requiredApprovals` when there are no stages); an `automatic` source gives `source` `not_applicable` (`:171-175`; create only).
- A stage bound to a role needs an active company role that holds the document type's approve permission, else `role_cannot_approve` on `stages[i].roleId` (service, see the routes table).

## Sources
- `src/backend/Hasm.Api/Company/ApprovalPolicyEndpoints.cs:10-90`
- `src/backend/Hasm.Infrastructure/Ledger/ApprovalPolicyManagementService.cs:14-50`
- `src/backend/Hasm.Infrastructure/Ledger/ApprovalModel.cs:7-220`
- `src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs:286-289`
