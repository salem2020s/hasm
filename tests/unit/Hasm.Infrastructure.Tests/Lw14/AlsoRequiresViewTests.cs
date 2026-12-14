using Hasm.Infrastructure.DailyTransactions;
using Hasm.Infrastructure.DocumentReports;
using Hasm.Infrastructure.Reporting;
using Xunit;

namespace Hasm.Infrastructure.Tests.Lw14;

/// <summary>L-1 of the LW-M14 review: "a|b" in AlsoRequiresView means any one of the codes; it is never one code.</summary>
public class AlsoRequiresViewTests
{
    [Fact]
    public void The_family_bound_reports_need_purchasing_or_sales_view_as_two_alternatives_never_one_code()
    {
        foreach (var d in new[] { DocumentMovementReportDefinitions.Movement, DailyTransactionReportDefinitions.Daily })
        {
            Assert.Equal(["company.purchasing.view", "company.sales.view"], d.AlsoRequiresAny);
            Assert.Equal("company.commercialdocs.view", d.ViewPermission);   // the mandatory permission is separate and unchanged
        }
    }

    [Fact]
    public void A_single_code_and_no_code_keep_their_meaning()
    {
        Assert.Equal(["company.cashaccounts.view"], ReportDefinitions.All.Single(r => r.AlsoRequiresView is not null).AlsoRequiresAny);
        Assert.Empty(ReportDefinitions.All.First(r => r.AlsoRequiresView is null).AlsoRequiresAny);
    }
}
