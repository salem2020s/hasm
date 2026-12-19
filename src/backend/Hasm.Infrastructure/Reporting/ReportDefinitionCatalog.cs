using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.BankReconciliation.Reports;
using Hasm.Infrastructure.DailyTransactions;
using Hasm.Infrastructure.DocumentReports;
using Hasm.Infrastructure.Inventory.TrackingReports;
using Hasm.Infrastructure.NumberingRegister;

namespace Hasm.Infrastructure.Reporting;

/// <summary>One named family of report definitions (each family keeps its own list; <see cref="ReportDefinitions.All"/> is never appended to because the discovery tests enumerate it exactly).</summary>
public sealed record ReportDefinitionFamily(string Name, IReadOnlyList<ReportDefinition> Definitions);

/// <summary>
/// DATA-01..03 (T-RPT-002): the read-only catalogue of EVERY report definition that exists today, across the separate family lists, so the merge into one discovery registry (a shared edit the lead decides) has a verified source:
/// <see cref="Problems"/> reports an id collision between families, a definition whose view, export or second permission is not in the permission catalogue, an empty column or parameter set, a duplicate column key or parameter name,
/// and a format other than csv, xlsx or pdf. It changes nothing and registers nothing; the report definition IDs themselves are untouched (pinned by tests, they are part of the contract).
/// </summary>
public static class ReportDefinitionCatalog
{
    public static readonly IReadOnlyList<ReportDefinitionFamily> Families =
    [
        new("ledger", ReportDefinitions.All),
        new("operational", OperationalReportDefinitions.All),
        new("document-movement", DocumentMovementReportDefinitions.All),
        new("daily-transactions", DailyTransactionReportDefinitions.All),
        new("bank-reconciliation", BankReconciliationReportDefinitions.All),
        new("numbering", NumberingRegisterReportDefinitions.All),
        new("tracking", TrackingReportDefinitions.All),
        // LB-MASTER-03 wiring: only the stock valuation passes the lint (real view and export codes). The receivables, cheque and aggregation lists stay unregistered until their permission codes are decided (docs/evidence/m3-wiring/WIRING-NOTES.md).
        new(StockReportDefinitions.Family, [.. StockReportDefinitions.All.Select(e => e.Definition)]),
    ];

    private static readonly HashSet<string> AllowedFormats = new(StringComparer.Ordinal) { "csv", "xlsx", "pdf" };

    public static IReadOnlyList<ReportDefinition> Combined { get; } = [.. Families.SelectMany(f => f.Definitions)];

    public static IReadOnlyList<string> Problems(PermissionCatalog? permissions = null) => ProblemsOf(Families, permissions);

    public static IReadOnlyList<string> ProblemsOf(IReadOnlyList<ReportDefinitionFamily> families, PermissionCatalog? permissions = null)
    {
        permissions ??= PermissionCatalog.Default;
        var problems = new List<string>();
        foreach (var g in families.SelectMany(f => f.Definitions.Select(d => (Family: f.Name, Def: d))).GroupBy(x => x.Def.Id, StringComparer.Ordinal).Where(g => g.Count() > 1))
            problems.Add($"id_collision:{g.Key}:{string.Join("+", g.Select(x => x.Family))}");
        foreach (var f in families)
            foreach (var d in f.Definitions)
            {
                var at = $"{f.Name}/{d.Id}";
                if (string.IsNullOrWhiteSpace(d.Id)) problems.Add($"id_empty:{f.Name}");
                if (!permissions.TryGet(d.ViewPermission, out _)) problems.Add($"view_permission_unknown:{at}:{d.ViewPermission}");
                if (!permissions.TryGet(d.ExportPermission, out _)) problems.Add($"export_permission_unknown:{at}:{d.ExportPermission}");
                foreach (var code in d.AlsoRequiresAny.Where(c => !permissions.TryGet(c, out _))) problems.Add($"second_permission_unknown:{at}:{code}");
                if (d.AlsoRequiresView is not null && d.AlsoRequiresAny.Count == 0) problems.Add($"second_permission_empty:{at}");
                if (d.Columns.Count == 0) problems.Add($"columns_empty:{at}");
                if (d.Parameters.Count == 0) problems.Add($"parameters_empty:{at}");
                foreach (var dup in d.Columns.GroupBy(c => c.Key, StringComparer.Ordinal).Where(x => x.Count() > 1)) problems.Add($"column_duplicate:{at}:{dup.Key}");
                foreach (var dup in d.Parameters.GroupBy(p => p.Name, StringComparer.Ordinal).Where(x => x.Count() > 1)) problems.Add($"parameter_duplicate:{at}:{dup.Key}");
                if (d.Formats.Count == 0 || d.Formats.Any(x => !AllowedFormats.Contains(x))) problems.Add($"format_invalid:{at}");
            }
        return problems;
    }
}
