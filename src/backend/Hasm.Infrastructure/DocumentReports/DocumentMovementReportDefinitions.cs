using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Reporting;

namespace Hasm.Infrastructure.DocumentReports;

/// <summary>
/// The report definitions of the document reports (LW-M14 M-A, M-B). A SEPARATE list: it is NOT appended to <see cref="ReportDefinitions.All"/> (whose discovery tests enumerate it exactly). No export permission code exists for these reports,
/// so the export permission equals the view permission (a TEMPORARY fail-closed default recorded for Cloud; see PERMISSION-NOTES.md and the contract).
/// </summary>
public static class DocumentMovementReportDefinitions
{
    private static readonly string[] Formats = ["csv", "xlsx", "pdf"];

    public static readonly ReportDefinition Movement = new(DocumentMovementDocuments.ReportId, "حركة مستندات العملاء والموردين", "Customer and supplier document movement",
        PermissionCatalog.Codes.CommercialView, PermissionCatalog.Codes.CommercialView,
        [new("family", "text", true, "العائلة", "Family"), new("docType", "text", false, "نوع المستند", "Document type"), new("partyId", "party", false, "الطرف", "Party"), new("itemId", "item", false, "الصنف", "Item"),
         new("itemGroupId", "item_group", false, "مجموعة الصنف", "Item group"), new("warehouseId", "warehouse", false, "المستودع", "Warehouse"), new("branchId", "branch", false, "الفرع", "Branch"),
         new("from", "date", true, "من تاريخ", "From"), new("to", "date", true, "إلى تاريخ", "To"), new("groupBy", "text", false, "التجميع", "Group by"), new("view", "text", false, "العرض", "View")],
        DocumentMovementDocuments.Columns, Formats, false, true, AlsoRequiresView: PermissionCatalog.Codes.PurchasingView + "|" + PermissionCatalog.Codes.SalesView);

    public static readonly IReadOnlyList<ReportDefinition> All = [Movement];
}
