using Hasm.Infrastructure.CompanyDatabase;

namespace Hasm.Infrastructure.Commercial;

/// <summary>
/// The physical-track seam of a commercial document type (Phase 3.13 slice S3a, docs/PHASE-3.13.md "S3 breakdown"): what a document of this type does to stock when it is approved in direct mode. S3a delivers the CONTRACT ONLY:
/// <c>CommercialDocumentService.ApproveAsync</c> calls it from ONE guarded site (3.13-S3c) and only for a type registered WITH an effect; production registers no implementation, and the registry below therefore answers "no physical effect" for every type (D-200: quotes and orders never
/// have one). The first implementation arrives with 3.13-S3c, wired through this seam in the TEST composition only.
/// </summary>
public interface ICommercialPhysicalEffect
{
    /// <summary>The registered document type this effect belongs to (ordinal, exactly as <see cref="ICommercialDocumentTypeRegistry"/> spells it).</summary>
    string DocType { get; }

    /// <summary>
    /// Runs the effect INSIDE the caller's approval transaction (<paramref name="work"/>); it never commits or rolls back on its own. A refusal (<see cref="PhysicalEffectResult.Code"/>) means the caller must refuse the whole approval
    /// and write nothing; an exception propagates and aborts the transaction (fail closed).
    /// </summary>
    Task<PhysicalEffectResult> ApplyAsync(CompanyAuditedWork work, CommercialDocumentView document, Guid approver, CancellationToken ct = default);

    /// <summary>
    /// The PRE-LOCK phase (S3h, design 4.2 step 5, D-271 (9)): called by the approval of a document with a physical role BEFORE its first audit append, so that every row the effect's stock steps will lock (items, inventory settings, warehouses, branches,
    /// stock positions) is locked first and the audit stream lock is the last lock of the transaction. It only takes locks (it writes nothing) and the later steps re-take them re-entrantly. The default takes none (an effect with no stock rows).
    /// </summary>
    Task PreLockAsync(CompanyAuditedWork work, CommercialDocumentView document, CancellationToken ct = default) => Task.CompletedTask;
}

/// <summary>The outcome of one physical effect: success with the deterministic event key (<see cref="PhysicalEventKey"/>) it wrote under, or a stable refusal code.</summary>
public sealed record PhysicalEffectResult(bool IsOk, string? Code, string? EventKey)
{
    public static PhysicalEffectResult Ok(string eventKey) => new(true, null, eventKey);
    /// <summary>Success with NO physical effect for this document (for example a separate-mode document of a flagged type): nothing was written and there is no event key.</summary>
    public static PhysicalEffectResult None { get; } = new(true, null, null);
    public static PhysicalEffectResult Refused(string code) => new(false, code, null);
}

/// <summary>The registry flag of the physical track. Fail-closed: a type has a physical effect only when an implementation for exactly that type is registered. Production registers none.</summary>
public interface ICommercialPhysicalEffectRegistry
{
    bool HasPhysicalEffect(string docType);
    /// <summary>The types that have a physical effect (static registry data), ordered.</summary>
    IReadOnlyList<string> PhysicalTypes { get; }
    /// <summary>The effect of the type, or null when it has none.</summary>
    ICommercialPhysicalEffect? EffectOf(string docType);
}

public sealed class CommercialPhysicalEffectRegistry(IEnumerable<ICommercialPhysicalEffect> effects) : ICommercialPhysicalEffectRegistry
{
    private readonly Dictionary<string, ICommercialPhysicalEffect> byType = effects.ToDictionary(e => e.DocType, StringComparer.Ordinal);
    public bool HasPhysicalEffect(string docType) => docType is not null && byType.ContainsKey(docType);
    public IReadOnlyList<string> PhysicalTypes => [.. byType.Keys.Order(StringComparer.Ordinal)];
    public ICommercialPhysicalEffect? EffectOf(string docType) => docType is not null && byType.TryGetValue(docType, out var e) ? e : null;
}
