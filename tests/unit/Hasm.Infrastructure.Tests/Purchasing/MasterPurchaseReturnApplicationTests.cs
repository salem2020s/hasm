using Hasm.Infrastructure.PurchaseAccounting;
using Hasm.Infrastructure.Purchasing;

namespace Hasm.Infrastructure.Tests.Purchasing;

/// <summary>M-PUR-05 LOCAL EVIDENCE: return planning from source-read original facts; no stock, no posting.</summary>
public class MasterPurchaseReturnApplicationTests
{
    private static readonly Guid Doc = Guid.NewGuid(), Sup = Guid.NewGuid(), Grni = Guid.NewGuid(), Inv = Guid.NewGuid(), Ctl = Guid.NewGuid();

    private sealed class Facts : IPurchaseReturnFactsSource
    {
        public PurchaseReturnOriginal? Original = O();
        public Func<decimal, decimal?> Cost = q => q * 100m;
        public bool Open = true;
        public PurchaseReturnOriginal? ReadOriginal(Guid d, int n) => d == Doc && n == 1 ? Original : null;
        public decimal? ReadEngineIssueCost(Guid d, int n, decimal q) => Cost(q);
        public bool IsPeriodOpen(DateOnly _) => Open;
    }

    private static PurchaseReturnOriginal O(decimal retQty = 0m, decimal retAmt = 0m, bool readable = true, decimal qty = 10m, decimal val = 1000m) =>
        new(Doc, 1, Sup, "USD", null, qty, val, 0m, null, readable, false, 0m, 0m, 0m, retQty, retAmt, 0m, 0m, 0m, 0m, Inv);

    private static PurchaseReturnApplicationRequest Q(decimal qty, Guid? doc = null) =>
        new(doc ?? Doc, 1, Sup, "USD", null, "USD", 2, new(2026, 3, 10), qty, true, null, new ReturnLineage(doc ?? Doc, 1, ReturnTarget.Uninvoiced, null, null), new Dictionary<Guid, TaxDeclaration>(), Grni, null);

    [Fact]
    public void Uninvoiced_return_cost_comes_from_the_original_facts_not_the_caller()
    {
        var r = new MasterPurchaseReturnApplication(new Facts()).Plan(Q(4m));
        Assert.True(r.Accepted); Assert.Equal(400m, r.Plan!.Cost); Assert.False(r.Plan.InvoicedState);
        Assert.Equal(r.Plan.Journal.Sum(j => j.Debit), r.Plan.Journal.Sum(j => j.Credit));
    }

    [Fact]
    public void Repeated_partials_follow_cumulative_facts_and_the_final_return_takes_the_residual()
    {
        var f = new Facts { Original = O(retQty: 4m, retAmt: 400m) };
        var r = new MasterPurchaseReturnApplication(f).Plan(Q(6m));
        Assert.True(r.Accepted); Assert.Equal(600m, r.Plan!.Cost); Assert.True(r.Plan.IsFinalReturn);
        f.Original = O(retQty: 4m, retAmt: 400m);
        Assert.Equal(ReturnLineageRefusal.TargetCannotTakeQuantity, new MasterPurchaseReturnApplication(f).Plan(Q(7m)).RefusalCode);
    }

    [Fact]
    public void Carrying_cost_that_differs_or_is_unreadable_is_refused()
    {
        var f = new Facts { Cost = q => q * 100m + 0.01m };
        Assert.Equal(PurchaseReturnRefusal.CostUnprovable, new MasterPurchaseReturnApplication(f).Plan(Q(4m)).RefusalCode);
        f.Cost = _ => null;
        Assert.Equal(PurchaseReturnRefusal.CostUnprovable, new MasterPurchaseReturnApplication(f).Plan(Q(4m)).RefusalCode);
        Assert.Equal(PurchaseReturnRefusal.CostUnprovable, new MasterPurchaseReturnApplication(new Facts { Original = O(readable: false) }).Plan(Q(4m)).RefusalCode);
    }

    /// <summary>F3 / M22: an unreadable engine cost must refuse as cost-unprovable BEFORE any downstream rule runs; zero is never substituted. Combined with other violations the cost refusal still wins, which discriminates the substitution.</summary>
    [Fact]
    public void Unreadable_engine_cost_refuses_first_and_is_never_replaced_by_zero()
    {
        var f = new Facts { Cost = _ => null, Open = false };
        var app = new MasterPurchaseReturnApplication(f);
        Assert.Equal(PurchaseReturnRefusal.CostUnprovable, app.Plan(Q(4m)).RefusalCode);   // closed period would otherwise be reported
        Assert.Equal(PurchaseReturnRefusal.CostUnprovable, app.Plan(Q(4m) with { GrniAccountId = null, StatutoryPolicyConfirmed = false }).RefusalCode);
        f.Cost = _ => 0m;   // an explicit zero is a readable cost, and the planner's equality rule decides on it
        Assert.False(new MasterPurchaseReturnApplication(new Facts { Cost = _ => 0m }).Plan(Q(4m)).Accepted);
    }

    [Fact]
    public void Unknown_original_missing_mapping_closed_period_and_bad_quantity_are_refused()
    {
        var app = new MasterPurchaseReturnApplication(new Facts());
        Assert.Equal(PurchaseReturnRefusal.OriginalRequired, app.Plan(Q(4m, Guid.NewGuid())).RefusalCode);
        Assert.Equal(PurchaseReturnRefusal.MappingMissing, app.Plan(Q(4m) with { GrniAccountId = null }).RefusalCode);
        Assert.Equal(PurchaseReturnRefusal.PeriodNotOpen, new MasterPurchaseReturnApplication(new Facts { Open = false }).Plan(Q(4m)).RefusalCode);
        Assert.Equal(PurchaseReturnRefusal.NonPositiveQuantity, app.Plan(Q(0m)).RefusalCode);
        Assert.Equal(PurchaseReturnRefusal.StatutoryPolicyUnconfirmed, app.Plan(Q(4m) with { StatutoryPolicyConfirmed = false }).RefusalCode);
    }

    [Fact]
    public void Wrong_lineage_is_refused_and_the_credit_for_an_uninvoiced_return_is_not_accepted()
    {
        var app = new MasterPurchaseReturnApplication(new Facts());
        Assert.Equal(ReturnLineageRefusal.DoesNotMatchOriginal, app.Plan(Q(4m) with { Lineage = new ReturnLineage(Guid.NewGuid(), 1, ReturnTarget.Uninvoiced, null, null) }).RefusalCode);
        Assert.Equal(PurchaseReturnRefusal.CreditNotApplicable, app.Plan(Q(4m) with { SupplierCredit = 400m }).RefusalCode);
    }
}
