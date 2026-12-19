using Hasm.Infrastructure.Inventory.CostOfSales;
using Xunit;

namespace Hasm.Infrastructure.Tests.Lw28;

public sealed class CostOfSalesDerivationTests
{
    private static readonly DateOnly D1 = new(2026, 1, 1), D2 = new(2026, 1, 31);
    private static readonly Guid A = Guid.Parse("00000000-0000-0000-0000-0000000000a1"), B = Guid.Parse("00000000-0000-0000-0000-0000000000b2");

    [Fact]
    public void No_costing_data_is_not_applicable_and_has_no_total_never_zero()
    {
        var s = CostOfSalesDerivation.Derive([], D1, D2);
        Assert.False(s.Applicable);
        Assert.Equal(CostOfSalesNotApplicableReason.NoCostingData, s.Reason);
        Assert.Null(s.Total);
        Assert.Empty(s.Items);
    }

    [Fact]
    public void Lines_outside_the_period_do_not_make_it_applicable()
    {
        var s = CostOfSalesDerivation.Derive([new(new DateOnly(2025, 12, 31), A, 10m, false)], D1, D2);
        Assert.False(s.Applicable);
        Assert.Null(s.Total);
    }

    [Fact]
    public void An_inverted_period_is_not_applicable()
    {
        var s = CostOfSalesDerivation.Derive([new(D1, A, 10m, false)], D2, D1);
        Assert.False(s.Applicable);
        Assert.Equal(CostOfSalesNotApplicableReason.InvalidPeriod, s.Reason);
    }

    [Fact]
    public void Recognitions_and_reversals_net_per_item_and_in_total()
    {
        var s = CostOfSalesDerivation.Derive([new(D1, A, 100m, false), new(D2, A, -30m, true), new(D1, B, 50m, false)], D1, D2);
        Assert.True(s.Applicable);
        Assert.Equal(120m, s.Total);
        Assert.Equal(70m, s.Items.Single(i => i.ItemId == A).Amount);
        Assert.Equal(50m, s.Items.Single(i => i.ItemId == B).Amount);
    }

    [Fact]
    public void A_real_net_of_zero_is_applicable_with_a_zero_total_unlike_missing_data()
    {
        var s = CostOfSalesDerivation.Derive([new(D1, A, 40m, false), new(D2, A, -40m, true)], D1, D2);
        Assert.True(s.Applicable);
        Assert.Equal(0m, s.Total);
    }
}
