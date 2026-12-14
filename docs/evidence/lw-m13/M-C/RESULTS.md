# M-C RESULTS

Delivered: read service + pure view mapping, endpoint, DI helper `AddHasmInterBranch`, tests, contract.
- Unit `dotnet test tests/unit/Hasm.Infrastructure.Tests --filter FullyQualifiedName~ClearingBalanceTests`: Passed 8, Failed 0.
- Integration project plain: `ClearingBalanceBodyTests` Passed 3; `ClearingBalanceRoutesNoDatabaseTests` Passed 1 (defect found and fixed in the TEST: the no-DB host must register the service so the handler's parameters bind).
- PostgreSQL class `ClearingBalanceEndpointTests` (6 facts): NOT EXECUTED (NEEDS N-1). NOT VERIFIED: the SQL over `LinesSql` (alias `scoped` columns `account, branch, lid, d, dr, cr`), reversal netting, partial scope, validation matrix.
Stop condition of M-C not triggered: no stored mapping or accounting rule is needed; the caller names the accounts.
