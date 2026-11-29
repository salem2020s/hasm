using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Commercial;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// Phase 3.13 slice S3a: the pure line mapping of a direct-mode outbound document to the lines of a stock Issue (D-200: no physical effect for quotes and orders), the refusal codes, and the registry flag. No database.
/// </summary>
public class PhysicalLineMappingTests
{
    private sealed class Effect(string type) : ICommercialPhysicalEffect
    {
        public string DocType => type;
        public Task<PhysicalEffectResult> ApplyAsync(CompanyAuditedWork work, CommercialDocumentView document, Guid approver, CancellationToken ct = default) => throw new NotSupportedException();
    }

    private const string Invoice = "sales_invoice";
    private static readonly Guid Branch = Guid.NewGuid(), OtherBranch = Guid.NewGuid(), W1 = Guid.NewGuid(), W2 = Guid.NewGuid(), WOther = Guid.NewGuid();
    private static readonly IReadOnlyDictionary<Guid, Guid> Warehouses = new Dictionary<Guid, Guid> { [W1] = Branch, [W2] = Branch, [WOther] = OtherBranch };
    private static readonly ICommercialPhysicalEffectRegistry Flagged = new CommercialPhysicalEffectRegistry([new Effect(Invoice)]);

    private static CommercialLineView Line(int no, Guid? warehouse, decimal qty = 2m) => new(no, Guid.NewGuid(), Guid.NewGuid(), qty, warehouse);

    private static CommercialDocumentView Doc(string type = Invoice, CommercialMode mode = CommercialMode.Direct, params CommercialLineView[] lines) =>
        new(Guid.NewGuid(), type, Branch, Guid.NewGuid(), "JOD", new DateOnly(2026, 6, 15), mode, CommercialStatus.Submitted, null, Guid.NewGuid(), 3, Guid.NewGuid(), DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, lines, []);

    [Fact]
    public void A_direct_outbound_document_maps_each_line_to_one_issue_line_with_the_lines_warehouse()
    {
        var l1 = Line(1, W1, 2m); var l2 = Line(2, W2, 0.5m); var l3 = Line(3, W1, 7m);
        var r = PhysicalLineMapping.MapOutbound(Doc(lines: [l3, l1, l2]), Flagged, Warehouses);
        Assert.False(r.IsRefused);
        Assert.Equal([1, 2, 3], r.Lines.Select(x => x.SourceLineNo));                                       // in line order
        Assert.Equal([W1, W2, W1], r.Lines.Select(x => x.WarehouseId));
        Assert.Equal([2m, 0.5m, 7m], r.Lines.Select(x => x.Quantity));
        Assert.Equal([l1.ItemId, l2.ItemId, l3.ItemId], r.Lines.Select(x => x.ItemId));
        Assert.Equal([l1.UnitId, l2.UnitId, l3.UnitId], r.Lines.Select(x => x.UnitId));
    }

    [Fact]
    public void A_missing_warehouse_is_refused_with_warehouse_required_and_names_the_line()
    {
        var r = PhysicalLineMapping.MapOutbound(Doc(lines: [Line(1, W1), Line(2, null), Line(3, Guid.Empty)]), Flagged, Warehouses);
        Assert.True(r.IsRefused);
        Assert.Equal(("warehouse_required", 2), (r.Code, r.LineNo));
        Assert.Empty(r.Lines);                                                                                // nothing partial
        Assert.Equal(("warehouse_required", 1), PhysicalLineMapping.MapOutbound(Doc(lines: [Line(1, Guid.Empty)]), Flagged, Warehouses) is { } e ? (e.Code, e.LineNo) : default);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("-0.001")]
    public void A_zero_or_negative_quantity_is_refused(string qty)
    {
        var r = PhysicalLineMapping.MapOutbound(Doc(lines: [Line(1, W1), Line(2, W1, decimal.Parse(qty, System.Globalization.CultureInfo.InvariantCulture))]), Flagged, Warehouses);
        Assert.Equal(("quantity_must_be_positive", 2), (r.Code, r.LineNo));
        Assert.Empty(r.Lines);
    }

    [Fact]
    public void A_warehouse_outside_the_documents_branch_or_unknown_is_refused()
    {
        var other = PhysicalLineMapping.MapOutbound(Doc(lines: [Line(1, W1), Line(2, WOther)]), Flagged, Warehouses);
        Assert.Equal(("warehouse_not_in_branch", 2), (other.Code, other.LineNo));
        var unknown = PhysicalLineMapping.MapOutbound(Doc(lines: [Line(1, Guid.NewGuid())]), Flagged, Warehouses);
        Assert.Equal("warehouse_not_in_branch", unknown.Code);                                                 // fail closed: an unknown warehouse is not "in the branch"
        Assert.Equal("lines_required", PhysicalLineMapping.MapOutbound(Doc(lines: []), Flagged, Warehouses).Code);
    }

    [Fact]
    public void Mode_separate_maps_nothing_for_an_invoice()
    {
        var r = PhysicalLineMapping.MapOutbound(Doc(mode: CommercialMode.Separate, lines: [Line(1, W1), Line(2, null)]), Flagged, Warehouses);
        Assert.False(r.IsRefused);
        Assert.Empty(r.Lines);                                                                                 // not even the invalid line is looked at: the event is created at delivery approval (S3d)
    }

    [Fact]
    public void A_type_without_the_physical_flag_maps_nothing_so_orders_and_quotes_have_no_effect()
    {
        foreach (var type in new[] { "sales_order", "sales_quote", "purchase_order", "commercial_test" })
        {
            var r = PhysicalLineMapping.MapOutbound(Doc(type, lines: [Line(1, W1)]), Flagged, Warehouses);
            Assert.False(r.IsRefused);
            Assert.Empty(r.Lines);
        }
        var none = PhysicalLineMapping.MapOutbound(Doc(lines: [Line(1, W1)]), new CommercialPhysicalEffectRegistry([]), Warehouses);   // even the invoice, when nothing is registered (production)
        Assert.False(none.IsRefused);
        Assert.Empty(none.Lines);
    }

    [Fact]
    public void The_registry_flag_is_exact_and_fail_closed()
    {
        Assert.True(Flagged.HasPhysicalEffect(Invoice));
        Assert.False(Flagged.HasPhysicalEffect("Sales_Invoice"));                                              // ordinal, no case folding
        Assert.False(Flagged.HasPhysicalEffect(""));
        Assert.False(Flagged.HasPhysicalEffect("sales_order"));
        Assert.Equal([Invoice], Flagged.PhysicalTypes);
        Assert.NotNull(Flagged.EffectOf(Invoice));
        Assert.Null(Flagged.EffectOf("sales_order"));
        var empty = new CommercialPhysicalEffectRegistry([]);
        Assert.Empty(empty.PhysicalTypes);
        Assert.False(empty.HasPhysicalEffect(Invoice));
    }
}
