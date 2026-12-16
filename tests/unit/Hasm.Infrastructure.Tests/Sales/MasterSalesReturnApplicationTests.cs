using Hasm.Infrastructure.Sales;
using Hasm.Infrastructure.Sales.Returns;

namespace Hasm.Infrastructure.Tests.Sales;

/// <summary>M-SAL-04 LOCAL EVIDENCE: fake facts source (company-scoped adapter is Cloud wiring); non-posting.</summary>
public class MasterSalesReturnApplicationTests
{
    private static readonly Guid Co = Guid.NewGuid(), Doc = Guid.NewGuid(), Cust = Guid.NewGuid(), Item = Guid.NewGuid();

    private sealed class Facts : ISalesReturnFactsSource
    {
        public SalesReturnOriginal? Original = new(Doc, 1, Cust, "USD", true, 10m, 0m, false);
        public SalesReturnAmounts? Snapshot = new(1000m, 150m, 50m);
        public SalesReturnAmounts? Returned = new(0m, 0m, 0m);
        public IReadOnlyList<SalesDeliveredIdentity> Delivered = [];
        public IReadOnlyList<SalesSerialFact> Serials = [];
        public int BaseMinorUnits => 2;
        public SalesReturnOriginal? ReadOriginal(Guid c, Guid d, int n) => c == Co ? Original : null;
        public SalesReturnAmounts? ReadOriginalSnapshot(Guid c, Guid d, int n) => Snapshot;
        public SalesReturnAmounts? ReadAlreadyReturned(Guid c, Guid d, int n) => Returned;
        public Guid ReadItemId(Guid c, Guid d, int n) => Item;
        public IReadOnlyList<SalesDeliveredIdentity> ReadDeliveredIdentities(Guid c, Guid d, int n) => Delivered;
        public IReadOnlyList<SalesLotFact>? Lots = [];
        public IReadOnlyList<SalesSerialFact> ReadSerials(Guid c, Guid i) => Serials;
        public IReadOnlyList<SalesLotFact>? ReadLots(Guid c, Guid i) => Lots;
    }
    private static SalesReturnApplicationRequest Q(decimal qty, params SalesTrackingRow[] rows) => new(Co, Doc, 1, new(Cust, "USD", true, qty), rows);

    [Fact]
    public void Unknown_cumulative_returns_refuse_with_the_cost_provenance_code_and_are_never_read_as_zero()
    {
        var r = new MasterSalesReturnApplication(new Facts { Returned = null }).Plan(Q(3m));
        Assert.False(r.Accepted); Assert.Null(r.Plan); Assert.Equal(SalesReturnProportionalPlan.CostNotProvable, r.RefusalCode);
        // the control: a PROVEN zero (nothing returned yet) plans normally, so the refusal above is caused by the null alone
        Assert.True(new MasterSalesReturnApplication(new Facts { Returned = new(0m, 0m, 0m) }).Plan(Q(3m)).Accepted);
    }

