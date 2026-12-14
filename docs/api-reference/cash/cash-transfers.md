# Cash transfers (`/api/v1/company/cash-transfers`)

Status: WIRED for create, read, update, submit and cancel; GATED for `approve` and `reverse` (`src/backend/Hasm.Api/Company/CashTransferEndpoints.cs:20-24`: `409 cash_posting_not_enabled` until the D-214 reviews are recorded). Shared behaviour: [CONVENTIONS](../CONVENTIONS.md). Authorization is by BRANCH.

## Routes
| METHOD | Path | Permission and scope | Success | Errors | Notes |
|---|---|---|---|---|---|
| GET | /api/v1/company/cash-transfers | `company.cashtransfers.view` (company or branch grants) | 200 `{transfers[],total,offset,limit}` | 400 invalid_request, 403 | query `status(draft\|submitted\|cancelled),cashAccountId,branchId,limit(default 50),offset` (`CashTransferEndpoints.cs:75-83`; service `CashTransferManagementService.cs:46-48`) |
| POST | /api/v1/company/cash-transfers | `company.cashtransfers.create` (transfer branch) | 201 transfer + ETag + Location; 200 with `replayed=true` for a repeated key | 400, 403, 409 | action-route limit 16 KiB (`:35`, `:88-94`; service `:57-61`) |
| GET | /api/v1/company/cash-transfers/{id} | `company.cashtransfers.view` (transfer branch) | 200 transfer + ETag | 403, 404 | `:85-86`; service `:29-31` |
| PUT | /api/v1/company/cash-transfers/{id} | `company.cashtransfers.update` | 200 transfer + ETag | 400, 403, 404, 409, 412, 428 | `:96-97`; service `:67` |
| POST | /api/v1/company/cash-transfers/{id}/submit | `company.cashtransfers.submit` | 200 transfer + ETag | 403, 404, 409, 412, 428 | `:98-99`; service `:70` |
| POST | /api/v1/company/cash-transfers/{id}/cancel | `company.cashtransfers.cancel` | 200 transfer + ETag | 403, 404, 409, 412, 428 | body `{reason}` (`:100-101`; service `:73`) |
| POST | /api/v1/company/cash-transfers/{id}/approve | `company.cashtransfers.approve` | 409 cash_posting_not_enabled while posting is not enabled | 403, 404, 409 cash_posting_not_enabled, 412, 428 | GATED (`:103-104`; service `:76`, `:87-88`, `:98`) |
| POST | /api/v1/company/cash-transfers/{id}/reverse | `company.cashtransfers.reverse` | 409 cash_posting_not_enabled while posting is not enabled | 403, 404, 409 cash_posting_not_enabled, 412, 428 | GATED; body `{reason,reversalDate}` (`:105-106`; service `:79`) |

## Notes
Same order of checks, state names and replay semantics as [cash vouchers](cash-vouchers.md). Transfer fields: `id,fromAccountId,toAccountId,branchId,currency,transferDate,amount,reference,note,status,submittedBy,updatedBy,revision,createdBy,createdAtUtc,updatedAtUtc,replayed,approval,events[]` (`:59-64`). No delete, withdraw, reject, number, journal or post route exists (`:22-23`).

## Sources
- `src/backend/Hasm.Api/Company/CashTransferEndpoints.cs:20-117`
- `src/backend/Hasm.Infrastructure/Cash/CashTransferManagementService.cs:21-104`
- `src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs:391-397`
