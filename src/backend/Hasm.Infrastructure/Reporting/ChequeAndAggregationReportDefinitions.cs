using Hasm.Infrastructure.Access;

namespace Hasm.Infrastructure.Reporting;

/// <summary>
/// B-1: report-definition metadata of the cheque register and the same-currency aggregation.
/// Cheque register: the real view permission is <see cref="PermissionCatalog.Codes.ChequesView"/> (branch scoped, authorized inside the read service). There is NO cheque export permission code, so the export code is empty
/// (view-only gap); the report route is gated by the view code plus the shared export gate, which is recorded and not promoted to an export permission.
/// Aggregation: <c>GET /api/v1/aggregation/trial-balance</c> has no permission code of its own (each company is authorized by the caller's own ledger-report authorization inside the engine) and no export route; a ledger code
/// is never substituted, so BOTH codes are empty and the entry is not listable until Cloud decides the view authority and DP-01 the export. The aggregation company id label stays as the existing document defines it.
/// Neither entry is registered in <see cref="ReportDefinitionCatalog"/>: they intentionally do not satisfy its lint (Cloud request).
/// </summary>
public static class ChequeAndAggregationReportDefinitions
{
    public const string ChequeFamily = "cheques";
    public const string AggregationFamily = "aggregation";
    private static readonly string[] Formats = ["csv", "xlsx", "pdf"];

    public static readonly IReadOnlyList<ExtraReportEntry> All =
    [
        new(ChequeFamily, new(ChequeReportDocuments.ReportId, "سجل الشيكات", "Cheque register", PermissionCatalog.Codes.ChequesView, "",
            [new("state", "cheque_state", false, "الحالة", "State"), new("direction", "cheque_direction", false, "الاتجاه", "Direction"), new("branchId", "branch", false, "الفرع", "Branch"),
             new("partyId", "party", false, "الطرف", "Party"), new("dueFrom", "date", false, "استحقاق من", "Due from"), new("dueTo", "date", false, "استحقاق إلى", "Due to"), new("openOnly", "bool", false, "المفتوحة فقط", "Open only")],
            ChequeReportDocuments.Columns, Formats, false, false), ReportUnavailableReason.None, "no cheque export permission code exists; export stays unavailable (view-only gap)"),
        new(AggregationFamily, new(AggregationReportDocuments.ReportId, "تجميع ميزان المراجعة (عملة أساسية واحدة)", "Trial balance aggregation (single base currency)", "", "",
            [new("from", "date", true, "من تاريخ", "From"), new("to", "date", true, "إلى تاريخ", "To")],
            AggregationReportDocuments.Columns, [], false, false), ReportUnavailableReason.ViewAuthorityUnverified, "no registered view code and no export route (501 until DP-01); the per-company ledger authorization is not substituted"),
    ];

    public static ExtraReportEntry? Find(string? id) => All.FirstOrDefault(e => string.Equals(e.Definition.Id, id, StringComparison.OrdinalIgnoreCase));
}
