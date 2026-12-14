# LW-BATCH1 STATE

BASE-SHA: c0f0b6facb042c3aa3a07bd2d130217794754334
LOCAL-COMMIT: 935bf50bf (wip(LW-M15/D-impl): inventory reference stock posting and adjustments)
LAST-VALIDATED-HEAD: none (nothing compiled or run: NuGet packages not restored, see NEEDS N-1)
DELIVERY-READY: none
PUSH-REQUEST: local/LW-BATCH1 935bf50bf  (WIP checkpoint; the guard refused multi-line commit messages, so the PUSH-REQUEST line is recorded here)
REMOTE-VERIFIED: none
FRONTEND-VALIDATION-REQUEST: none

## Milestones
| id | status | current step | notes |
|---|---|---|---|
| LW-M15 | IN-PROGRESS | M-D partly done | M-A harness + conventions written (uncompiled). M-B ledger DONE in source (accounts, journal, fiscal, reports, statements, rates-and-numbering). M-C cash DONE in source (accounts, vouchers, transfers). M-D done: warehouses-and-min-stock, stock-posting-and-adjustments. |
| LW-M16..M29 | NOT-STARTED | - | M16 M-A audit and M17 are Wave A, next after M15 |

## M-D remaining groups (inventory): InventoryEndpoints (25), InventoryAccountingEndpoints (3), NegativeStockEndpoints (8), StockBalanceEndpoints (6), StockDocumentEndpoints (12), StocktakeEndpoints (13), StockTrackingEndpoints (6). The file stock-posting-and-adjustments.md links to a not-yet-written stock-documents-and-stocktake.md (write it or fix the link).
Then M-E (parties, pricing, tax), M-F, M-G, M-H, M-I (CLI), M-J (permissions.md, error-codes.md, COVERAGE, FINAL), reserves R-1/R-3/R-2.

## UNLOCKS
(none)

## Continuation
1. Owner: `/run dotnet restore src/backend/Hasm.slnx` (NEEDS N-1). Then Local: `dotnet build tests/integration/Hasm.Api.Tests --no-restore -c Release`, `dotnet build tests/unit/Hasm.Infrastructure.Tests --no-restore -c Release`, run the Lw15 filters, fix compile errors and every failing doc row (machine-checked rows: exactly 6 cells, upper-case method, permission codes in backticks must exist in PermissionCatalog.Default).
2. Continue M-D remaining groups, one file per group under docs/api-reference/<module>/, reading the endpoint file and the service permission lines for each route; commit after each file as wip(LW-M15/<step>-impl).
3. Known doc weaknesses to re-check once tests run: status codes marked 404/409 per route are derived from the shared ConfigResult mapping, not from per-route reading.
Environment notes: guard refuses `;`, `$`, backticks in Bash, multi-line commit messages, Grep with `{}` globs or a directory plus glob (use a file path); `git add` needs explicit file paths.
