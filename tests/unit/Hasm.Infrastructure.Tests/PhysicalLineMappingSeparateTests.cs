using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Inventory;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 3.13 slice S3d: the outbound mapping selects ONE mode; a delivery (separate mode) maps its lines, a document of the other mode maps nothing (a separate-mode invoice has no effect). Pure, no database.</summary>
public class PhysicalLineMappingSeparateTests
{
    private sealed class Effect(string type) : ICommercialPhysicalEffect
    {
        public string DocType => type;
        public Task<PhysicalEffectResult> ApplyAsync(CompanyAuditedWork work, CommercialDocumentView document, Guid approver, CancellationToken ct = default) => throw new NotSupportedException();
    }

    private static readonly Guid Branch = Guid.NewGuid(), W1 = Guid.NewGuid(), Item = Guid.NewGuid();
    private static readonly ICommercialPhysicalEffectRegistry Flagged = new CommercialPhysicalEffectRegistry([new Effect("delivery")]);
    private static CommercialDocumentView Doc(CommercialMode mode, string type = "delivery") =>
        new(Guid.NewGuid(), type, Branch, Guid.NewGuid(), "JOD", new DateOnly(2026, 6, 15), mode, CommercialStatus.Submitted, null, Guid.NewGuid(), 3, Guid.NewGuid(), DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch,
            [new CommercialLineView(1, Item, Guid.NewGuid(), 3m, W1)], []);
    private static PhysicalMappingResult Map(CommercialDocumentView d, CommercialMode mode) =>
        PhysicalLineMapping.MapOutbound(d, Flagged, new Dictionary<Guid, Guid> { [W1] = Branch }, new Dictionary<Guid, ItemType> { [Item] = ItemType.Goods }, mode);

    [Fact]
    public void A_separate_mode_delivery_maps_its_lines_when_the_separate_mode_is_selected()
    {
        var r = Map(Doc(CommercialMode.Separate), CommercialMode.Separate);
        Assert.False(r.IsRefused);
        Assert.Equal([(1, W1, 3m)], r.Lines.Select(x => (x.SourceLineNo, x.WarehouseId, x.Quantity)));
    }

    [Fact]
    public void A_document_of_the_other_mode_maps_nothing_in_either_direction()
    {
        Assert.Empty(Map(Doc(CommercialMode.Direct), CommercialMode.Separate).Lines);
        Assert.Empty(Map(Doc(CommercialMode.Separate), CommercialMode.Direct).Lines);
        Assert.Empty(PhysicalLineMapping.MapOutbound(Doc(CommercialMode.Separate), Flagged, new Dictionary<Guid, Guid> { [W1] = Branch }, new Dictionary<Guid, ItemType> { [Item] = ItemType.Goods }).Lines);   // the S3a default is still Direct
        Assert.Empty(Map(Doc(CommercialMode.Separate, "order"), CommercialMode.Separate).Lines);               // an unflagged type (D-200) maps nothing in any mode
    }
}
