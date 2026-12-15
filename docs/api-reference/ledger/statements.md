# Financial statements and statement mapping (`/api/v1/company/statements`)

Status: WIRED (`MapFinancialStatementEndpoints`, `src/backend/Hasm.Api/Company/FinancialStatementEndpoints.cs:27-35`). Shared behaviour: [CONVENTIONS](../CONVENTIONS.md). Existing contract: none for this group. Statements are computed from posted ledger data with the company's versioned classification; branch and cost-centre restricted by the caller's grants; the classification is company-wide (`:10-13`).

## Routes
| METHOD | Path | Permission and scope | Success | Errors | Notes |
|---|---|---|---|---|---|
| GET | /api/v1/company/statements/mapping | `company.statementmapping.view` (company) | 200 `{version,sections[],entries[],accounts[]}` + ETag (version number) | 403 | query `version`; `:91-106`; service `FinancialStatements.cs:127-129` |
| GET | /api/v1/company/statements/mapping/versions | `company.statementmapping.view` (company) | 200 `{versions[]}` | 403 | `:78-83`; service `:124-125` |
| GET | /api/v1/company/statements/mapping/suggestion | `company.statementmapping.view` (company) | 200 `{entries[]{accountId,section}}` | 403 | template suggestion, nothing saved (`:108-113`; service `:136-137`) |
| PUT | /api/v1/company/statements/mapping | `company.statementmapping.configure` (company) | 200 `{version,entries[]}` + ETag | 400 invalid_if_match, 403, 409, 412, 428 | body limit 2 MiB; `If-Match` carries the expected version number (`:33`, `:115-122`; service `:139-140`) |
| GET | /api/v1/company/statements/{kind} | `company.financialstatements.view` (branch or cost-centre scope); `company.financialstatements.export` when `format` is not json | 200 statement JSON, or a file | 404 report_not_found, 400 invalid_comparison, 400 invalid_range, 403, 429 | `kind` is `profit-and-loss`, `balance-sheet` or `trading-account` (`:41-45`, `:50-76`; service `:84-86`) |

## Order of checks
Session and company; for `{kind}`: kind (`404 report_not_found`), comparison (`400 invalid_comparison`), range presence (`400 invalid_range`, at least one of from/to/fiscalYearId/fiscalPeriodId), then the permission and scope in the service (`FinancialStatements.cs:84-86`). The literal mapping routes take precedence over `{kind}` by route specificity: NOT DETERMINABLE FROM THE CODE BEYOND the framework's routing rules.

## Query parameters of `{kind}`
`from,to,fiscalYearId,fiscalPeriodId,comparison(none|previous_period|previous_year),branchId,costCenterId,mappingVersion,format,columns,lang` (`:50`). Export uses the shared export path described in [reports](reports.md) (429 admission refusals).

## Body notes
Statement body: `kind,applicable,notApplicableReason,complete,asOf,baseCurrency,hasComparative,mapping,period,issues[],checks[],lines[]` (`:63-75`). Amounts are 4-decimal strings (`:37`). A statement that does not apply reports `applicable=false` with a reason rather than zero values (`:65`).

## Request fields (mapping PUT only; record `StatementMappingInput`, `StatementMapping.cs:19-20`, `SaveAsync`, `:118-181`; errors answer `400 validation_failed` with `fields[{field,code}]`)
Every save is a COMPLETE mapping stored as a new immutable version. `If-Match` is the version number the caller last saw (0 when none): absent gives `428 precondition_required`; a newer saved version gives `412 mapping_version_conflict`; a mapping with the same content hash as the current one creates no new version and no audit event (`:159`).

| Field | Rule and codes |
|---|---|
| `entries[]` | required (`required`, `:121`; an empty array is accepted by this check) |
| `entries[i].accountId` | required (`required`; the empty GUID too); no repeat (`duplicate_account`); the account must exist (`account_not_found`) |
| `entries[i].section` | must be a known statement section (`invalid_value`); the section must be allowed for the account's type (`section_not_allowed`, `StatementSections.Allows`) |
| `note` | optional; trimmed; at most 500 characters (`too_long`) |
| `source` | optional, default manual; `manual` or `template` (`invalid_value`) |

The GET routes take only query parameters (table above). `GET {kind}` query values are validated before the permission check (`invalid_comparison`, `invalid_range`); the maximum range is the same as in [reports](reports.md).

## Not included
Accounting classification rules (the section catalog is returned by `GET mapping` as `sections[]`; their accounting meaning is not described here).

## Sources
- `src/backend/Hasm.Api/Company/FinancialStatementEndpoints.cs:27-122`
- `src/backend/Hasm.Infrastructure/Reporting/FinancialStatements.cs:77-140`
- `src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs:303-306`
