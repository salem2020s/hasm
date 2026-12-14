namespace Hasm.Infrastructure.Reporting.Designer;

/// <summary>
/// Phase 3.25 permission codes. <c>PermissionCatalog.cs</c> is Cloud-owned: these constants are the REQUEST (see <c>docs/evidence/lw-m6/P5/CATALOG-REQUEST.md</c>) and are not in any preset. A design run additionally needs the
/// base report's own permission, checked by the producer path on every run; these codes only govern the designer itself.
/// </summary>
public static class ReportDesignerPermissions
{
    public const string Design = "company.reportdesigner.design";
    public const string Run = "company.reportdesigner.run";
    public const string Share = "company.reportdesigner.share";
    public static readonly IReadOnlyList<string> All = [Design, Run, Share];
}
