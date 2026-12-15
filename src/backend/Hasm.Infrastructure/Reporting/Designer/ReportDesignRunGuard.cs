namespace Hasm.Infrastructure.Reporting.Designer;

/// <summary>Facts of a run request, gathered by the caller. <see cref="DesignCompanyId"/> is null when the design was not found.</summary>
public sealed record DesignRunGuardInput(
    Guid RequestCompanyId, Guid UserId, bool HoldsRunPermission, Guid? DesignCompanyId, Guid DesignOwnerId, ReportDesignVisibility Visibility, bool Disabled,
    bool HoldsBaseDefinitionPermission, IReadOnlyCollection<string> RequiredFilters, IReadOnlyCollection<string> ProvidedFilters);

public sealed record DesignRunGuardVerdict(bool Allowed, string? Code);

/// <summary>
/// B2-RPT-4 (ROADMAP 3.25 acceptance, D-663). AUDIT of <see cref="ReportDesignService.RunAsync"/>: it already holds the run permission first (<c>forbidden</c>), looks the design up scoped by company (a foreign company id is not found),
/// hides a design owned by someone else unless shared (the SAME <c>design_not_found</c> as an unknown id: no existence oracle), refuses a disabled design (<c>design_disabled</c>), delegates the base-report permission to the producer
/// and refuses missing required filters (<c>design_filter_required</c>). No real gap was found; this pure guard restates the same decision order and codes so it is testable without a store (parity recorded in docs/evidence/lb-next/n2b/PROGRESS.md).
/// </summary>
public static class ReportDesignRunGuard
{
    public const string Forbidden = "forbidden";
    public const string NotFound = "design_not_found";
    public const string Disabled = "design_disabled";
    public const string FilterRequired = "design_filter_required";

    public static DesignRunGuardVerdict Decide(DesignRunGuardInput i)
    {
        ArgumentNullException.ThrowIfNull(i);
        static DesignRunGuardVerdict No(string c) => new(false, c);
        if (!i.HoldsRunPermission) return No(Forbidden);
        var visible = i.DesignCompanyId == i.RequestCompanyId && (i.DesignOwnerId == i.UserId || i.Visibility == ReportDesignVisibility.Company);
        if (!visible) return No(NotFound);   // unknown, other company and hidden-private are indistinguishable
        if (i.Disabled) return No(Disabled);
        if (!i.HoldsBaseDefinitionPermission) return No(Forbidden);
        if (i.RequiredFilters.Any(f => !i.ProvidedFilters.Contains(f, StringComparer.Ordinal))) return No(FilterRequired);
        return new(true, null);
    }
}
