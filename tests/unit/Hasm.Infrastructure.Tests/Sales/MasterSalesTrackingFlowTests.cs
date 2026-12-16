using Hasm.Infrastructure.Sales;

namespace Hasm.Infrastructure.Tests.Sales;

/// <summary>M-SAL-05 LOCAL EVIDENCE: tracked sales are validated (not banned) through the B1 planner; plans carry no cost and mutate nothing.</summary>
public class MasterSalesTrackingFlowTests
{
    private static readonly Guid Item = Guid.NewGuid(), Wh = Guid.NewGuid(), OtherWh = Guid.NewGuid();
    private static readonly DateOnly Today = new(2026, 3, 10);

    [Fact]
    public void Tracked_lot_line_with_matching_rows_plans_outflow_movements()
    {
        var r = MasterSalesDraftWorkflow.ValidateTrackedDelivery([new(1, Item, true, 5m, [new("L1", null, 5m)])], Wh, [new(Item, "L1", new DateOnly(2027, 1, 1), 8m)], [], Today);
        Assert.True(r.Accepted);
        var m = Assert.Single(r.Plan!.Movements); Assert.Equal((short)2, m.Direction); Assert.Equal("L1", m.Lot);
    }

    [Fact]
    public void Serial_must_be_in_stock_in_the_source_warehouse()
    {
        var line = new SalesTrackedLine(1, Item, true, 1m, [new(null, "S1", 1m)]);
        Assert.True(MasterSalesDraftWorkflow.ValidateTrackedDelivery([line], Wh, [], [new(Item, "S1", true, Wh, null)], Today).Accepted);
        Assert.Equal(SalesTrackedRefusal.SerialNotInWarehouse, MasterSalesDraftWorkflow.ValidateTrackedDelivery([line], Wh, [], [new(Item, "S1", true, OtherWh, null)], Today).RefusalCode);
        Assert.Equal(SalesTrackedRefusal.SerialNotFound, MasterSalesDraftWorkflow.ValidateTrackedDelivery([line], Wh, [], [], Today).RefusalCode);
    }

    [Fact]
    public void Expired_insufficient_and_mismatched_rows_are_refused_and_expiry_boundary_counts_as_expired()
    {
        SalesTrackedLine L(decimal q) => new(1, Item, true, q, [new("L1", null, q)]);
        Assert.Equal(SalesTrackedRefusal.LotExpired, MasterSalesDraftWorkflow.ValidateTrackedDelivery([L(1m)], Wh, [new(Item, "L1", Today, 8m)], [], Today).RefusalCode);
        Assert.Equal(SalesTrackedRefusal.LotQuantityInsufficient, MasterSalesDraftWorkflow.ValidateTrackedDelivery([L(9m)], Wh, [new(Item, "L1", null, 8m)], [], Today).RefusalCode);
        Assert.Equal(SalesTrackedRefusal.QuantityMismatch, MasterSalesDraftWorkflow.ValidateTrackedDelivery([new(1, Item, true, 5m, [new("L1", null, 4m)])], Wh, [new(Item, "L1", null, 8m)], [], Today).RefusalCode);
        Assert.Equal(SalesTrackedRefusal.TrackingRowsRequired, MasterSalesDraftWorkflow.ValidateTrackedDelivery([new(1, Item, true, 5m, [])], Wh, [], [], Today).RefusalCode);
    }

    [Fact]
    public void Missing_read_facts_for_a_tracked_line_refuse_but_untracked_lines_need_none()
    {
        var tracked = new SalesTrackedLine(1, Item, true, 1m, [new(null, "S1", 1m)]);
        Assert.Equal(SalesWorkflowRefusal.TrackingFactsMissing, MasterSalesDraftWorkflow.ValidateTrackedDelivery([tracked], Wh, null, null, Today).RefusalCode);
        Assert.True(MasterSalesDraftWorkflow.ValidateTrackedDelivery([new(1, Item, false, 3m, [])], Wh, null, null, Today).Accepted);
        Assert.Equal(SalesTrackedRefusal.UntrackedItemWithRows, MasterSalesDraftWorkflow.ValidateTrackedDelivery([new(1, Item, false, 3m, [new("L", null, 3m)])], Wh, null, null, Today).RefusalCode);
    }
}