    /// <summary>O1: a null cumulative is refused BEFORE the proportional plan for every shape (partial, FINAL, tracked), with a sealed snapshot present. A zero substituted for null would plan a final return as the whole residual.</summary>
    [Fact]
    public void Null_cumulative_returns_refuse_every_shape_before_the_plan_even_with_a_sealed_snapshot()
    {
        var finalReturn = new Facts { Original = new(Doc, 1, Cust, "USD", true, 3m, 0m, false), Snapshot = new(100m, 10m, 5m), Returned = null };
        var r = new MasterSalesReturnApplication(finalReturn).Plan(Q(3m));   // the whole remaining quantity: a final return
        Assert.False(r.Accepted); Assert.Null(r.Plan); Assert.Equal(SalesReturnProportionalPlan.CostNotProvable, r.RefusalCode);
        var proven = new Facts { Original = new(Doc, 1, Cust, "USD", true, 3m, 0m, false), Snapshot = new(100m, 10m, 5m), Returned = new(0m, 0m, 0m) };
        var p = new MasterSalesReturnApplication(proven).Plan(Q(3m));
        Assert.True(p.Accepted); Assert.True(p.Plan!.IsFinalReturn); Assert.Equal(new SalesReturnAmounts(100m, 10m, 5m), p.Plan.Amounts);   // the control: only a PROVEN zero reaches the plan
        var tracked = new Facts { Original = new(Doc, 1, Cust, "USD", true, 1m, 0m, true), Returned = null, Delivered = [new(null, "S1", 1m, 0m)], Serials = [new SalesSerialFact(Item, "S1", false, Guid.NewGuid(), null)] };
        Assert.True(new MasterSalesReturnApplication(new Facts { Original = tracked.Original, Delivered = tracked.Delivered, Serials = tracked.Serials }).Plan(Q(1m, new SalesTrackingRow(null, "S1", 1m))).Accepted);   // control: same facts with a proven zero are accepted
        Assert.Equal(SalesReturnProportionalPlan.CostNotProvable, new MasterSalesReturnApplication(tracked).Plan(Q(1m, new SalesTrackingRow(null, "S1", 1m))).RefusalCode);
    }

    [Fact]
    public void The_quantity_rules_keep_precedence_over_the_cost_provenance_refusal_when_amounts_are_unknown()
    {
        var r = new MasterSalesReturnApplication(new Facts { Returned = null }).Plan(Q(11m));   // more than the original 10
        Assert.Equal(SalesReturnRefusal.QuantityExceedsReturnable, r.RefusalCode);
        var s = new MasterSalesReturnApplication(new Facts { Snapshot = null }).Plan(Q(11m));
        Assert.Equal(SalesReturnRefusal.QuantityExceedsReturnable, s.RefusalCode);
    }

    [Fact]
    public void Partial_return_is_proportional_from_the_sealed_snapshot()
    {
        var r = new MasterSalesReturnApplication(new Facts()).Plan(Q(3m));
        Assert.True(r.Accepted); Assert.Equal(new SalesReturnAmounts(300m, 45m, 15m), r.Plan!.Amounts); Assert.False(r.Plan.IsFinalReturn); Assert.Empty(r.Plan.TrackingMovements);
    }

    [Fact]
    public void Final_return_takes_the_exact_residual_so_returns_sum_to_the_original()
    {
        var f = new Facts { Original = new(Doc, 1, Cust, "USD", true, 3m, 2m, false), Snapshot = new(100m, 0m, 0m), Returned = new(66.67m, 0m, 0m) };
        var r = new MasterSalesReturnApplication(f).Plan(Q(1m));
        Assert.True(r.Plan!.IsFinalReturn); Assert.Equal(33.33m, r.Plan.Amounts.Net);
    }

    [Fact]
    public void Missing_original_cross_document_lineage_and_missing_snapshot_are_refused()
    {
        Assert.Equal(SalesReturnRefusal.OriginalRequired, new MasterSalesReturnApplication(new Facts { Original = null }).Plan(Q(1m)).RefusalCode);
        Assert.Equal(SalesReturnRefusal.OriginalRequired, new MasterSalesReturnApplication(new Facts()).Plan(Q(1m) with { CompanyId = Guid.NewGuid() }).RefusalCode);
        Assert.Equal(MasterSalesReturnApplication.LineageMismatch, new MasterSalesReturnApplication(new Facts { Original = new(Guid.NewGuid(), 1, Cust, "USD", true, 10m, 0m, false) }).Plan(Q(1m)).RefusalCode);
        Assert.Equal(SalesReturnProportionalPlan.CostNotProvable, new MasterSalesReturnApplication(new Facts { Snapshot = null }).Plan(Q(1m)).RefusalCode);
    }

