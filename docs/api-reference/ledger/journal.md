# Journal entries and ledger settings (`/api/v1/company/journal`, `/api/v1/company/ledger-settings`)

Status: WIRED (`MapJournalEndpoints`, `src/backend/Hasm.Api/Company/JournalEndpoints.cs:19-36`). Shared behaviour: [CONVENTIONS](../CONVENTIONS.md). Existing contract: none for these groups. The posting routes are present and mapped; whether the production composition accepts posting beyond the journal itself (D-214 sources) is outside this group.

## Routes
| METHOD | Path | Permission and scope | Success | Errors | Notes |
|---|---|---|---|---|---|
| GET | /api/v1/company/journal | `company.journal.view` (branch or company; branch grants filter the rows) | 200 `{entries[],total,offset,limit,can{...}}` | 400 invalid_status, 403 | query `status,from,to,branchId,q,limit,offset`; default limit 100 (`JournalEndpoints.cs:85-107`) |
| GET | /api/v1/company/journal/cost-centers | `company.journal.view`, `company.journal.create` or `company.journal.update` (any) | 200 `{costCenters[]}` | 403 | allocatable cost centres (`:76-83`; service `JournalManagementService.cs:109-112`) |
| POST | /api/v1/company/journal | `company.journal.create` (every branch the entry touches) | 201 entry body, `ETag`, `Location` | 400 validation, 403, 409 | body limit 512 KiB (`:17`, `:116-125`) |
| GET | /api/v1/company/journal/{id} | `company.journal.view` (every branch touched) | 200 entry body + ETag | 403, 404 journal_entry_not_found | `:109-114`; NotFound only reported to callers who could see entries |
| PUT | /api/v1/company/journal/{id} | `company.journal.update` | 200 entry body + ETag | 400, 403, 404, 409, 412, 428 | `If-Match` (`:135`) |
| POST | /api/v1/company/journal/{id}/submit | `company.journal.submit` | 200 entry body + ETag | 403, 404, 409, 412, 428 | no body, 16 KiB (`:136`) |
| POST | /api/v1/company/journal/{id}/withdraw | `company.journal.submit` | 200 entry body + ETag | 403, 404, 409, 412, 428 | `:137`; service uses submit permission (`JournalManagementService.cs:156-158`) |
| POST | /api/v1/company/journal/{id}/cancel | `company.journal.update` | 200 entry body + ETag | 403, 404, 409, 412, 428 | `:138`; service `:162-164` |
| POST | /api/v1/company/journal/{id}/decision | `company.journal.approve` | 200 entry body + ETag | 400, 403, 404, 409, 412, 428 | body `ApprovalDecisionInput` (`:139`; service `:169-171`) |
| POST | /api/v1/company/journal/{id}/post | `company.journal.post`; also `company.journalsoftclosed.post` when the period is Soft Closed | 200 entry body + ETag | 403, 404, 409, 412, 428 | `:140`; service `:199-211` |
| POST | /api/v1/company/journal/{id}/reverse | `company.journal.reverse` | 200 entry body + ETag | 400, 403, 404, 409, 412, 428 | body `ReversalInput` (`:141`; service `:236-238`) |
| GET | /api/v1/company/ledger-settings | `company.ledgersettings.view` (company) | 200 `{roundingAccountId,revision,configured}` + ETag | 403 | `:145-150`; service `LedgerSettingsService.cs:100` |
| PUT | /api/v1/company/ledger-settings | `company.ledgersettings.configure` (company) | 200 settings + ETag | 400 invalid_if_match, 403, 412, 428 | body limit 512 KiB (`:35`, `:152-158`); service `:103` |

