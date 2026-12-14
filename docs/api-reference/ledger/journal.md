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
