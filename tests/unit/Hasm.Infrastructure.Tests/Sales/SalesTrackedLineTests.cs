using Hasm.Infrastructure.Sales;
using Xunit;

namespace Hasm.Infrastructure.Tests.Sales;

public sealed class SalesTrackedLineTests
{
    private static readonly Guid Item = Guid.NewGuid(), Item2 = Guid.NewGuid(), Wh = Guid.NewGuid(), OtherWh = Guid.NewGuid();
    private static readonly DateOnly Day = new(2026, 12, 15);

    private static SalesTrackedLine Lot(int no, string lot, decimal q, Guid? item = null) => new(no, item ?? Item, true, q, [new(lot, null, q)]);
    private static SalesTrackedLine Serials(int no, params string[] s) => new(no, Item, true, s.Length, [.. s.Select(x => new SalesTrackingRow(null, x, 1m))]);
    private static SalesLotFact LotFact(string lot, decimal onHand, DateOnly? exp = null, Guid? item = null) => new(item ?? Item, lot, exp, onHand);
    private static SalesSerialFact SerFact(string s, bool inStock = true, Guid? wh = null, DateOnly? exp = null) => new(Item, s, inStock, inStock ? wh ?? Wh : null, exp);
    private static SalesTrackedPlanResult Plan(IReadOnlyList<SalesTrackedLine> l, IReadOnlyList<SalesLotFact>? lots = null, IReadOnlyList<SalesSerialFact>? ser = null) =>
        SalesTrackedLinePlanner.PlanDelivery(l, Wh, lots ?? [], ser ?? [], Day);