## Request fields (create POST and update PUT; records `JournalInput`, `JournalLineInput`, `JournalModel.cs:42-44`; checks in `JournalService.cs:533-670`; errors answer `400 validation_failed` with `fields[{field,code}]`)
| Field | Rule and codes |
|---|---|
| `entryDate` | required (`required`); 2000-01-01 to 2100-12-31 (`out_of_range`) |
| `description` | optional; trimmed, NFC; at most 500 characters (`too_long`) |
| `branchId` | required (`required`); must exist (`branch_not_found`) and be active (`branch_inactive`) |
| `adjustsId` | optional GUID of an entry the new one adjusts; an unknown one gives `adjustsId` `entry_not_found` (`:240`) |
| `lines[]` | required and not empty (`required`); at most 500 (`too_many`) |
| `lines[i].accountId` | required (`required`); must exist (`account_not_found`) and be a postable account: active and not a group (`account_not_postable`) |
| `lines[i].currency` | optional, default the base currency; upper-cased; must be enabled (`currency_not_enabled`) with defined minor units (`currency_minor_units_undefined`); a base-only account refuses another currency and a specific-currency account refuses a different one (`currency_policy_violation`) |
| `lines[i].debit`, `lines[i].credit` | exactly one positive: both or neither gives `credit` `debit_and_credit` or `debit` `amount_required`; negative gives `must_not_be_negative`; at most 999 999 999 999 999 (`out_of_range`); no more decimals than the line currency minor units (`too_many_decimals`); a base amount that rounds to zero gives `base_amount_rounds_to_zero` |
| `lines[i].branchId` | optional (default the entry branch); `branch_not_found`, `branch_inactive` |
| `lines[i].rateOverride`, `lines[i].rateOverrideReason` | only for a non-base currency (`not_allowed_for_base_currency` otherwise) and only for a caller holding the rate-override permission (otherwise `403 rate_override_forbidden`); the reason is required, 5 to 200 characters (`required`, `too_long`); the override must be a valid rate (`out_of_range` for non-positive or too large, else the shared rate codes). Without an override the effective rate of the entry date is used (`rate_missing` when none) |
| `lines[i].allocations[]` | cost-centre allocations; at most 50 per line (`too_many`); a line uses percentages or amounts, never both (`percent_and_amount_mixed`); percentages total exactly 100. The remaining allocation rules (leaf, active, distinct centres, amount totals, cost-centre policy) were NOT re-read here |

### Other bodies
- Decision POST `{approve,comment}` (`ApprovalDecisionInput`, `:359-362`): `approve` required (`required`); a rejection needs a `comment` (`required`); at most 500 characters (`too_long`).
- Reverse POST `{entryDate,description}` (`ReversalInput`, `:519-525`): `entryDate` required (`required`), `description` at most 500 characters; `If-Match` required (`428 precondition_required`). An entry owned by a cash voucher cannot be reversed here (`VoucherOwnedEntryProtection`).
- Ledger settings PUT `{roundingAccountId}` (`LedgerSettingsInput`): the body must be present (`body` `required`, `TryNormalizeSettings`); the rounding-account rules are in `LedgerSettingsService` and were NOT re-read here.

## Order of checks
Session and company; for `Run` routes the `If-Match` syntax (`400 invalid_if_match`, `JournalEndpoints.cs:131`); then the entry is loaded and the permission is evaluated against every branch the entry touches (`JournalManagementService.cs:74-80`). The list route refuses an unknown `status` with `400 invalid_status` before any permission check (`:89`).

## Body notes
- Amounts are exact decimal strings with 4 decimals (`M`, `:38`); rates are strings with 10 decimals (`:61`); dates `yyyy-MM-dd` (`:39`).
- Entry statuses: `draft`, `pending_approval`, `approved`, `posted`, `reversed`, `cancelled` (`:41-45`).
- Entry body fields: `entry{...}`, `balanced`, `baseDebitTotal`, `baseCreditTotal`, `requiredApprovals`, `lines[]`, `approvals[]`, `plan[]`, `events[]` (`:55-68`).
- The list returns `can{create,approve,post,reverse,rateOverride,postInSoftClosed}` computed from effective permissions (`:97-105`).

## Not included
Automatic journal creation (`CreateAutomaticAsync`, `JournalManagementService.cs:133`) has no route in this group. Period close and fiscal closing are documented in [fiscal](fiscal.md).

## Sources
- `src/backend/Hasm.Api/Company/JournalEndpoints.cs:17-158`
- `src/backend/Hasm.Infrastructure/Ledger/JournalManagementService.cs:71-238`
- `src/backend/Hasm.Infrastructure/Ledger/LedgerSettingsService.cs:100-103`
- `src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs:290-298`