    [Fact]
    public void Eligibility_refusals_pass_through_unchanged()
    {
        var app = new MasterSalesReturnApplication(new Facts());
        Assert.Equal(SalesReturnRefusal.QuantityExceedsReturnable, app.Plan(Q(11m)).RefusalCode);
        Assert.Equal(SalesReturnRefusal.PartyDiffers, app.Plan(Q(1m) with { Return = new(Guid.NewGuid(), "USD", true, 1m) }).RefusalCode);
        Assert.Equal(SalesReturnRefusal.PeriodNotOpen, app.Plan(Q(1m) with { Return = new(Cust, "USD", false, 1m) }).RefusalCode);
        Assert.Equal(SalesReturnLineageRefusal.RowsOnUntrackedOriginal, app.Plan(Q(1m, new SalesTrackingRow("L", null, 1m))).RefusalCode);
    }

    [Fact]
    public void Tracked_return_needs_original_identities_and_yields_inflow_movements()
    {
        var f = new Facts { Original = new(Doc, 1, Cust, "USD", true, 10m, 0m, true), Delivered = [new("L1", null, 10m, 0m)], Lots = [new(Item, "L1", null, 0m)] };
        var app = new MasterSalesReturnApplication(f);
        var ok = app.Plan(Q(2m, new SalesTrackingRow("L1", null, 2m)));
        Assert.True(ok.Accepted); var m = Assert.Single(ok.Plan!.TrackingMovements); Assert.Equal((short)1, m.Direction); Assert.Equal(200m, ok.Plan.Amounts.Net);
        Assert.Equal(SalesReturnLineageRefusal.RowNotDelivered, app.Plan(Q(2m, new SalesTrackingRow("LX", null, 2m))).RefusalCode);
        Assert.Equal(SalesReturnLineageRefusal.ExceedsDelivered, new MasterSalesReturnApplication(new Facts { Original = f.Original, Delivered = [new("L1", null, 10m, 9m)] }).Plan(Q(2m, new SalesTrackingRow("L1", null, 2m))).RefusalCode);
        Assert.Equal(SalesTrackedRefusal.TrackingRowsRequired, app.Plan(Q(2m)).RefusalCode);
    }

    [Fact]
    public void Returned_serial_with_an_expiry_date_fails_closed_because_the_policy_is_undecided()
    {
        var orig = new SalesReturnOriginal(Doc, 1, Cust, "USD", true, 1m, 0m, true);
        var withExpiry = new Facts { Original = orig, Delivered = [new(null, "S1", 1m, 0m)], Serials = [new SalesSerialFact(Item, "S1", false, Guid.NewGuid(), new DateOnly(2030, 1, 1))] };
        Assert.Equal(MasterSalesReturnApplication.ExpiryPolicyUndecided, new MasterSalesReturnApplication(withExpiry).Plan(Q(1m, new SalesTrackingRow(null, "S1", 1m))).RefusalCode);
        var noExpiry = new Facts { Original = orig, Delivered = [new(null, "S1", 1m, 0m)], Serials = [new SalesSerialFact(Item, "S1", false, Guid.NewGuid(), null)] };
        Assert.True(new MasterSalesReturnApplication(noExpiry).Plan(Q(1m, new SalesTrackingRow(null, "S1", 1m))).Accepted);
    }

