using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Receivables;
using Hasm.Infrastructure.Receivables.Reports;

namespace Hasm.Infrastructure.Reporting;

/// <summary>Why a described report is not offered by discovery. <c>None</c> means the report has a verified route and a verified view authority.</summary>
public enum ReportUnavailableReason
{
    None = 0,
    /// <summary>Only an inert document builder exists; no route is mapped.</summary>
    NoRoute = 1,
    /// <summary>The route exists but answers 501 until its source is registered.</summary>
    SourceNotRegistered = 2,
    /// <summary>No single registered view permission code authorizes the report; none is invented.</summary>
    ViewAuthorityUnverified = 3,
}

/// <summary>
/// One described report with its availability stated explicitly (B-1). The definition keeps the real <see cref="ReportDefinition"/> shape; an empty permission string means "no registered code" and is never replaced
/// by a code of another report. Such an entry deliberately fails the existing catalog lint (<c>view_permission_unknown</c> or <c>export_permission_unknown</c>), so it must not be registered into
/// <see cref="ReportDefinitionCatalog.Families"/> until the missing code exists (a Cloud decision).
/// </summary>
public sealed record ExtraReportEntry(string Family, ReportDefinition Definition, ReportUnavailableReason Unavailable, string? Note = null)
{
    public bool ViewAuthorityVerified => !string.IsNullOrWhiteSpace(Definition.ViewPermission);
    public bool ExportPermissionRegistered => !string.IsNullOrWhiteSpace(Definition.ExportPermission);
    /// <summary>Discovery may list the report: a verified route, a verified view authority.</summary>
    public bool Listable => Unavailable == ReportUnavailableReason.None && ViewAuthorityVerified;
    /// <summary>Export may be advertised only for a listable report with its own registered export code and at least one format.</summary>
    public bool ExportAdvertisable => Listable && ExportPermissionRegistered && Definition.Formats.Count > 0;
}

/// <summary>
/// B-1: report-definition metadata of the existing receivables and payables reports (ageing, statement, open items). Nothing is registered anywhere: this list is NOT part of <see cref="ReportDefinitionCatalog"/> and no
/// existing list is touched. The permission is the real one of the engines and routes (<see cref="PermissionCatalog.Codes.ReceivablesView"/>, branch scoped); there is NO receivables export permission code, so the export code is
/// empty (view-only gap) and is never substituted. The ageing export route is gated by the view code plus the shared export gate; that is recorded, not promoted to an export permission.
/// The open-items builder prints its as-of, party and branch but applies none of them: callers pass only already authorized, already filtered current items and today's date (no historical claim).
/// </summary>
public static class ReceivablesReportDefinitions
{
    public const string Family = "receivables";
    private static readonly string[] Formats = ["csv", "xlsx", "pdf"];

    private static readonly ReportParameter AsOf = new("asOf", "date", false, "بتاريخ", "As of");
    private static readonly ReportParameter Party = new("partyId", "party", false, "الطرف", "Party");
    private static readonly ReportParameter Branch = new("branchId", "branch", false, "الفرع", "Branch");
    private static readonly ReportParameter Buckets = new("buckets", "int_list", false, "شرائح العمر", "Ageing buckets");

    private static ReportDefinition Ageing(string id, string ar, string en) =>
        new(id, ar, en, PermissionCatalog.Codes.ReceivablesView, "", [AsOf, Buckets, Party, Branch], ReceivablesReportDocuments.AgeingColumns(AgeingBuckets.Default.UpperBoundsDays), Formats, false, false);

    private const string NoExportCode = "no receivables export permission code exists; export stays unavailable (view-only gap)";

    public static readonly IReadOnlyList<ExtraReportEntry> All =
    [
        new(Family, Ageing(ReceivablesReportDocuments.ReceivablesAgeingId, "أعمار الذمم المدينة", "Receivables ageing"), ReportUnavailableReason.None, NoExportCode),
        new(Family, Ageing(ReceivablesReportDocuments.PayablesAgeingId, "أعمار الذمم الدائنة", "Payables ageing"), ReportUnavailableReason.None, NoExportCode),
        new(Family, new(ReceivablesReportDocuments.ReceivablesStatementId, "كشف حساب عميل", "Customer statement", PermissionCatalog.Codes.ReceivablesView, "",
            [Party with { Required = true }, new("currency", "currency", true, "العملة", "Currency"), new("from", "date", true, "من تاريخ", "From"), new("to", "date", true, "إلى تاريخ", "To")],
            ReceivablesReportDocuments.StatementColumns, Formats, false, false), ReportUnavailableReason.SourceNotRegistered, "statement answers 501 statement_source_not_registered until an entry source is registered"),
        new(Family, new(ReceivablesReportDocuments.PayablesStatementId, "كشف حساب مورّد", "Supplier statement", PermissionCatalog.Codes.ReceivablesView, "",
            [Party with { Required = true }, new("currency", "currency", true, "العملة", "Currency"), new("from", "date", true, "من تاريخ", "From"), new("to", "date", true, "إلى تاريخ", "To")],
            ReceivablesReportDocuments.StatementColumns, Formats, false, false), ReportUnavailableReason.SourceNotRegistered, "statement answers 501 statement_source_not_registered until an entry source is registered"),
        new(Family, new(OpenItemsReportDocuments.ReceivablesOpenItemsId, "البنود المفتوحة للذمم المدينة", "Receivables open items", PermissionCatalog.Codes.ReceivablesView, "",
            [Party, Branch], OpenItemsReportDocuments.Columns, [], false, false), ReportUnavailableReason.NoRoute, "inert builder only; the as-of date is today and party/branch are applied by the caller before the builder, never by it"),
        new(Family, new(OpenItemsReportDocuments.PayablesOpenItemsId, "البنود المفتوحة للذمم الدائنة", "Payables open items", PermissionCatalog.Codes.ReceivablesView, "",
            [Party, Branch], OpenItemsReportDocuments.Columns, [], false, false), ReportUnavailableReason.NoRoute, "inert builder only; the as-of date is today and party/branch are applied by the caller before the builder, never by it"),
    ];

    public static ExtraReportEntry? Find(string? id) => All.FirstOrDefault(e => string.Equals(e.Definition.Id, id, StringComparison.OrdinalIgnoreCase));
}
