# Inter-branch clearing balance report (Phase 3.22, LW-M13 M-C)

Status: endpoint and read service authored by LW-M13, NOT wired in `Program.cs` until Cloud calls `AddHasmInterBranch()` and `MapInterBranchEndpoints()`.

**REPORT ONLY.** It reads posted journal lines and writes nothing: no posting (D-214), no mapping stored, no default accounts. Which accounts are the inter-branch clearing accounts (the AR-35 mapping and its approver, owner item **P11**) is an OPEN owner question: this endpoint assumes nothing, never guesses an account, and works only on the accounts the CALLER names.

## Route
`GET /api/v1/company/inter-branch/clearing-balance?from=YYYY-MM-DD&to=YYYY-MM-DD&accountIds=<guid>&accountIds=<guid>`

- Session company only. Permission `company.ledgerreports.view` (branch scoped; company, branch or cost-centre grants are all accepted) judged BEFORE the query: no permission = `403 forbidden`.
- `from`, `to`: required single ISO dates; the range rules of the ledger reports apply (`to` before `from` or an over-long range = `400` field `to` code `invalid_range`). The range is the MOVEMENT by entry date, both ends inclusive; it is not an opening balance carried forward: to see the cumulative clearing position, start `from` at the first day of the ledger.
- `accountIds`: 1 to 20 distinct canonical guids (repeat the key). Each must be an existing, ACTIVE account of the company, otherwise `400 validation_failed` field `accountIds` with code `account_not_found` (unknown, inactive, empty or another company's id: indistinguishable), `too_many` (more than 20), `duplicate`, `required`, or `invalid` (not a canonical guid). One bad id refuses the whole request.
- Any other query key (including `companyId`, `branchId`) = `400` field `query`. Nothing is dropped.
- `Cache-Control: no-store`.

## Which lines count
Exactly the lines the ledger reports use (`LedgerReportService` lines query): lines of POSTED and REVERSED entries (a reversal is itself a posted entry that nets the original out, so nothing is counted twice), never drafts or submitted/approved-but-unposted entries, year-end carry-forward entries excluded, the viewer's branch restriction applied inside the query. Amounts are in the currency of the line (original currency), never converted; currencies are kept separate.

## Response 200
```
{ "from": "2026-01-01", "to": "2026-12-31", "partialScope": false,
  "accounts": [ { "accountId": "...", "currency": "JOD", "total": "0.0000", "netsToZero": true,
                  "byBranch": [ { "branchId": "...", "net": "-100.0000" }, { "branchId": "...", "net": "100.0000" } ] } ],
  "noActivityAccounts": [ "..." ] }
```
- `net` = debit minus credit per branch; `total` = sum across the branches the caller may see. Decimals are exact strings with 4 places. A non-zero total is shown, never adjusted.
- Order: account id, then currency (ordinal); branches by id.
- `noActivityAccounts`: requested accounts with no posted line in the range (no currency can be named for them; never invented as zero).
- **Partial scope:** when the caller's grants cover only some branches (or cost centres), `partialScope` is `true` and `netsToZero` is `null` (NOT asserted either way): the cross-branch total is not computable from a partial view. `byBranch` names the branches that appear in the lines the caller may see. For a viewer with cost-centre-only grants this can include branch ids of lines of other branches whose allocation share falls in the grant (the shared ledger lines query counts the in-grant share; same behaviour as the existing ledger reports). A company-wide holder gets `partialScope: false` and `netsToZero` per account and currency.

## Errors
401 `unauthenticated`, 409 `company_not_selected`, 403 `forbidden`, 400 `validation_failed` (fields as above), 405 for any method other than GET.

## Evidence/limits
One repeatable-read, read-only transaction (PostgreSQL refuses any write in it). Report only: no confirmation, no resolution, no export, no journal creation.
