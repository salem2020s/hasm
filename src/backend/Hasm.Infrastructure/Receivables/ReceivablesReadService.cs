using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;

namespace Hasm.Infrastructure.Receivables;

/// <summary>Which approved document types are receivables (customer side) and payables (supplier side). The classification belongs to the 3.15 and 3.16 type registrations; until a type is registered the sets are EMPTY and every read is inert.</summary>
public interface IReceivableDocumentTypes
{
    IReadOnlyCollection<string> Receivable { get; }
    IReadOnlyCollection<string> Payable { get; }
}

/// <summary>No receivable or payable document type is registered in production today: every read answers an empty result.</summary>
public sealed class NoReceivableDocumentTypes : IReceivableDocumentTypes
{
    public static readonly NoReceivableDocumentTypes Instance = new();
    private NoReceivableDocumentTypes() { }
    public IReadOnlyCollection<string> Receivable => [];
    public IReadOnlyCollection<string> Payable => [];
}

public sealed record OpenItemPage(string Kind, IReadOnlyList<OpenItem> Items, long Total, int Offset, int Limit);

public sealed record AgeingResult(string Kind, AgeingReport Report);

/// <summary>
/// READ-ONLY, authorized entry point to the receivables read model (Phase 3.17 read slice over <see cref="OpenItemReader"/> and <see cref="AgeingCalculator"/>). Needs <c>company.receivables.view</c>, BRANCH-scoped: only the open items
/// of the branches the caller holds are listed, counted or aged (an ageing total never includes a hidden branch). <c>kind</c> is <c>receivable</c> or <c>payable</c>. Nothing is written or posted. Amounts are the exact stored decimals,
/// never summed across currencies. A row that breaks an open-item rule makes the read fail closed (<c>invariant_violation</c>), it is never corrected.
/// </summary>
public sealed class ReceivablesReadService(AccessService access, OpenItemReader reader, IReceivableDocumentTypes types)
{
    public const int DefaultLimit = 50, MaxLimit = 200, MaxOffset = 100_000;
    public const string Receivable = "receivable", Payable = "payable";

    private static ConfigResult<T> Denied<T>() => ConfigResult<T>.Fail(ConfigStatus.Forbidden, "forbidden");

    /// <summary>True when the caller holds the receivables view code at all (any scope). Endpoints call it BEFORE parsing query parameters so 403 precedes 400.</summary>
    public async Task<bool> CanViewAsync(Guid userId, Guid companyId, CancellationToken ct = default) =>
        (await access.GetEffectivePermissionsAsync(userId, companyId, ct)).HeldPermissionCodes.Contains(PermissionCatalog.Codes.ReceivablesView);

    private IReadOnlyCollection<string>? TypesOf(string? kind) => kind switch { Receivable => types.Receivable, Payable => types.Payable, _ => null };

    /// <summary>Open items (approved documents with an open amount above zero) of one kind, due date first (no due date last), then number, then id.</summary>
    public async Task<ConfigResult<OpenItemPage>> OpenItemsAsync(Guid userId, Guid companyId, string? kind, Guid? partyId, Guid? branchId, int offset, int limit, CancellationToken ct = default)
    {
        var eff = await access.GetEffectivePermissionsAsync(userId, companyId, ct);
        if (!eff.HeldPermissionCodes.Contains(PermissionCatalog.Codes.ReceivablesView)) return Denied<OpenItemPage>();
        // permission first: a caller without it is refused 403 before any input validation (EndpointReadPermissionMatrixTests)
        if (TypesOf(kind) is not { } docTypes) return ConfigResult<OpenItemPage>.Invalid([new FieldError("kind", "invalid")]);
        if (offset < 0 || offset > MaxOffset) return ConfigResult<OpenItemPage>.Invalid([new FieldError("offset", "out_of_range")]);
        if (limit < 1 || limit > MaxLimit) return ConfigResult<OpenItemPage>.Invalid([new FieldError("limit", "out_of_range")]);
        try
        {
            var (items, total) = await reader.PageOpenAsync(companyId, docTypes, partyId, branchId, VisibleBranches(eff), offset, limit, ct);
            return ConfigResult<OpenItemPage>.Ok(new OpenItemPage(kind!, items, total, offset, limit));
        }
        catch (OpenItemException) { return ConfigResult<OpenItemPage>.Fail(ConfigStatus.Conflict, "invariant_violation"); }
    }

    /// <summary>The ageing report of one kind as of a date (default: today UTC supplied by the caller), over the branches the caller holds. <paramref name="bounds"/> null = 30, 60, 90.</summary>
    public async Task<ConfigResult<AgeingResult>> AgeingAsync(Guid userId, Guid companyId, string? kind, DateOnly asOf, IReadOnlyList<int>? bounds, Guid? partyId, Guid? branchId, CancellationToken ct = default)
    {
        var eff = await access.GetEffectivePermissionsAsync(userId, companyId, ct);
        if (!eff.HeldPermissionCodes.Contains(PermissionCatalog.Codes.ReceivablesView)) return Denied<AgeingResult>();
        if (TypesOf(kind) is not { } docTypes) return ConfigResult<AgeingResult>.Invalid([new FieldError("kind", "invalid")]);
        var config = bounds is null ? AgeingBuckets.Default : new AgeingBuckets(bounds);
        if (config.Validate() is { } bad) return ConfigResult<AgeingResult>.Invalid([new FieldError("buckets", bad)]);
        try
        {
            var items = await reader.ListAsync(companyId, docTypes, partyId, branchId, VisibleBranches(eff), ct);
            return ConfigResult<AgeingResult>.Ok(new AgeingResult(kind!, AgeingCalculator.Build(items, asOf, config)));
        }
        catch (OpenItemException) { return ConfigResult<AgeingResult>.Fail(ConfigStatus.Conflict, "invariant_violation"); }
    }

    /// <summary>null = every branch (company-wide grant); otherwise the branch ids the caller holds (possibly none), applied in SQL so rows of other branches are never read, validated, counted or aged.</summary>
    private static IReadOnlyCollection<Guid>? VisibleBranches(EffectivePermissions eff) =>
        eff.HasCompanyWide(PermissionCatalog.Codes.ReceivablesView) ? null
            : [.. eff.Grants.Where(g => g.Scope == ScopeKind.Branch && g.ScopeId is not null && g.Permissions.Contains(PermissionCatalog.Codes.ReceivablesView)).Select(g => g.ScopeId!.Value)
                .Distinct().Where(b => eff.Has(PermissionCatalog.Codes.ReceivablesView, ScopeTarget.Branch(b)))];
}

/// <summary>Machine labels of the ageing columns in order: <c>current</c>, one <c>from-to</c> band per bound, <c>over_N</c> (default bounds: current, 1-30, 31-60, 61-90, over_90). Display text is the client's.</summary>
public static class AgeingLabels
{
    public static IReadOnlyList<string> Of(IReadOnlyList<int> bounds)
    {
        var l = new List<string> { "current" }; var prev = 0;
        foreach (var b in bounds) { l.Add($"{prev + 1}-{b}"); prev = b; }
        l.Add($"over_{prev}");
        return l;
    }
}
