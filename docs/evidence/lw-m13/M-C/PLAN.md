# M-C PLAN: inter-branch clearing balance report

Goal: read service over posted journal lines for caller-named clearing accounts + endpoint; `ClearingBalanceReport.Compute` unchanged.
Reuse: `LedgerReportService.LinesSql`/`Bind` (internal, same assembly: the exact posted/reversal/carry-forward/branch-restriction semantics), `LedgerReportManagementService.ScopeAsync`/`ValidateScope` (partial scope flag: branches or cost centres not null).
Files: `Hasm.Infrastructure/InterBranch/Api/ClearingBalanceReadService.cs` (service + pure `ClearingBalanceViews`), `Hasm.Api/Company/InterBranchEndpoints.cs`, tests (unit `Lw13/ClearingBalanceTests.cs`, integration `Lw13/ClearingBalanceEndpointTests.cs`), contract.
Decisions (D-048): range = movement by entry date (not opening-carried); original-currency amounts; duplicate ids refused; requested accounts with no lines listed in `noActivityAccounts`.
Risks: PG class not executable (N-1); the `scoped` CTE returns original-currency amounts via `dr`/`cr` (company-wide: full line amounts).
