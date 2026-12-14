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

    private static ReportDefinition Def(string? also) => new("t", "ت", "T", "v", "e", [], [], [], false, false, also);

    [Theory]
    [InlineData("", false)]
    [InlineData("|", false)]
    [InlineData(" | ", false)]   // L-B1: set but naming no code is DENY, never "no second permission"
    [InlineData(null, true)]
    public async Task A_second_permission_that_names_no_code_denies_and_none_allows(string? also, bool expected)
        => Assert.Equal(expected, await Def(also).AlsoAllowedAsync(_ => Task.FromResult(false)));

    [Theory]
    [InlineData("a|b", "a", true)]
    [InlineData("a|b", "b", true)]
    [InlineData("a|b", "c", false)]   // L-B2: the any-one-of listing loop
    [InlineData("a", "a", true)]
    [InlineData("a", "b", false)]
    public async Task The_any_one_of_loop_lists_when_at_least_one_alternative_is_held(string also, string held, bool expected)
    {
        var asked = new List<string>();
        var ok = await Def(also).AlsoAllowedAsync(code => { asked.Add(code); return Task.FromResult(code == held); });
        Assert.Equal(expected, ok);
        if (!expected) Assert.Equal(also.Split('|'), asked);   // every alternative was tried before denying
    }
}
