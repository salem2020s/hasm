using Hasm.Infrastructure.Purchasing;

namespace Hasm.Infrastructure.Tests.Purchasing;

/// <summary>M-PUR-06 LOCAL EVIDENCE: in-memory contract versions and register (no persistence exists in this scope).</summary>
public class MasterLandedCostApplicationTests
{
    private static readonly Guid Author = Guid.NewGuid(), Approver = Guid.NewGuid(), Receipt = Guid.NewGuid();
    private static readonly HashSet<AllocationBase> Bases = [AllocationBase.Value, AllocationBase.Quantity];

    private static (MasterLandedCostApplication App, LandedCostContractVersions C, LandedCostChargeRegister R) Make(bool approve = true)
    {
        var c = new LandedCostContractVersions(); var r = new LandedCostChargeRegister();
        var n = c.Append(Author, [new LandedCostChargeType("FRT", "شحن", "Freight", LandedChargeSign.Cost, Bases), new LandedCostChargeType("DSC", "خصم", "Discount", LandedChargeSign.Reduction, Bases)]).Number!.Value;
        if (approve) Assert.Null(c.Approve(n, Approver));
        return (new(c, r), c, r);
    }
    private static IReadOnlyList<AllocationLine> Lines() => [new(1, Receipt, 100m, 1m, "PCS", false), new(2, Receipt, 200m, 2m, "PCS", false)];
    private static LandedCostApplicationRequest Q(decimal amt = 10m, string type = "FRT", string src = "SRC-1", decimal total = 100m, bool atReceipt = true, AllocationBase b = AllocationBase.Value) =>
        new(type, src, total, Guid.NewGuid(), amt, 2, b, atReceipt, false, Lines());
    private static readonly Dictionary<string, decimal> NoBalances = new();

    [Fact]
    public void Approved_contract_gives_a_deterministic_exact_allocation_and_registers_nothing()
    {
        var (app, _, reg) = Make();
        var r = app.Plan(Q(), NoBalances);
        Assert.True(r.Accepted);
        Assert.Equal([(1, 3.33m, 103.33m), (2, 6.67m, 206.67m)], r.Plan!.Shares);
        Assert.Equal(10m, r.Plan.Shares.Sum(s => s.Share));
        Assert.Empty(reg.Snapshot());
        Assert.Equal(r.Plan.Shares, app.Plan(Q(), NoBalances).Plan!.Shares);
    }

    [Fact]
    public void Missing_contract_unknown_type_and_unpermitted_base_are_refused()
    {
        Assert.Equal(LandedCostContractCodes.Missing, Make(approve: false).App.Plan(Q(), NoBalances).RefusalCode);
        var (app, _, _) = Make();
        Assert.Equal(LandedCostContractCodes.TypeNotCapitalisable, app.Plan(Q(type: "XXX"), NoBalances).RefusalCode);
        Assert.Equal(LandedCostContractCodes.BaseNotPermitted, app.Plan(Q(b: AllocationBase.Explicit), NoBalances).RefusalCode);
    }

    [Fact]
    public void Duplicate_source_and_over_draw_are_refused_from_the_register_rows()
    {
        var (app, _, reg) = Make();
        Assert.Null(reg.Register("FRT", "SRC-1", 100m, Guid.NewGuid(), 95m, LandedChargeSign.Cost).Code);
        Assert.Equal(LandedCostChargeRegisterCodes.SourceDuplicate, app.Plan(Q(), NoBalances).RefusalCode);
        Assert.Equal(LandedCostChargeRegisterCodes.SourceTotalMismatch, app.Plan(Q(type: "DSC", amt: -1m, total: 99m), NoBalances).RefusalCode);
        Assert.Equal(LandedCostRefusal.SourceAlreadyUsedBeyondTotal, app.Plan(Q(type: "DSC", amt: -6m), NoBalances).RefusalCode);
    }

    [Fact]
    public void Late_foreign_and_wrong_sign_charges_are_refused()
    {
        var (app, _, _) = Make();
        Assert.Equal(LandedCostRefusal.LateChargeNotSupported, app.Plan(Q(atReceipt: false), NoBalances).RefusalCode);
        Assert.Equal(LandedCostRefusal.ForeignCurrencyChargeNotSupported, app.Plan(Q() with { IsForeignCurrency = true }, NoBalances).RefusalCode);
        Assert.Equal(MasterLandedCostApplication.SignMismatch, app.Plan(Q(amt: -10m), NoBalances).RefusalCode);
        Assert.Equal(MasterLandedCostApplication.SignMismatch, app.Plan(Q(type: "DSC", amt: 10m), NoBalances).RefusalCode);
    }

    [Fact]
    public void Clearing_reconciliation_is_reported_for_current_open_items()
    {
        var (app, _, reg) = Make();
        Assert.Null(reg.Register("FRT", "OLD", 50m, Guid.NewGuid(), 20m, LandedChargeSign.Cost).Code);
        var ok = app.Plan(Q(), new Dictionary<string, decimal> { ["FRT"] = 20m }).Plan!.ClearingReport;
        Assert.True(ok.Holds);
        var bad = app.Plan(Q(), new Dictionary<string, decimal> { ["FRT"] = 19m, ["ZZZ"] = 1m }).Plan!.ClearingReport;
        Assert.False(bad.Holds); Assert.Contains(bad.Types, t => t.ChargeType == "ZZZ" && t.UnknownToRegister);
    }
}
