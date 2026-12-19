# Cash vouchers (`/api/v1/company/cash-vouchers`)

Status: WIRED for create, read, update, submit and cancel; GATED for `approve` and `reverse` (`src/backend/Hasm.Api/Company/CashVoucherEndpoints.cs:21-24`: they answer `409 cash_posting_not_enabled` until the D-214 reviews are recorded). Shared behaviour: [CONVENTIONS](../CONVENTIONS.md). Authorization is by BRANCH; a voucher of another branch answers like an unknown id.

## Routes
| METHOD | Path | Permission and scope | Success | Errors | Notes |
|---|---|---|---|---|---|
| GET | /api/v1/company/cash-vouchers | `company.cashvouchers.view` (company or branch grants) | 200 `{vouchers[],total,offset,limit}` | 400 invalid_request, 403 | query `status(draft\|submitted\|cancelled),kind,cashAccountId,branchId,limit(default 50),offset` (`CashVoucherEndpoints.cs:77-87`; service `CashVoucherManagementService.cs:46-48`) |
| POST | /api/v1/company/cash-vouchers | `company.cashvouchers.create` (voucher branch) | 201 voucher + ETag + Location; 200 with `replayed=true` for a repeated idempotency key | 400, 403, 409 | body limit 512 KiB (`:29`, `:92-98`; service `:57-61`) |
| GET | /api/v1/company/cash-vouchers/{id} | `company.cashvouchers.view` (voucher branch) | 200 voucher + ETag | 403, 404 | `:89-90`; service `:29-31` |
| PUT | /api/v1/company/cash-vouchers/{id} | `company.cashvouchers.update` | 200 voucher + ETag | 400, 403, 404, 409, 412, 428 | `If-Match` (`:100-101`; service `:66-67`) |
| POST | /api/v1/company/cash-vouchers/{id}/submit | `company.cashvouchers.submit` | 200 voucher + ETag | 403, 404, 409, 412, 428 | `:102-103`; service `:69-70` |
| POST | /api/v1/company/cash-vouchers/{id}/cancel | `company.cashvouchers.cancel` | 200 voucher + ETag | 403, 404, 409, 412, 428 | body `{reason}` (`:104-105`; service `:72-73`) |
| POST | /api/v1/company/cash-vouchers/{id}/approve | `company.cashvouchers.approve` | 409 cash_posting_not_enabled while posting is not enabled | 403, 404, 409 cash_posting_not_enabled, 412, 428 | GATED (`:107-108`; service `:76`, `:87-88`, `:98`) |
| POST | /api/v1/company/cash-vouchers/{id}/reverse | `company.cashvouchers.reverse` (and `company.journalsoftclosed.post` is consulted for Soft Closed periods) | 409 cash_posting_not_enabled while posting is not enabled | 403, 404, 409 cash_posting_not_enabled, 412, 428 | GATED; body `{reason,reversalDate}` (`:109-110`; service `:79`, `:100`) |

## Request fields (create POST and update PUT; record `CashVoucherInput`, `CashVoucherModel.cs:36`; checks in `CashVoucherService.cs`)
Violations answer `400 validation_failed` with `fields[{field,code}]`; an absent body gives `input` `required` (`:317`, `:399`).

| Field | Type | Create | Update | Limits and codes |
|---|---|---|---|---|
| `kind` | string `receipt` or `payment` (case-insensitive) | required (`required`; other text `invalid_value`, `:320`) | optional; a different kind gives `kind_immutable` (`:405`) | - |
| `cashAccountId` | GUID | required (empty GUID also `required`, `:321`) | optional; a different value gives `cash_account_immutable` (`:406`) | must exist and be visible to the caller's branch (`cash_account_not_found`), active (`cash_account_inactive`), in the base currency (`cash_account_currency_not_base`) and its branch active (`branch_inactive`) (`:245-255`) |
| `voucherDate` | date `yyyy-MM-dd` | required | required | 2000-01-01 to 2100-12-31 (`out_of_range`, `:201-202`) |
| `partyId` | GUID | optional | optional | an unknown party gives `partyId` `party_not_found` (`:78`) |
| `reference` | string | optional | optional | trimmed; at most 100 characters, no control characters (`reference_invalid`) |
| `note` | string | optional | optional | at most 500 characters, no control characters (`note_invalid`) |
| `idempotencyKey` | string | required, `^[A-Za-z0-9._:-]{8,64}$` (`idempotency_key_invalid`, `:323`) | not a rule on update (NOT re-verified) | same key and payload by the same creator replays the original |
| `lines[]` | array of `{accountId, amount, description}` | optional on a draft (submit requires at least one: `lines` `lines_required`, `:429`) | optional | at most 499 lines (`too_many_lines`); a null item gives `lines[n]` `required`; the sum of all amounts at most 999 999 999 999 999 (`total_out_of_range`) |
| `lines[n].accountId` | GUID | required (`lines[n].accountId` `required`) | same | must exist (`account_not_found`), be postable: not a group and active (`account_not_postable`), admit the base currency (`account_currency_not_base`), not be a cash account (`counter_account_is_cash_account`) and not be a control account (`counter_account_is_control_account`) (`:274-278`) |
| `lines[n].amount` | decimal | required | same | greater than 0 and at most 999 999 999 999 999 (`out_of_range`); no more decimals than the base currency minor units (`too_many_decimals`) |
| `lines[n].description` | string | optional | optional | at most 500 characters, no control characters (`description_invalid`) |

The `cancel` body is `{reason}`: 1 to 500 characters without control characters (`reason_required`, `:439`).

## Order of checks
Session and company; `If-Match` syntax (400 `invalid_if_match`) for routes that need a revision (`Run`, `:68-75`); the permission gate and branch lookup in `CashVoucherManagementService`; for approve and reverse the not-enabled refusal is returned when no posting service is registered (`:87-88`, `:98`). NOT DETERMINABLE FROM CODE READ HERE: whether the production composition registers the posting service (the endpoint comment states the gate is closed).

## Body notes
Status values `draft`, `submitted`, `cancelled`; accounting states `not_approved`, `pending`, `posted`, `voided`, `reversal_pending`, `reversed`, `inconsistent` (`:46-52`). Voucher fields include `kind,cashAccountId,branchId,currency,voucherDate,partyId,reference,note,status,total,revision,replayed,approval{...},lines[],events[]` (`:54-66`). Whether `total` and `amount` are JSON strings or numbers is NOT DETERMINABLE here (the view record types decide).

## Not included
No delete, withdraw, reject, number, journal or post route exists (`:22-24`).

## Sources
- `src/backend/Hasm.Api/Company/CashVoucherEndpoints.cs:21-122`
- `src/backend/Hasm.Infrastructure/Cash/CashVoucherManagementService.cs:21-104`
- `src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs:384-390`
