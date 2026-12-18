using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Commercial;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 3.13 S4-R1 (D-318): the report model is fail-closed, the service is read-only by construction, and the permission is company-scoped, view-only, privileged by default and in no preset.</summary>
public class CommercialReconciliationReportTests
{
    private static ReconciliationSection Empty(string name) => new(name, true, [new ReconciliationFinding("x", 0, [])]);
    private static readonly DateOnly Day = new(2026, 12, 31);

    [Fact]
    public void A_report_is_clean_only_when_complete_and_every_finding_is_zero()
    {
        var all = new CommercialReconciliationReport(Day, [.. CommercialReconciliationSections.All.Select(Empty)]);
        Assert.True(all.Complete); Assert.True(all.Clean);
        // a missing section, an unimplemented section and a non-zero finding each make it not clean
        var missing = new CommercialReconciliationReport(Day, [Empty(CommercialReconciliationSections.StockValuation), Empty(CommercialReconciliationSections.PhysicalTrack)]);
        Assert.False(missing.Complete); Assert.False(missing.Clean);
        var unbuilt = new CommercialReconciliationReport(Day, [Empty(CommercialReconciliationSections.StockValuation), Empty(CommercialReconciliationSections.PhysicalTrack), new(CommercialReconciliationSections.CommercialAccounting, false, [], "r")]);
        Assert.False(unbuilt.Complete); Assert.False(unbuilt.Clean);
        var found = new CommercialReconciliationReport(Day, [.. CommercialReconciliationSections.All.Select(Empty).Take(2), new(CommercialReconciliationSections.CommercialAccounting, true, [new ReconciliationFinding("x", 1, [Guid.NewGuid()])])]);
        Assert.True(found.Complete); Assert.False(found.Clean);
    }

    [Fact]
    public void The_service_and_the_reader_contain_no_write_statement_and_the_service_runs_in_a_read_only_transaction()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "backend"))) dir = dir.Parent;
        Assert.NotNull(dir);
        var folder = Path.Combine(dir!.FullName, "src", "backend", "Hasm.Infrastructure", "Commercial");
        var service = File.ReadAllText(Path.Combine(folder, "CommercialReconciliationService.cs"));
        var reader = File.ReadAllText(Path.Combine(folder, "PhysicalEventReader.cs"));
        var write = new System.Text.RegularExpressions.Regex(@"\b(INSERT|UPDATE|DELETE|MERGE|TRUNCATE)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        Assert.DoesNotMatch(write, service);
        Assert.DoesNotMatch(write, reader);
        Assert.Contains("SET TRANSACTION READ ONLY", service);
        Assert.Contains("IsolationLevel.RepeatableRead", service);
        Assert.DoesNotContain("DocumentPhysicalEvent", service);
    }

    [Fact]
    public void The_permission_is_company_scoped_view_only_privileged_by_default_and_in_no_preset()
    {
        Assert.True(PermissionCatalog.Default.TryGet(PermissionCatalog.Codes.ReconciliationView, out var p));
        Assert.Equal(ScopeKind.Company, p!.Resource.Scope);
        Assert.Equal(PermissionAction.View, p.Action);
        Assert.Equal("company.reconciliation.view", PermissionCatalog.Codes.ReconciliationView);
        Assert.True(PrivilegedAccess.IsPrivilegedPermission(PermissionCatalog.Codes.ReconciliationView));   // listed explicitly as a privileged resource
        Assert.DoesNotContain(LegacyPresets.Definitions, d => d.Value.Permissions.Contains(PermissionCatalog.Codes.ReconciliationView));
    }
}
