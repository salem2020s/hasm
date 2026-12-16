using Hasm.Infrastructure.Sales;

namespace Hasm.Infrastructure.Tests.Sales;

/// <summary>M-SAL-05 LOCAL EVIDENCE: tracked sales are validated (not banned) through the B1 planner on facts READ through the company-scoped port (never caller-supplied); plans carry no cost and mutate nothing.</summary>
public class MasterSalesTrackingFlowTests
{
    private static readonly Guid Co = Guid.NewGuid(), Item = Guid.NewGuid(), Wh = Guid.NewGuid(), OtherWh = Guid.NewGuid();
    private static readonly DateOnly Today = new(2026, 3, 10);

    private sealed class Facts(IReadOnlyList<SalesLotFact>? lots, IReadOnlyList<SalesSerialFact>? serials) : ISalesTrackingFactsReader
    {
        public List<(Guid Company, Guid Warehouse, int Items)> Calls = [];
        public Task<IReadOnlyList<SalesLotFact>?> ReadLotsAsync(Guid c, Guid w, IReadOnlyCollection<Guid> items, CancellationToken ct = default) { Calls.Add((c, w, items.Count)); return Task.FromResult(lots); }
        public Task<IReadOnlyList<SalesSerialFact>?> ReadSerialsAsync(Guid c, IReadOnlyCollection<Guid> items, CancellationToken ct = default) => Task.FromResult(serials);
    }

    private static MasterSalesDraftWorkflow Wf(ISalesTrackingFactsReader? r) => new(new MasterSalesDraftWorkflowTests.Quotes(null), new MasterSalesDraftWorkflowTests.Drafts(), null, null, r);
    private static Task<SalesTrackedPlanResult> Run(IReadOnlyList<SalesTrackedLine> lines, IReadOnlyList<SalesLotFact>? lots, IReadOnlyList<SalesSerialFact>? serials) =>
        Wf(new Facts(lots, serials)).ValidateTrackedDeliveryAsync(Co, Wh, lines, Today);

    [Fact]
    public async Task Tracked_lot_line_with_matching_rows_plans_outflow_movements_from_read_facts()
    {
        var facts = new Facts([new(Item, "L1", new DateOnly(2027, 1, 1), 8m)], []);
        var r = await Wf(facts).ValidateTrackedDeliveryAsync(Co, Wh, [new(1, Item, true, 5m, [new("L1", null, 5m)])], Today);
        Assert.True(r.Accepted);
        var m = Assert.Single(r.Plan!.Movements); Assert.Equal((short)2, m.Direction); Assert.Equal("L1", m.Lot);
        Assert.Equal((Co, Wh, 1), Assert.Single(facts.Calls));   // company and source warehouse are bound by the call
    }

    [Fact]
    public async Task Serial_must_be_in_stock_in_the_source_warehouse()
    {
        var line = new SalesTrackedLine(1, Item, true, 1m, [new(null, "S1", 1m)]);
        Assert.True((await Run([line], [], [new(Item, "S1", true, Wh, null)])).Accepted);
        Assert.Equal(SalesTrackedRefusal.SerialNotInWarehouse, (await Run([line], [], [new(Item, "S1", true, OtherWh, null)])).RefusalCode);
        Assert.Equal(SalesTrackedRefusal.SerialNotFound, (await Run([line], [], [])).RefusalCode);
    }

    [Fact]
    public async Task Facts_about_other_items_are_discarded_before_planning()
    {
        var line = new SalesTrackedLine(1, Item, true, 1m, [new(null, "S1", 1m)]);
        Assert.Equal(SalesTrackedRefusal.SerialNotFound, (await Run([line], [], [new(Guid.NewGuid(), "S1", true, Wh, null)])).RefusalCode);
    }

    [Fact]
    public async Task Duplicate_or_contradictory_facts_for_one_identity_are_ambiguous_and_refuse_in_both_orders()
    {
        var lot = new SalesTrackedLine(1, Item, true, 1m, [new("L1", null, 1m)]);
        var clean = new SalesLotFact(Item, "L1", null, 8m); var expired = new SalesLotFact(Item, "L1", new DateOnly(2020, 1, 1), 8m);
        Assert.Equal(SalesWorkflowRefusal.TrackingFactsAmbiguous, (await Run([lot], [clean, expired], [])).RefusalCode);
        Assert.Equal(SalesWorkflowRefusal.TrackingFactsAmbiguous, (await Run([lot], [expired, clean], [])).RefusalCode);
        var ser = new SalesTrackedLine(1, Item, true, 1m, [new(null, "S1", 1m)]);
        var s1 = new SalesSerialFact(Item, "S1", true, Wh, null); var s2 = new SalesSerialFact(Item, "S1", false, null, null);
        Assert.Equal(SalesWorkflowRefusal.TrackingFactsAmbiguous, (await Run([ser], [], [s1, s2])).RefusalCode);
        Assert.Equal(SalesWorkflowRefusal.TrackingFactsAmbiguous, (await Run([ser], [], [s2, s1])).RefusalCode);
    }