    [Fact]
    public void Returned_lot_with_an_expiry_date_or_without_readable_facts_fails_closed()
    {
        var orig = new SalesReturnOriginal(Doc, 1, Cust, "USD", true, 5m, 0m, true);
        SalesReturnApplicationResult Run(IReadOnlyList<SalesLotFact>? lots) =>
            new MasterSalesReturnApplication(new Facts { Original = orig, Delivered = [new("L1", null, 5m, 0m)], Lots = lots }).Plan(Q(2m, new SalesTrackingRow("L1", null, 2m)));
        Assert.Equal(MasterSalesReturnApplication.ExpiryPolicyUndecided, Run([new(Item, "L1", new DateOnly(2030, 1, 1), 0m)]).RefusalCode);   // carries an expiry date: undecided policy
        Assert.Equal(MasterSalesReturnApplication.ExpiryPolicyUndecided, Run([new(Item, "L1", new DateOnly(2020, 1, 1), 0m)]).RefusalCode);   // already expired: still no policy, never re-enters
        Assert.Equal(MasterSalesReturnApplication.TrackedFactsUnavailable, Run(null).RefusalCode);                                                // facts cannot be read
        Assert.Equal(MasterSalesReturnApplication.TrackedFactsUnavailable, Run([]).RefusalCode);                                               // lot unknown to the facts
        Assert.Equal(MasterSalesReturnApplication.TrackedFactsUnavailable, Run([new(Guid.NewGuid(), "L1", null, 0m)]).RefusalCode);              // fact of another item
        Assert.True(Run([new(Item, "L1", null, 0m)]).Accepted);                                                                                    // verified no-expiry lot
    }

    [Fact]
    public void Duplicate_or_contradictory_lot_and_serial_facts_are_refused_in_both_orders()
    {
        var lotOrig = new SalesReturnOriginal(Doc, 1, Cust, "USD", true, 5m, 0m, true);
        SalesReturnApplicationResult Lot(params SalesLotFact[] lots) =>
            new MasterSalesReturnApplication(new Facts { Original = lotOrig, Delivered = [new("L1", null, 5m, 0m)], Lots = lots }).Plan(Q(2m, new SalesTrackingRow("L1", null, 2m)));
        var clean = new SalesLotFact(Item, "L1", null, 0m); var expired = new SalesLotFact(Item, "L1", new DateOnly(2020, 1, 1), 0m);
        Assert.Equal(MasterSalesReturnApplication.ExpiryPolicyUndecided, Lot(clean, expired).RefusalCode);   // clean first
        Assert.Equal(MasterSalesReturnApplication.ExpiryPolicyUndecided, Lot(expired, clean).RefusalCode);   // expired first
        Assert.Equal(MasterSalesReturnApplication.TrackedFactsAmbiguous, Lot(clean, clean).RefusalCode);     // two clean duplicates are still ambiguous
        Assert.Equal(MasterSalesReturnApplication.TrackedFactsUnavailable, Lot().RefusalCode);
        Assert.True(Lot(clean).Accepted);

        var serOrig = new SalesReturnOriginal(Doc, 1, Cust, "USD", true, 1m, 0m, true);
        SalesReturnApplicationResult Ser(params SalesSerialFact[] s) =>
            new MasterSalesReturnApplication(new Facts { Original = serOrig, Delivered = [new(null, "S1", 1m, 0m)], Serials = s }).Plan(Q(1m, new SalesTrackingRow(null, "S1", 1m)));
        var sc = new SalesSerialFact(Item, "S1", false, Guid.NewGuid(), null); var se = new SalesSerialFact(Item, "S1", false, Guid.NewGuid(), new DateOnly(2020, 1, 1));
        Assert.Equal(MasterSalesReturnApplication.ExpiryPolicyUndecided, Ser(sc, se).RefusalCode);
        Assert.Equal(MasterSalesReturnApplication.ExpiryPolicyUndecided, Ser(se, sc).RefusalCode);
        Assert.False(Ser(sc, sc).Accepted);   // duplicate serial facts: refused (by the lineage planner or as ambiguous), never accepted
        Assert.True(Ser(sc).Accepted);
    }

    [Fact]
    public void Returned_serial_without_a_register_fact_is_refused_as_unverified()
    {
        var orig = new SalesReturnOriginal(Doc, 1, Cust, "USD", true, 1m, 0m, true);
        var f = new Facts { Original = orig, Delivered = [new(null, "S1", 1m, 0m)], Serials = [] };
        var r = new MasterSalesReturnApplication(f).Plan(Q(1m, new SalesTrackingRow(null, "S1", 1m)));
        Assert.False(r.Accepted);   // either the lineage planner (serial not in the register) or the expiry guard refuses; never accepted
    }
}
