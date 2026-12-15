using Hasm.Infrastructure.BankReconciliation;
using Hasm.Infrastructure.BankReconciliation.Reports;

namespace Hasm.Infrastructure.Tests.BankReconciliation;

/// <summary>FIN-12 (LW-M14 N-E-1): the report states honestly whether matches were read.</summary>
public class ReconciliationReportMatchesTests
{
    private static BankReconciliationReportView View(IReadOnlyList<BankMatchView>? matches) =>
        new(Guid.NewGuid(), null, null, false, [], [], [], [], matches);

    [Fact]
    public void No_matches_read_means_matches_are_not_included()
        => Assert.False(View(null).MatchesIncluded);

    [Fact]
    public void A_read_that_found_no_match_is_included_and_empty_not_misleading()
    {
        var v = View([]);
        Assert.True(v.MatchesIncluded);
        Assert.Empty(v.Matches!);
    }

    [Fact]
    public void Port_exposes_a_scoped_match_listing_that_needs_account_and_session()
    {
        var m = typeof(IReconciliationPort).GetMethod(nameof(IReconciliationPort.ListMatchesAsync))!;
        var names = m.GetParameters().Select(p => p.Name).ToArray();
        Assert.Equal(["companyId", "bankAccountId", "sessionId", "ct"], names);
        Assert.Equal(typeof(Task<IReadOnlyList<BankMatchView>>), m.ReturnType);
    }
}
