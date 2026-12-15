using Hasm.Infrastructure.Purchasing;

namespace Hasm.Infrastructure.Tests.Purchasing;

public class LandedCostChargeRegisterTests
{
    private static readonly Guid D1 = Guid.NewGuid(), D2 = Guid.NewGuid();

    [Fact] public void First_registration_is_open() { var (r, c) = new LandedCostChargeRegister().Register("FREIGHT", "INV-1", 100m, D1, 60m, LandedChargeSign.Cost); Assert.Null(c); Assert.Equal(ChargeOpenItemState.Open, r!.State); }
    [Fact] public void K14_same_source_same_type_twice_is_duplicate() { var g = new LandedCostChargeRegister(); g.Register("FREIGHT", "INV-1", 100m, D1, 10m, LandedChargeSign.Cost); Assert.Equal("charge_source_duplicate", g.Register("FREIGHT", "INV-1", 100m, D2, 10m, LandedChargeSign.Cost).Code); }
    [Fact] public void Same_source_other_type_allowed_within_total() { var g = new LandedCostChargeRegister(); g.Register("FREIGHT", "INV-1", 100m, D1, 60m, LandedChargeSign.Cost); Assert.Null(g.Register("INSURANCE", "INV-1", 100m, D1, 40m, LandedChargeSign.Cost).Code); }
    [Fact] public void K14_over_total_across_documents_refused() { var g = new LandedCostChargeRegister(); g.Register("FREIGHT", "INV-1", 100m, D1, 60m, LandedChargeSign.Cost); Assert.Equal("charge_exceeds_source_document", g.Register("INSURANCE", "INV-1", 100m, D2, 40.01m, LandedChargeSign.Cost).Code); }
    [Fact] public void Single_row_above_total_refused() { Assert.Equal("charge_exceeds_source_document", new LandedCostChargeRegister().Register("F", "S", 10m, D1, 10.01m, LandedChargeSign.Cost).Code); }
    [Fact] public void Exactly_total_accepted() { Assert.Null(new LandedCostChargeRegister().Register("F", "S", 10m, D1, 10m, LandedChargeSign.Cost).Code); }
    [Fact] public void Different_stated_total_for_same_source_refused() { var g = new LandedCostChargeRegister(); g.Register("F", "S", 100m, D1, 10m, LandedChargeSign.Cost); Assert.Equal("charge_source_total_mismatch", g.Register("G", "S", 200m, D1, 10m, LandedChargeSign.Cost).Code); }
    [Fact] public void Refused_registration_leaves_no_row() { var g = new LandedCostChargeRegister(); g.Register("F", "S", 10m, D1, 11m, LandedChargeSign.Cost); Assert.Empty(g.Snapshot()); }
    [Theory] [InlineData(null, "S", 10, 1)] [InlineData("F", " ", 10, 1)] [InlineData("F", "S", 10, 0)] [InlineData("F", "S", 0, 1)]
    public void Invalid_input_refused(string? type, string? src, double total, double amt) { Assert.Equal("charge_register_row_invalid", new LandedCostChargeRegister().Register(type, src, (decimal)total, D1, (decimal)amt, LandedChargeSign.Cost).Code); }
    [Fact] public void Open_item_state_moves_forward_only() { var g = new LandedCostChargeRegister(); var id = g.Register("F", "S", 10m, D1, 5m, LandedChargeSign.Cost).Row!.RowId; Assert.Null(g.Clear(id, "SUP-INV-9")); Assert.Equal(ChargeOpenItemState.Cleared, g.Snapshot()[0].State); Assert.Equal("charge_register_row_already_cleared", g.Clear(id, "X")); Assert.Equal(ChargeOpenItemState.Cleared, g.Snapshot()[0].State); }
    [Fact] public void Clear_needs_invoice_and_known_row() { var g = new LandedCostChargeRegister(); var id = g.Register("F", "S", 10m, D1, 5m, LandedChargeSign.Cost).Row!.RowId; Assert.Equal("charge_register_row_invalid", g.Clear(id, " ")); Assert.Equal("charge_register_row_not_found", g.Clear(Guid.NewGuid(), "I")); }
    [Fact] public void Open_signed_sum_excludes_cleared_and_signs_reductions() { var g = new LandedCostChargeRegister(); g.Register("F", "A", 100m, D1, 30m, LandedChargeSign.Cost); var r = g.Register("F", "B", 100m, D1, 10m, LandedChargeSign.Reduction).Row!; g.Register("F", "C", 100m, D1, 5m, LandedChargeSign.Cost); Assert.Equal(25m, g.OpenSignedSum("F")); g.Clear(r.RowId, "I"); Assert.Equal(35m, g.OpenSignedSum("F")); }
    [Fact]
    public async Task Sixteen_concurrent_registrations_of_one_source_give_one_winner()
    {
        var g = new LandedCostChargeRegister(); using var gate = new ManualResetEventSlim(false);
        var tasks = Enumerable.Range(0, 16).Select(_ => Task.Run(() => { gate.Wait(); return g.Register("FREIGHT", "INV-RACE", 100m, Guid.NewGuid(), 10m, LandedChargeSign.Cost); })).ToArray();
        gate.Set(); var results = await Task.WhenAll(tasks);
        Assert.Equal(1, results.Count(r => r.Code is null)); Assert.Equal(15, results.Count(r => r.Code == "charge_source_duplicate")); Assert.Single(g.Snapshot());
    }
    [Fact]
    public async Task Concurrent_distinct_types_never_exceed_total()
    {
        var g = new LandedCostChargeRegister(); using var gate = new ManualResetEventSlim(false);
        var tasks = Enumerable.Range(0, 16).Select(i => Task.Run(() => { gate.Wait(); return g.Register("T" + i, "INV-SHARED", 100m, Guid.NewGuid(), 10m, LandedChargeSign.Cost); })).ToArray();
        gate.Set(); await Task.WhenAll(tasks);
        Assert.Equal(10, g.Snapshot().Count); Assert.True(g.Snapshot().Sum(r => r.Amount) <= 100m);
    }
}