    [Fact]
    public void A_lot_delivery_plans_one_outflow_per_row_and_carries_no_cost()
    {
        var r = Plan([Lot(1, "L1", 5m)], [LotFact("L1", 5m)]);
        Assert.True(r.Accepted);
        Assert.Equal([new SalesTrackingMovement(1, Item, "L1", null, 5m, 2)], r.Plan!.Movements);
        Assert.DoesNotContain(typeof(SalesTrackingMovement).GetProperties(), p => p.Name.Contains("Cost", StringComparison.OrdinalIgnoreCase) || p.Name.Contains("Amount", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Serials_in_stock_in_the_source_warehouse_are_planned_and_order_follows_line_then_row()
    {
        var r = Plan([Serials(2, "B", "A"), Lot(1, "L1", 1m)], [LotFact("L1", 1m)], [SerFact("A"), SerFact("B")]);
        Assert.True(r.Accepted);
        Assert.Equal([1, 2, 2], r.Plan!.Movements.Select(m => m.LineNo));
        Assert.Equal(["B", "A"], r.Plan.Movements.Where(m => m.Serial is not null).Select(m => m.Serial));
    }

    [Fact]
    public void An_untracked_item_takes_no_rows_and_a_tracked_item_needs_them()
    {
        Assert.Equal(SalesTrackedRefusal.UntrackedItemWithRows, Plan([new(1, Item, false, 1m, [new("L1", null, 1m)])]).RefusalCode);
        Assert.Equal(SalesTrackedRefusal.TrackingRowsRequired, Plan([new(1, Item, true, 1m, [])]).RefusalCode);
        Assert.Empty(Plan([new(1, Item, false, 3m, [])]).Plan!.Movements);
    }

    [Theory]
    [InlineData("both")]
    [InlineData("none")]
    [InlineData("zero")]
    public void A_row_needs_exactly_one_identity_and_a_positive_quantity(string kind)
    {
        var row = kind switch { "both" => new SalesTrackingRow("L1", "S1", 1m), "none" => new SalesTrackingRow(null, null, 1m), _ => new SalesTrackingRow("L1", null, 0m) };
        Assert.Equal(SalesTrackedRefusal.RowShapeInvalid, Plan([new(1, Item, true, row.Quantity, [row])]).RefusalCode);
    }

    [Fact]
    public void A_serial_row_with_an_empty_lot_is_a_row_shape_refusal_not_a_lot_lookup()
    {
        var row = new SalesTrackingRow("", "S1", 1m);
        Assert.Equal(SalesTrackedRefusal.RowShapeInvalid, Plan([new(1, Item, true, 1m, [row])], null, [SerFact("S1")]).RefusalCode);
        var row2 = new SalesTrackingRow("L1", "", 1m);
        Assert.Equal(SalesTrackedRefusal.RowShapeInvalid, Plan([new(1, Item, true, 1m, [row2])], [LotFact("L1", 9m)]).RefusalCode);
    }

    [Fact]
    public void Row_quantities_must_equal_the_line_quantity_and_a_serial_is_one_unit()
    {
        Assert.Equal(SalesTrackedRefusal.QuantityMismatch, Plan([new(1, Item, true, 5m, [new("L1", null, 4m)])], [LotFact("L1", 9m)]).RefusalCode);
        Assert.Equal(SalesTrackedRefusal.SerialQuantityNotOne, Plan([new(1, Item, true, 2m, [new(null, "S1", 2m)])], null, [SerFact("S1")]).RefusalCode);
    }

    [Fact]
    public void Lot_refusals_not_found_expired_insufficient_and_the_sum_over_rows_of_the_document()
    {
        Assert.Equal(SalesTrackedRefusal.LotNotFound, Plan([Lot(1, "L1", 1m)]).RefusalCode);
        Assert.Equal(SalesTrackedRefusal.LotQuantityInsufficient, Plan([Lot(1, "L1", 6m)], [LotFact("L1", 5m)]).RefusalCode);
        // two lines naming the same lot are summed: 3 + 3 > 5
        Assert.Equal(SalesTrackedRefusal.LotQuantityInsufficient, Plan([Lot(1, "L1", 3m), Lot(2, "L1", 3m)], [LotFact("L1", 5m)]).RefusalCode);
        Assert.True(Plan([Lot(1, "L1", 2m), Lot(2, "L1", 3m)], [LotFact("L1", 5m)]).Accepted);
        // the same lot code of another item is another lot
        Assert.Equal(SalesTrackedRefusal.LotNotFound, Plan([Lot(1, "L1", 1m, Item2)], [LotFact("L1", 5m)]).RefusalCode);
    }

    [Fact]
    public void Expiry_is_judged_on_the_operative_date_with_no_override_the_expiry_day_itself_is_expired()
    {
        Assert.Equal(SalesTrackedRefusal.LotExpired, Plan([Lot(1, "L1", 1m)], [LotFact("L1", 5m, Day)]).RefusalCode);
        Assert.Equal(SalesTrackedRefusal.LotExpired, Plan([Lot(1, "L1", 1m)], [LotFact("L1", 5m, Day.AddDays(-1))]).RefusalCode);
        Assert.True(Plan([Lot(1, "L1", 1m)], [LotFact("L1", 5m, Day.AddDays(1))]).Accepted);
        Assert.True(Plan([Lot(1, "L1", 1m)], [LotFact("L1", 5m, null)]).Accepted);
        Assert.Equal(SalesTrackedRefusal.SerialExpired, Plan([Serials(1, "S1")], null, [SerFact("S1", exp: Day)]).RefusalCode);
    }

    [Fact]
    public void Serial_refusals_not_found_not_in_the_warehouse_out_of_stock_and_named_twice()
    {
        Assert.Equal(SalesTrackedRefusal.SerialNotFound, Plan([Serials(1, "S1")]).RefusalCode);
        Assert.Equal(SalesTrackedRefusal.SerialNotInWarehouse, Plan([Serials(1, "S1")], null, [SerFact("S1", wh: OtherWh)]).RefusalCode);
        Assert.Equal(SalesTrackedRefusal.SerialNotInWarehouse, Plan([Serials(1, "S1")], null, [SerFact("S1", inStock: false)]).RefusalCode);
        Assert.Equal(SalesTrackedRefusal.DuplicateSerial, Plan([Serials(1, "S1"), Serials(2, "S1")], null, [SerFact("S1")]).RefusalCode);
    }

    [Fact]
    public void A_refusal_names_the_line_and_yields_no_plan_and_the_result_is_deterministic()
    {
        var lines = new[] { Lot(1, "L1", 1m), Lot(2, "L2", 1m) };
        var lots = new[] { LotFact("L1", 5m) };
        var a = Plan(lines, lots); var b = Plan(lines.Reverse().ToArray(), lots);
        Assert.Null(a.Plan);
        Assert.Equal(2, a.LineNo);
        Assert.Equal((a.RefusalCode, a.LineNo), (b.RefusalCode, b.LineNo));
    }

    [Fact]
    public void The_planner_sources_contain_no_posting_or_cost_call()
    {
        var root = AppContext.BaseDirectory;
        while (root is not null && !Directory.Exists(Path.Combine(root, "src", "backend", "Hasm.Infrastructure", "Sales"))) root = Path.GetDirectoryName(root);
        Assert.NotNull(root);
        foreach (var rel in new[] { "SalesTrackedLinePlanner.cs", Path.Combine("Returns", "SalesReturnLineagePlanner.cs") })
        {
            var code = string.Join('\n', File.ReadAllLines(Path.Combine(root!, "src", "backend", "Hasm.Infrastructure", "Sales", rel)).Where(l => !l.TrimStart().StartsWith("//") && !l.TrimStart().StartsWith("///")));
            foreach (var bad in new[] { "PostAsync", "IJournalPoster", "InventoryCostingService", "NpgsqlCommand", "CompanyAuditedWork" }) Assert.DoesNotContain(bad, code);
        }
    }
}
