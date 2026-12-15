using Hasm.Infrastructure.Purchasing;

namespace Hasm.Infrastructure.Tests.Purchasing;

public class LandedCostClearingReconciliationTests
{
    private static LandedCostClearingReport R(Dictionary<string, decimal> ledger, params (string T, decimal A)[] items) => LandedCostClearingReconciliation.Reconcile(ledger, items.Select(i => new LandedCostOpenItem(i.T, i.A)));

    [Fact] public void Equal_gives_holds() { var r = R(new() { ["F"] = 100m }, ("F", 60m), ("F", 40m)); Assert.True(r.Holds); Assert.Equal(0m, r.Types[0].Difference); }
    [Fact] public void Reduction_has_negative_sign() { var r = R(new() { ["F"] = 70m }, ("F", 100m), ("F", -30m)); Assert.True(r.Holds); Assert.Equal(70m, r.Types[0].RegisterSignedSum); }
    [Fact] public void Difference_reported_per_type() { var r = R(new() { ["F"] = 100m, ["I"] = 10m }, ("F", 90m), ("I", 10m)); Assert.False(r.Holds); Assert.Equal(10m, r.Types.Single(t => t.ChargeType == "F").Difference); Assert.True(r.Types.Single(t => t.ChargeType == "I").Holds); }
    [Fact] public void Ledger_lower_than_register_gives_negative_difference() { Assert.Equal(-5m, R(new() { ["F"] = 95m }, ("F", 100m)).Types[0].Difference); }
    [Fact] public void Unknown_type_on_ledger_side_is_reported() { var r = R(new() { ["GHOST"] = 5m }); Assert.False(r.Holds); Assert.True(r.Types[0].UnknownToRegister); Assert.Equal(5m, r.Types[0].Difference); }
    [Fact] public void Register_type_with_no_ledger_balance_is_reported() { var r = R(new(), ("F", 7m)); Assert.False(r.Holds); Assert.Equal(-7m, r.Types[0].Difference); }
    [Fact] public void Empty_both_sides_holds() { var r = R(new()); Assert.True(r.Holds); Assert.Empty(r.Types); }
    [Fact] public void Zero_ledger_zero_register_holds_even_when_type_unknown_to_register() { Assert.True(R(new() { ["F"] = 0m }).Holds); }
    [Fact] public void Types_ordered_ordinal() { Assert.Equal(["A", "B"], R(new() { ["B"] = 0m, ["A"] = 0m }).Types.Select(t => t.ChargeType)); }
    [Fact]
    public void Works_with_register_open_items()
    {
        var g = new LandedCostChargeRegister(); g.Register("F", "S1", 100m, Guid.NewGuid(), 40m, LandedChargeSign.Cost); g.Register("F", "S2", 100m, Guid.NewGuid(), 10m, LandedChargeSign.Reduction);
        Assert.True(LandedCostClearingReconciliation.Reconcile(new Dictionary<string, decimal> { ["F"] = 30m }, g.OpenItems()).Holds);
    }
}
