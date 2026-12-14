namespace Hasm.Infrastructure.Reporting;

/// <summary>
/// Phase 3.23 (LW-M6/P1): the definitions of the operational reports (branch summary, cost-centre summary, tax report) in the same <see cref="ReportDefinition"/> shape as <see cref="ReportDefinitions.All"/>.
/// They are kept in THIS list, not appended to <see cref="ReportDefinitions.All"/>: the existing discovery endpoint (<c>/reports/definitions</c>) and its merged tests enumerate <c>All</c> exactly, so appending would change
/// an existing contract. <see cref="Combined"/> is the registry for consumers that need every report (the Report Designer, LW-M6/P5). No new permission code: the engines' own codes are named here for discovery only;
/// every endpoint authorizes again inside its engine on every call.
/// </summary>
public static class OperationalReportDefinitions
{
    public const string BranchSummary = OperationalReportDocuments.BranchSummaryId;
    public const string CostCenterSummary = OperationalReportDocuments.CostCenterSummaryId;
    public const string TaxReport = OperationalReportDocuments.TaxReportId;

    private static readonly string[] Formats = ["csv", "xlsx", "pdf"];

    private static readonly ReportParameter From = new("from", "date", true, "من تاريخ", "From");
    private static readonly ReportParameter To = new("to", "date", true, "إلى تاريخ", "To");
    private static readonly ReportParameter Branch = new("branchId", "branch", false, "الفرع", "Branch");
    private static readonly ReportParameter CostCenter = new("costCenterId", "cost_center", false, "مركز التكلفة", "Cost center");
    private static readonly ReportParameter ExcludeClosing = new("excludeClosing", "bool", false, "استبعاد قيود الإقفال", "Exclude closing entries");
    private static readonly ReportParameter DocType = new("docType", "doc_type", false, "نوع المستند", "Document type");

    public static readonly IReadOnlyList<ReportDefinition> All =
    [
        new(BranchSummary, "ملخص الفروع", "Branch summary", "company.ledgerreports.view", "company.ledgerreports.export", [From, To, Branch, ExcludeClosing], OperationalReportDocuments.DimensionColumns, Formats, false, false),
        new(CostCenterSummary, "ملخص مراكز التكلفة", "Cost-centre summary", "company.ledgerreports.view", "company.ledgerreports.export", [From, To, Branch, CostCenter, ExcludeClosing], OperationalReportDocuments.DimensionColumns, Formats, false, false),
        // The tax engine has no separate export permission (contract operational-reports.md "as the engine"): the view permission gates both; the shared export gate still applies.
        new(TaxReport, "تقرير الضريبة", "Tax report", "company.tax.view", "company.tax.view", [From, To, Branch, DocType], OperationalReportDocuments.TaxColumns, Formats, false, false),
    ];

    /// <summary>The fixed reports and the operational reports in one list (discovery for the Report Designer).</summary>
    public static IReadOnlyList<ReportDefinition> Combined { get; } = [.. ReportDefinitions.All, .. All];

    public static ReportDefinition? Find(string? id) => Combined.FirstOrDefault(d => string.Equals(d.Id, id, StringComparison.OrdinalIgnoreCase));
}
