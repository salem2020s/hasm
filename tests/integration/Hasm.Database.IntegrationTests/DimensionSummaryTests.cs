using Hasm.Infrastructure.Ledger;

namespace Hasm.Database.IntegrationTests;

/// <summary>Phase 3.23 slice (a): branch and cost-centre summaries over the posted ledger; totals equal the trial balance, allocations equal the postings.</summary>
public class DimensionSummaryTests : LedgerReportTestBase
{
    [PostgresFact]
    public async Task Branch_summary_rows_sum_to_the_trial_balance_totals()
    {
        await PrepareReports();
        await Posted(Entry("2026-02-10", Dr(Cash.Id, 400m, branch: B2), Cr(Sales.Id, 400m, branch: B2)));
        await Posted(Entry("2026-03-10", Dr(Cash.Id, 100m), Cr(Sales.Id, 100m)));
        await Posted(Entry("2026-03-11", Dr(Expense.Id, 30m, branch: B2), Cr(Cash.Id, 30m)));
        await Draft(Entry("2026-03-12", Dr(Expense.Id, 999m), Cr(Cash.Id, 999m)));
        var s = await Reports.BranchSummaryAsync(Company.Id, Scope("2026-03-01", "2026-03-31"));
        var tb = await Tb("2026-03-01", "2026-03-31");
        Assert.Equal("branch", s.Dimension);
        Assert.Equal((tb.TotalOpening, tb.TotalDebit, tb.TotalCredit, tb.TotalClosing), (s.TotalOpening, s.TotalDebit, s.TotalCredit, s.TotalClosing));
        var b2 = s.Rows.Single(r => r.Id == B2); var main = s.Rows.Single(r => r.Id == Main);
        Assert.Equal((0m, 30m, 0m, 30m), (b2.OpeningBalance, b2.PeriodDebit, b2.PeriodCredit, b2.ClosingBalance));
        Assert.Equal(0m, main.OpeningBalance);
        Assert.Equal((100m, 130m), (main.PeriodDebit, main.PeriodCredit));
        // a branch filter narrows to that branch only
        var only = await Reports.BranchSummaryAsync(Company.Id, Scope("2026-03-01", "2026-03-31", branch: B2));
        Assert.Equal([B2], only.Rows.Select(r => r.Id));
    }

    [PostgresFact]
    public async Task Cost_centre_summary_counts_only_allocated_shares_and_ignores_unallocated_lines()
    {
        await PrepareReports();
        var c1 = Ok(await Centers.CreateAsync(Admin.Id, Company.Id, new CostCenterInput("C1", null, "أ", "One", null, false)));
        var c2 = Ok(await Centers.CreateAsync(Admin.Id, Company.Id, new CostCenterInput("C2", null, "ب", "Two", null, false)));
        await Posted(Entry("2026-02-10", Dr(Expense.Id, 20m, allocations: [(c1.Id, 20m)]), Cr(Cash.Id, 20m)));
        await Posted(Entry("2026-03-10", Dr(Expense.Id, 100m, branch: B2, allocations: [(c1.Id, 30m), (c2.Id, 70m)]), Cr(Cash.Id, 100m)));
        await Posted(Entry("2026-03-12", Dr(Expense.Id, 25m), Cr(Cash.Id, 25m)));
        var s = await Reports.CostCenterSummaryAsync(Company.Id, Scope("2026-03-01", "2026-03-31"));
        var r1 = s.Rows.Single(r => r.Id == c1.Id); var r2 = s.Rows.Single(r => r.Id == c2.Id);
        Assert.Equal((20m, 30m, 0m, 50m), (r1.OpeningBalance, r1.PeriodDebit, r1.PeriodCredit, r1.ClosingBalance));
        Assert.Equal((0m, 70m, 0m, 70m), (r2.OpeningBalance, r2.PeriodDebit, r2.PeriodCredit, r2.ClosingBalance));
        Assert.Equal(120m, s.TotalClosing);
        // equals the trial balance filtered by each cost centre
        Assert.Equal(r1.PeriodDebit, Row(await Tb("2026-03-01", "2026-03-31", cc: c1.Id), Expense.Id).PeriodDebit);
        var b = await Reports.CostCenterSummaryAsync(Company.Id, Scope("2026-03-01", "2026-03-31", branch: B2));
        Assert.Equal(100m, b.TotalDebit);
        // a cost-centre-only viewer sees only the granted centres
        var v = await Reports.CostCenterSummaryAsync(Company.Id, new ReportScope(new(2026, 3, 1), new(2026, 3, 31), null, null, [], [c2.Id]));
        Assert.Equal([c2.Id], v.Rows.Select(r => r.Id));
        Assert.Equal(70m, v.TotalDebit);
    }

    [PostgresFact]
    public async Task Partial_scope_is_detected_and_the_branch_summary_is_refused_to_cost_centre_only_viewers()
    {
        await PrepareReports();
        var cc = Ok(await Centers.CreateAsync(Admin.Id, Company.Id, new CostCenterInput("C1", null, "أ", "One", null, false)));
        await Posted(Entry("2026-03-10", Dr(Expense.Id, 100m, branch: B2, allocations: [(cc.Id, 100m)]), Cr(Cash.Id, 100m)));
        string[] view = [Hasm.Infrastructure.Access.PermissionCatalog.Codes.LedgerReportsView];
        var company = (await Member(view, Hasm.Infrastructure.Access.ScopeKind.Company, null)).User;
        var branch = (await Member(view, Hasm.Infrastructure.Access.ScopeKind.Branch, B2)).User;
        var costCentre = (await Member(view, Hasm.Infrastructure.Access.ScopeKind.CostCenter, cc.Id)).User;
        var nobody = (await Member([Hasm.Infrastructure.Access.PermissionCatalog.Codes.ItemsView], Hasm.Infrastructure.Access.ScopeKind.Company, null)).User;
        // real grants (not a stub): only a company-wide viewer sees the whole company
        Assert.False(await RMg.IsPartialScopeAsync(company.Id, Company.Id));
        Assert.True(await RMg.IsPartialScopeAsync(branch.Id, Company.Id));
        Assert.True(await RMg.IsPartialScopeAsync(costCentre.Id, Company.Id));
        Assert.False(await RMg.IsPartialScopeAsync(nobody.Id, Company.Id));      // no access at all is not "partial"; the report itself is refused
        var (from, to) = (new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31));
        Assert.True((await RMg.BranchSummaryAsync(company.Id, Company.Id, from, to, null, false)).IsOk);
        Assert.True((await RMg.BranchSummaryAsync(branch.Id, Company.Id, from, to, null, false)).IsOk);
        var refused = await RMg.BranchSummaryAsync(costCentre.Id, Company.Id, from, to, null, false);
        Assert.False(refused.IsOk);                                               // it names branches, so a cost-centre-grants-only viewer is refused
        Assert.True((await RMg.CostCenterSummaryAsync(costCentre.Id, Company.Id, from, to, null, null, false)).IsOk);   // and uses the cost-centre summary instead
    }
}
