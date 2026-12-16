using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.Sales;

namespace Hasm.Infrastructure.Tests.Sales;

/// <summary>M-03 (N-26): the unit of the quotation line travels through the plan into the order draft input; nothing about price or accounting changes.</summary>
public class QuotationUnitCarryTests
{
    private static readonly Guid Cust = Guid.NewGuid(), Br = Guid.NewGuid(), Item = Guid.NewGuid(), Unit = Guid.NewGuid();

    private sealed class Quotes(QuotationFact f) : IQuotationReader { public Task<QuotationFact?> ReadAsync(Guid c, Guid q, CancellationToken ct = default) => Task.FromResult<QuotationFact?>(f); }
    private sealed class Drafts : ISalesDraftPort
    {
        public CommercialDocumentInput? Last;
        public Task<ConfigResult<CommercialDocumentView>> CreateDraftAsync(Guid a, Guid c, CommercialDocumentInput i, CancellationToken ct = default)
        { Last = i; return Task.FromResult(ConfigResult<CommercialDocumentView>.Ok(new CommercialDocumentView(Guid.NewGuid(), i.DocType!, i.BranchId!.Value, i.PartyId!.Value, i.Currency!, i.DocumentDate!.Value, (CommercialMode)i.Mode!.Value, CommercialStatus.Draft, i.Note, null, 1, a, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, [], []))); }
    }

    [Fact]
    public void The_planner_carries_the_line_unit()
    {
        var r = QuotationConversionPlanner.Plan(new("QT-1", CommercialStatus.Approved, Cust, Br, "USD", [new(Item, 2m, Unit)]));
        Assert.Equal(Unit, r.Plan!.Lines.Single().UnitId);
    }

    [Fact]
    public async Task The_conversion_passes_the_unit_to_the_order_draft_line_and_keeps_item_and_quantity()
    {
        var d = new Drafts();
        var r = await new MasterSalesDraftWorkflow(new Quotes(new("QT-1", CommercialStatus.Approved, Cust, Br, "USD", [new(Item, 2m, Unit)])), d).ConvertQuotationAsync(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), CommercialMode.Direct, new(2026, 3, 1), "k");
        Assert.True(r.IsOk);
        var line = Assert.Single(d.Last!.Lines!);
        Assert.Equal((Item, Unit, 2m, null), (line.ItemId, line.UnitId, line.Quantity, line.WarehouseId));
    }

    [Fact]
    public async Task A_fact_without_a_unit_still_reaches_the_server_without_one_so_the_real_service_refuses_fail_closed()
    {
        var d = new Drafts();
        await new MasterSalesDraftWorkflow(new Quotes(new("QT-1", CommercialStatus.Approved, Cust, Br, "USD", [new(Item, 2m)])), d).ConvertQuotationAsync(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), CommercialMode.Direct, new(2026, 3, 1), "k");
        Assert.Null(Assert.Single(d.Last!.Lines!).UnitId);
    }
}
