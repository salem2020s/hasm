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
