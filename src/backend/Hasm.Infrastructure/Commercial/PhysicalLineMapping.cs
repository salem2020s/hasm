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
/// The pure line mapping of the physical track (S3a; no database, no clock, no write). Direct-mode OUTBOUND only (the Issue document of 3.13-S3c); the inbound mapping belongs to a later slice. Maps NOTHING (not a refusal) for a type without
/// the physical flag (D-200: orders and quotes) and for mode Separate (the event is then created at delivery approval, S3d). Refusal codes, fail-closed, first offending line wins:
/// <c>lines_required</c>, <c>warehouse_required</c>, <c>quantity_must_be_positive</c>, <c>warehouse_not_in_branch</c> (also for a warehouse unknown to <paramref name="warehouseBranches"/>).
/// </summary>
public static class PhysicalLineMapping
{
    public static PhysicalMappingResult MapOutbound(CommercialDocumentView document, ICommercialPhysicalEffectRegistry registry, IReadOnlyDictionary<Guid, Guid> warehouseBranches)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(warehouseBranches);
        if (!registry.HasPhysicalEffect(document.DocType) || document.Mode != CommercialMode.Direct) return PhysicalMappingResult.None;
        if (document.Lines.Count == 0) return PhysicalMappingResult.Refused("lines_required");
        var lines = new List<PhysicalIssueLine>(document.Lines.Count);
        foreach (var l in document.Lines.OrderBy(x => x.LineNo))
        {
            if (l.WarehouseId is not { } w || w == Guid.Empty) return PhysicalMappingResult.Refused("warehouse_required", l.LineNo);
            if (l.Quantity <= 0m) return PhysicalMappingResult.Refused("quantity_must_be_positive", l.LineNo);
            if (!warehouseBranches.TryGetValue(w, out var branch) || branch != document.BranchId) return PhysicalMappingResult.Refused("warehouse_not_in_branch", l.LineNo);
            lines.Add(new PhysicalIssueLine(l.LineNo, w, l.ItemId, l.UnitId, l.Quantity));
        }
        return new PhysicalMappingResult(lines, null, null);
    }
}
