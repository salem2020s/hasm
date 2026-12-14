# Cash and bank accounts (`/api/v1/company/cash-accounts`)

Status: WIRED (`MapCashAccountEndpoints`, `src/backend/Hasm.Api/Company/CashAccountEndpoints.cs:36-48`). Shared behaviour: [CONVENTIONS](../CONVENTIONS.md). Related contracts: `docs/api-contracts/bank-reconciliation.md`, `docs/api-contracts/cheques-receivables-read.md`. Nothing here posts to the ledger (`:26-29`). Authorization is by BRANCH; an account of an unheld branch answers like an unknown id (`CashAccountManagementService.cs:39`).

## Routes
| METHOD | Path | Permission and scope | Success | Errors | Notes |
|---|---|---|---|---|---|
| GET | /api/v1/company/cash-accounts | `company.cashaccounts.view` (rows filtered to branches where held) | 200 `{accounts[],branches[],can{create,update,activate,revealNumber}}` | 403 | query `kind(bank\|cashbox),branchId,active`; `can.*` are branch-id sets (UI hints only) (`:58-78`; service `:21-23`) |
| POST | /api/v1/company/cash-accounts | `company.cashaccounts.create` (the account's branch) | 201 account body, ETag, Location | 400, 403, 409 cash_account_code_taken, 409 gl_account_already_bound | body 16 KiB (`:87-93`, `:147-156`; service `:45-47`; conflicts `CashAccountService.cs:370-371`) |
| GET | /api/v1/company/cash-accounts/{id} | `company.cashaccounts.view` (account branch) | 200 account body + ETag | 403, 404 | `:80-85` |
| PUT | /api/v1/company/cash-accounts/{id} | `company.cashaccounts.update` (account branch and target branch) | 200 account body + ETag | 400, 403, 404, 409, 412, 428 | `If-Match` (`:95-101`; service `:54-58`) |
| POST | /api/v1/company/cash-accounts/{id}/deactivate | `company.cashaccounts.activate` (account branch) | 200 account body + ETag | 403, 404, 409, 412, 428 | `:103-109` |
| POST | /api/v1/company/cash-accounts/{id}/activate | `company.cashaccounts.activate` (account branch) | 200 account body + ETag | 403, 404, 409, 412, 428 | `:111-117`; service `:70-72` |
| GET | /api/v1/company/cash-accounts/{id}/account-number | `company.cashaccountssensitive.view` and `company.cashaccounts.view` (account branch) | 200 `{accountNumber}` with `Cache-Control: no-store` | 403, 404 | privileged reveal; every call is audited; the number appears in no other response (`:137-145`; service `:81-87`) |
| GET | /api/v1/company/cash-accounts/gl-candidates | `company.cashaccounts.create` or `company.cashaccounts.update` | 200 `{accounts[]{id,code,nameAr,nameEn},total}` | 400 invalid_request, 403 | query `search` (at most 100 chars), `limit` (default 50) (`:127-135`; service `:30`) |
| POST | /api/v1/company/cash-accounts/maintenance/rewrap | `company.cashaccounts.update` at COMPANY scope | 200 `{rewrapped,skipped,failed}` | 403 | re-wraps stored account numbers under the current master key; idempotent, fail-closed (`:119-125`; service `:76-77`) |

## Order of checks
Session and company; `If-Match` syntax on changing routes (400 `invalid_if_match`); then the service: the caller must hold the permission somewhere (`403`), then the resource is looked up and checked against the permission on the account's branch (`404` like unknown id).

## Account body (`Body`, `:50-56`)
`id,kind(bank|cashbox),code,nameAr,nameEn,branchId,accountId,currency,bankName,bankBranchName,account{id,code,nameAr,nameEn},accountNumberMasked,hasAccountNumber,isActive,revision,createdAtUtc,updatedAtUtc`. The full account number is never part of a list or detail body (`:28-29`).

## Not included
Cash movement report: `GET /api/v1/company/reports/cash-movement` is documented in [ledger reports](../ledger/reports.md).

## Sources
- `src/backend/Hasm.Api/Company/CashAccountEndpoints.cs:26-157`
- `src/backend/Hasm.Infrastructure/Cash/CashAccountManagementService.cs:21-87`
- `src/backend/Hasm.Infrastructure/Cash/CashAccountService.cs:370-371`
- `src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs:379-383`
