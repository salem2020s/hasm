# LW-BATCH1 STATE

BASE-SHA: c0f0b6facb042c3aa3a07bd2d130217794754334
LOCAL-COMMIT: see `git log` (latest wip(LW-M15/B-impl) commit)
LAST-VALIDATED-HEAD: none (nothing compiled or run yet: NuGet packages not restored, see NEEDS N-1)
DELIVERY-READY: none
PUSH-REQUEST: local/LW-BATCH1 HEAD (owner: /finish then push; the guard refused multi-line commit messages, so PUSH-REQUEST lines live here, not in commit bodies)
REMOTE-VERIFIED: none
FRONTEND-VALIDATION-REQUEST: none

## Milestones
| id | status | current step | notes |
|---|---|---|---|
| LW-M15 | IN-PROGRESS | M-B done in source (ledger: accounts, journal, fiscal, reports, statements, rates-and-numbering); next M-C cash | tests written, NOT compiled/run |
| LW-M16..M29 | NOT-STARTED | - | - |

## UNLOCKS
(none)

## Continuation
1. Owner: `/run dotnet restore src/backend/Hasm.slnx` (NEEDS N-1), then Local runs `dotnet build tests/integration/Hasm.Api.Tests --no-restore -c Release` and the Lw15 filters, fixes any failing doc row.
2. Local: continue M-C (cash: CashAccountEndpoints, CashVoucherEndpoints, CashTransferEndpoints), M-D .. M-H, M-I CLI, M-J catalogs. One file per group under docs/api-reference/<module>/.
Note: route-table rows are machine checked: exactly 6 cells, upper-case method, permission codes in backticks must exist in PermissionCatalog.Default.
