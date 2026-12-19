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

## Request fields (create POST and update PUT; record `CashTransferInput`, `CashTransferModel.cs:30`; checks in `CashTransferService.cs`)
Violations answer `400 validation_failed` with `fields[{field,code}]`. The whole body being absent gives `input` `required` (`:237`, `:318`).

| Field | Type | Create | Update | Limits and codes |
|---|---|---|---|---|
| `fromAccountId`, `toAccountId` | GUID (cash or bank account) | required (empty GUID also `required`, `:239-240`) | optional; a value different from the stored one gives `cash_account_immutable` (`:325-326`) | `toAccountId` equal to the source gives `same_account` (`:241`, `:186`); each account must exist and be visible to the caller's branch (`cash_account_not_found`), active (`cash_account_inactive`) and in the base currency (`cash_account_currency_not_base`) (`:196-203`); the two accounts must share one branch (`toAccountId` `branch_mismatch`, `:204`); the branch must be active (`fromAccountId` `branch_inactive`, `:209`) |
| `transferDate` | date `yyyy-MM-dd` | required | required | between 2000-01-01 and 2100-12-31 (`out_of_range`, `:161-162`) |
| `amount` | decimal | required | required | greater than 0 and at most 999 999 999 999 999 (`out_of_range`); no more decimals than the base currency minor units (`too_many_decimals`, `CashTransferRules.AmountError`, `:211`) |
| `reference` | string | optional | optional | trimmed, empty becomes absent; at most 100 characters, no control characters (`reference_invalid`, `:165`) |
| `note` | string | optional | optional | at most 500 characters, no control characters (`note_invalid`, `:166`) |
| `idempotencyKey` | string | required, matches `^[A-Za-z0-9._:-]{8,64}$` (`idempotency_key_invalid`, `:242-243`) | not read as a rule (NOT re-verified for update) | the same key and payload by the same creator returns the original with `replayed=true`; a different payload under the same key is refused (`:231`, `:272-274`) |

Currency is not a request field: it is the base currency of the accounts (`cash_account_currency_not_base` otherwise) and is returned in the transfer. A transfer needs a branch-scoped grant for the accounts' branch. The `cancel` body is `{reason}`: 1 to 500 characters without control characters (`reason_required`, `:356`); the `reverse` body adds `reversalDate` but that route stays gated.

## Notes
Same order of checks, state names and replay semantics as [cash vouchers](cash-vouchers.md). Transfer fields: `id,fromAccountId,toAccountId,branchId,currency,transferDate,amount,reference,note,status,submittedBy,updatedBy,revision,createdBy,createdAtUtc,updatedAtUtc,replayed,approval,events[]` (`:59-64`). No delete, withdraw, reject, number, journal or post route exists (`:22-23`).

## Sources
- `src/backend/Hasm.Api/Company/CashTransferEndpoints.cs:20-117`
- `src/backend/Hasm.Infrastructure/Cash/CashTransferManagementService.cs:21-104`
- `src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs:391-397`