    /// <summary>
    /// Review B3 (EQUIVALENT MUTANT, documented): removing the item filter in ValidateTrackedDeliveryAsync does not change any outcome, because the B1 planner matches every lot and serial fact on (ItemId, code)
    /// (SalesTrackedLinePlanner: lots.FirstOrDefault(f => f.ItemId == line.ItemId and same lot code), likewise serials), so a foreign-item fact can never satisfy a line. This test pins that invariant end to end; the filter stays as defence in depth.
    /// A lot fact of a FOREIGN item that shares the requested lot code must never satisfy the line (neither as a lot nor as extra quantity).
    /// </summary>
    [Fact]
    public async Task A_lot_fact_of_a_foreign_item_sharing_the_lot_code_never_satisfies_the_line()
    {
        var foreign = Guid.NewGuid();
        var line = new SalesTrackedLine(1, Item, true, 5m, [new("L1", null, 5m)]);
        Assert.Equal(SalesTrackedRefusal.LotNotFound, (await Run([line], [new(foreign, "L1", null, 100m)], [])).RefusalCode);                          // only the foreign lot exists
        Assert.Equal(SalesTrackedRefusal.LotQuantityInsufficient, (await Run([line], [new(Item, "L1", null, 2m), new(foreign, "L1", null, 100m)], [])).RefusalCode);   // foreign quantity is not added
        Assert.True((await Run([line], [new(foreign, "L1", null, 100m), new(Item, "L1", null, 8m)], [])).Accepted);                                       // the real one still works, in either order
    }

    [Fact]
    public async Task Expired_insufficient_and_mismatched_rows_are_refused_and_expiry_boundary_counts_as_expired()
    {
        SalesTrackedLine L(decimal q) => new(1, Item, true, q, [new("L1", null, q)]);
        Assert.Equal(SalesTrackedRefusal.LotExpired, (await Run([L(1m)], [new(Item, "L1", Today, 8m)], [])).RefusalCode);
        Assert.Equal(SalesTrackedRefusal.LotQuantityInsufficient, (await Run([L(9m)], [new(Item, "L1", null, 8m)], [])).RefusalCode);
        Assert.Equal(SalesTrackedRefusal.QuantityMismatch, (await Run([new(1, Item, true, 5m, [new("L1", null, 4m)])], [new(Item, "L1", null, 8m)], [])).RefusalCode);
        Assert.Equal(SalesTrackedRefusal.TrackingRowsRequired, (await Run([new(1, Item, true, 5m, [])], [], [])).RefusalCode);
    }

    [Fact]
    public async Task Missing_reader_or_unanswered_facts_for_a_tracked_line_refuse_but_untracked_lines_need_none()
    {
        var tracked = new SalesTrackedLine(1, Item, true, 1m, [new(null, "S1", 1m)]);
        Assert.Equal(SalesWorkflowRefusal.TrackingFactsMissing, (await Wf(null).ValidateTrackedDeliveryAsync(Co, Wh, [tracked], Today)).RefusalCode);
        Assert.Equal(SalesWorkflowRefusal.TrackingFactsMissing, (await Run([tracked], null, null)).RefusalCode);
        Assert.Equal(SalesWorkflowRefusal.TrackingFactsMissing, (await Run([tracked], [], null)).RefusalCode);
        Assert.Equal(SalesWorkflowRefusal.TrackingFactsMissing, (await Wf(new Facts([], [])).ValidateTrackedDeliveryAsync(Guid.Empty, Wh, [tracked], Today)).RefusalCode);
        Assert.Equal(SalesWorkflowRefusal.TrackingFactsMissing, (await Wf(new Facts([], [])).ValidateTrackedDeliveryAsync(Co, Guid.Empty, [tracked], Today)).RefusalCode);
        Assert.True((await Wf(null).ValidateTrackedDeliveryAsync(Co, Wh, [new(1, Item, false, 3m, [])], Today)).Accepted);
        Assert.Equal(SalesTrackedRefusal.UntrackedItemWithRows, (await Wf(null).ValidateTrackedDeliveryAsync(Co, Wh, [new(1, Item, false, 3m, [new("L", null, 3m)])], Today)).RefusalCode);
    }
}
