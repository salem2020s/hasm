using Hasm.Infrastructure.Inventory;

namespace Hasm.Infrastructure.Commercial;

/// <summary>One line of the stock Issue document a direct-mode outbound document would create: the commercial line it comes from, its warehouse, item, unit and a strictly positive quantity.</summary>
public sealed record PhysicalIssueLine(int SourceLineNo, Guid WarehouseId, Guid ItemId, Guid UnitId, decimal Quantity);

/// <summary>The mapping result: the Issue lines (empty when the document has no physical effect), or a stable refusal code with the commercial line it concerns.</summary>
public sealed record PhysicalMappingResult(IReadOnlyList<PhysicalIssueLine> Lines, string? Code, int? LineNo)
{
    public bool IsRefused => Code is not null;
    public static PhysicalMappingResult None { get; } = new([], null, null);
    public static PhysicalMappingResult Refused(string code, int? lineNo = null) => new([], code, lineNo);
}

/// <summary>
/// The pure line mapping of the physical track (S3a; no database, no clock, no write). Outbound (the Issue document of 3.13-S3c for a direct-mode invoice, of 3.13-S3d for a separate-mode delivery: <c>mode</c> is the mode the caller maps, Direct by default); the inbound mapping is <see cref="MapInbound"/> (S3e). Maps NOTHING (not a refusal) for a type without
/// the physical flag (D-200: orders and quotes) and for a document of the other mode (a separate-mode invoice has no effect; its event belongs to the delivery, S3d). Refusal codes, fail-closed, first offending line wins:
/// <c>lines_required</c>, <c>warehouse_required</c>, <c>quantity_must_be_positive</c>, <c>warehouse_not_in_branch</c> (also for a warehouse unknown to <paramref name="warehouseBranches"/>), <c>non_stock_item</c> (the item is a service: it has no physical effect, and skipping the line could let the document claim one it does not have) and
/// <c>item_type_unknown</c> (the item is absent from <paramref name="itemTypes"/>: fail closed). Any refused line refuses the whole document. <paramref name="itemTypes"/> is the item master's <see cref="ItemType"/> per item (only Goods is stock-tracked, as in the costing service's <c>item_not_stockable</c>);
/// S3c reads it in the same transaction as the authority check. Lot/serial/expiry tracking stays refused by the stock services (<c>tracked_item_not_supported_yet</c>). NOT handled here, by design (S3c): unit-to-base quantity-scale conversion, and the authority check answering Ok for a warehouse unknown to the company
/// under a company-wide grant; S3c must run the authority check and this mapping in ONE transaction.
/// </summary>
public static class PhysicalLineMapping
{
    public static PhysicalMappingResult MapOutbound(CommercialDocumentView document, ICommercialPhysicalEffectRegistry registry, IReadOnlyDictionary<Guid, Guid> warehouseBranches, IReadOnlyDictionary<Guid, ItemType> itemTypes, CommercialMode mode = CommercialMode.Direct)
        => Map(document, registry, warehouseBranches, itemTypes, mode);

    /// <summary>S3e: the inbound mapping (the Receipt stock document of a purchase invoice in direct mode or of a goods receipt in separate mode). The commercial line checks are identical to the outbound ones (same refusal codes, same order); the result is the lines of the
    /// Receipt document. The per-line AMOUNT is not mapped here: it comes only from an explicit <see cref="IReceiptValuationSource"/>.</summary>
    public static PhysicalMappingResult MapInbound(CommercialDocumentView document, ICommercialPhysicalEffectRegistry registry, IReadOnlyDictionary<Guid, Guid> warehouseBranches, IReadOnlyDictionary<Guid, ItemType> itemTypes, CommercialMode mode = CommercialMode.Direct)
        => Map(document, registry, warehouseBranches, itemTypes, mode);

    private static PhysicalMappingResult Map(CommercialDocumentView document, ICommercialPhysicalEffectRegistry registry, IReadOnlyDictionary<Guid, Guid> warehouseBranches, IReadOnlyDictionary<Guid, ItemType> itemTypes, CommercialMode mode)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(warehouseBranches);
        ArgumentNullException.ThrowIfNull(itemTypes);
        if (!registry.HasPhysicalEffect(document.DocType) || document.Mode != mode) return PhysicalMappingResult.None;
        if (document.Lines.Count == 0) return PhysicalMappingResult.Refused("lines_required");
        var lines = new List<PhysicalIssueLine>(document.Lines.Count);
        foreach (var l in document.Lines.OrderBy(x => x.LineNo))
        {
            if (l.WarehouseId is not { } w || w == Guid.Empty) return PhysicalMappingResult.Refused("warehouse_required", l.LineNo);
            if (l.Quantity <= 0m) return PhysicalMappingResult.Refused("quantity_must_be_positive", l.LineNo);
            if (!warehouseBranches.TryGetValue(w, out var branch) || branch != document.BranchId) return PhysicalMappingResult.Refused("warehouse_not_in_branch", l.LineNo);
            if (!itemTypes.TryGetValue(l.ItemId, out var type) || !Enum.IsDefined(type)) return PhysicalMappingResult.Refused("item_type_unknown", l.LineNo);
            if (type != ItemType.Goods) return PhysicalMappingResult.Refused("non_stock_item", l.LineNo);
            lines.Add(new PhysicalIssueLine(l.LineNo, w, l.ItemId, l.UnitId, l.Quantity));
        }
        return new PhysicalMappingResult(lines, null, null);
    }
}
