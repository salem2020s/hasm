using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Reporting;
using Hasm.Infrastructure.Reporting.Designer;

namespace Hasm.Infrastructure.Tests.Reporting;

/// <summary>M-RPT-04/05: portable import/export and version comparison, through the real designer service over the in-memory store.</summary>
public class MasterReportPortableServiceTests
{
    private static readonly Guid CoA = Guid.NewGuid(), CoB = Guid.NewGuid(), Owner = Guid.NewGuid(), Viewer = Guid.NewGuid(), Nobody = Guid.NewGuid();
    private const string Gl = ReportDefinitions.GeneralLedger;

    private sealed class Access : IDesignerAccess
    {
        public readonly HashSet<(Guid, Guid, string)> Held = [];
        public Task<bool> HoldsAsync(Guid u, Guid c, string code, CancellationToken ct) => Task.FromResult(Held.Contains((u, c, code)));
    }
    private sealed class Audit : IReportDesignAudit { public List<DesignAuditKind> Kinds = []; public Task AppendAsync(Guid c, Guid u, DesignAuditKind k, Guid d, int v, CancellationToken ct) { Kinds.Add(k); return Task.CompletedTask; } }
    private sealed class Producer : IReportProducer
    {
        public string DefinitionId => Gl;
        public Task<ConfigResult<ReportDocument>> ProduceAsync(Guid u, Guid c, DesignFilterValues f, CancellationToken ct) => throw new InvalidOperationException("no run in these tests");
    }

    private readonly Access _access = new(); private readonly Audit _audit = new(); private readonly InMemoryReportDesignStore _store = new();
    private readonly ReportDesignService _svc; private readonly MasterReportPortableService _portable;

    public MasterReportPortableServiceTests()
    {
        _svc = new ReportDesignService(_store, _access, new ReportProducerRegistry([new Producer()]), _audit, TimeProvider.System);
        _portable = new MasterReportPortableService(_svc);
        foreach (var co in new[] { CoA, CoB }) foreach (var c in new[] { ReportDesignerPermissions.Design, ReportDesignerPermissions.Run, ReportDesignerPermissions.Share }) _access.Held.Add((Owner, co, c));
        _access.Held.Add((Viewer, CoA, ReportDesignerPermissions.Run));
    }

    private static string Body(string nameEn = "Mine", params string[] cols) =>
        $"{{\"schemaVersion\":1,\"baseDefinitionId\":\"{Gl}\",\"nameAr\":\"تصميمي\",\"nameEn\":\"{nameEn}\",\"filters\":{{\"accountId\":\"{Guid.Parse("11111111-1111-1111-1111-111111111111")}\",\"from\":\"2026-01-01\",\"to\":\"2026-12-31\"}},\"columns\":[{string.Join(",", (cols.Length == 0 ? ["number", "debit"] : cols).Select(c => $"{{\"key\":\"{c}\"}}"))}]}}";

    private async Task<ReportDesignHeader> Saved(string json) { var s = await _svc.SaveAsync(Owner, CoA, json, default); Assert.True(s.IsOk, s.Code); return s.Value.Header; }

    [Fact] public async Task Export_then_import_round_trips_into_a_private_disabled_design()
    {
        var h = await Saved(Body());
        var pkg = (await _portable.ExportAsync(Owner, CoA, h.Id, null, default)).Value!;
        var imp = await _portable.ImportAsync(Owner, CoB, pkg, default);   // another company, same user
        Assert.True(imp.IsOk, imp.Code);
        Assert.Equal(ReportDesignVisibility.Private, imp.Value.Header.Visibility); Assert.True(imp.Value.Header.Disabled);
        Assert.Equal(Owner, imp.Value.Header.OwnerUserId);
        var stored = (await _store.GetAsync(CoB, imp.Value.Header.Id, default))!;
        Assert.True(stored.Disabled); Assert.Null(await _store.GetAsync(CoA, imp.Value.Header.Id, default));   // bound to the importing company only
        Assert.Equal((await _svc.GetAsync(Owner, CoA, h.Id, 1, default)).Value.Version.Sha256, imp.Value.Version.Sha256);   // identical canonical content
    }

    [Fact] public async Task Tampered_or_unsupported_packages_are_refused_before_any_write()
    {
        var h = await Saved(Body()); var pkg = (await _portable.ExportAsync(Owner, CoA, h.Id, null, default)).Value!;
        var auditBefore = _audit.Kinds.Count; var listed = (await _store.ListAsync(CoB, default)).Count;
        var cases = new Dictionary<string, string?>
        {
            ["package_hash_mismatch"] = pkg.Replace("Mine", "Evil"),
            ["package_schema_version_unsupported"] = pkg.Replace("\"packageSchemaVersion\":1", "\"packageSchemaVersion\":2"),
            ["package_unknown_property"] = pkg.Replace("{\"body\"", "{\"extra\":1,\"body\""),
            ["package_invalid_json"] = "not json",
            ["package_too_large"] = new string('x', ReportDesignPackage.MaxPackageBytes + 1),
        };
        foreach (var (code, text) in cases)
        {
            var r = await _portable.ImportAsync(Owner, CoB, text, default);
            Assert.Equal(ConfigStatus.Invalid, r.Status); Assert.Equal(code, r.Code);
        }
        Assert.Equal(ConfigStatus.Invalid, (await _portable.ImportAsync(Owner, CoB, null, default)).Status);
        Assert.Equal(listed, (await _store.ListAsync(CoB, default)).Count); Assert.Equal(auditBefore, _audit.Kinds.Count);
    }

    [Fact] public async Task Import_needs_the_design_permission_and_a_package_never_carries_identity()
    {
        var h = await Saved(Body()); var pkg = (await _portable.ExportAsync(Owner, CoA, h.Id, null, default)).Value!;
        Assert.Equal(ConfigStatus.Forbidden, (await _portable.ImportAsync(Viewer, CoA, pkg, default)).Status);   // run permission only
        Assert.Equal(ConfigStatus.Forbidden, (await _portable.ImportAsync(Nobody, CoA, pkg, default)).Status);
        Assert.DoesNotContain(CoA.ToString(), pkg); Assert.DoesNotContain(Owner.ToString(), pkg);
    }

    [Fact] public async Task Import_as_new_version_goes_through_owner_revision_and_base_report_checks()
    {
        var h = await Saved(Body("v1")); var other = await Saved(Body("src", "number"));
        var pkg = (await _portable.ExportAsync(Owner, CoA, other.Id, null, default)).Value!;
        var ok = await _portable.ImportAsAsyncCheck(h, pkg);
        Assert.True(ok.IsOk, ok.Code); Assert.Equal(2, ok.Value.Version.Number);
        Assert.Equal(RevisionMismatch, (await _portable.ImportAsNewVersionAsync(Owner, CoA, h.Id, 1, pkg, default)).Code);   // stale revision
        Assert.Equal(ConfigStatus.Forbidden, (await _portable.ImportAsNewVersionAsync(Viewer, CoA, h.Id, 2, pkg, default)).Status);
        Assert.Equal("package_hash_mismatch", (await _portable.ImportAsNewVersionAsync(Owner, CoA, h.Id, 2, pkg.Replace("src", "zzz"), default)).Code);
        Assert.Equal(2, (await _store.ListVersionsAsync(CoA, h.Id, default)).Count);
    }

    private const string RevisionMismatch = "stale_revision";

    /// <summary>A store whose disable step fails (the failure path of the two-call import).</summary>
    private sealed class DisableFails(IReportDesignStore inner, int failures) : IReportDesignStore
    {
        public int Attempts;
        public Task<(ReportDesignHeader Header, ReportDesignVersion Version)> CreateAsync(Guid c, Guid o, ReportDesignBody b, string j, string h, DateTimeOffset n, CancellationToken ct, bool createDisabled = false) => inner.CreateAsync(c, o, b, j, h, n, ct, createDisabled);
        public Task<ConfigResult<(ReportDesignHeader Header, ReportDesignVersion Version)>> AddVersionAsync(Guid c, Guid d, int r, ReportDesignBody b, string j, string h, Guid a, DateTimeOffset n, CancellationToken ct) => inner.AddVersionAsync(c, d, r, b, j, h, a, n, ct);
        public Task<ConfigResult<ReportDesignHeader>> SetVisibilityAsync(Guid c, Guid d, int r, ReportDesignVisibility v, CancellationToken ct) => inner.SetVisibilityAsync(c, d, r, v, ct);
        public Task<ConfigResult<ReportDesignHeader>> SetDisabledAsync(Guid c, Guid d, int r, bool x, CancellationToken ct) => ++Attempts <= failures ? Task.FromResult(ConfigResult<ReportDesignHeader>.Fail(ConfigStatus.Conflict, "store_unavailable")) : inner.SetDisabledAsync(c, d, r, x, ct);
        public Task<ReportDesignHeader?> GetAsync(Guid c, Guid d, CancellationToken ct) => inner.GetAsync(c, d, ct);
        public Task<ReportDesignVersion?> GetVersionAsync(Guid c, Guid d, int? n, CancellationToken ct) => inner.GetVersionAsync(c, d, n, ct);
        public Task<IReadOnlyList<ReportDesignHeader>> ListAsync(Guid c, CancellationToken ct) => inner.ListAsync(c, ct);
        public Task<IReadOnlyList<ReportDesignVersion>> ListVersionsAsync(Guid c, Guid d, CancellationToken ct) => inner.ListVersionsAsync(c, d, ct);
    }

    private (MasterReportPortableService Portable, DisableFails Store) WithFailingDisable(int failures)
    {
        var failing = new DisableFails(_store, failures);
        var svc = new ReportDesignService(failing, _access, new ReportProducerRegistry([new Producer()]), _audit, TimeProvider.System);
        return (new MasterReportPortableService(svc), failing);
    }

    [Fact] public async Task A_failed_disable_never_reports_a_clean_import_and_names_the_created_design_for_recovery()
    {
        var h = await Saved(Body()); var pkg = (await _portable.ExportAsync(Owner, CoA, h.Id, null, default)).Value!;
        var (portable, failing) = WithFailingDisable(failures: 99);
        var r = await portable.ImportAsync(Owner, CoB, pkg, default);
        Assert.False(r.IsOk); Assert.Equal(MasterReportPortableService.ImportCreatedNotDisabled, r.Code); Assert.Equal(2, failing.Attempts);   // first attempt plus one retry
        var orphan = Assert.Single(await _store.ListAsync(CoB, default));
        Assert.Equal(orphan.Id, r.Value.Header.Id);                              // the failure result tells the caller which design needs recovery
        Assert.False(orphan.Disabled); Assert.Equal(ReportDesignVisibility.Private, orphan.Visibility);   // honest: it is private but still enabled (non-atomic, F6 stays open)
        var recovered = await _svc.SetDisabledAsync(Owner, CoB, orphan.Id, orphan.Revision, true, default);   // recovery with the reported identity works
        Assert.True(recovered.IsOk, recovered.Code);
    }

    [Fact] public async Task One_transient_disable_failure_is_retried_and_the_import_then_succeeds_disabled()
    {
        var h = await Saved(Body()); var pkg = (await _portable.ExportAsync(Owner, CoA, h.Id, null, default)).Value!;
        var (portable, failing) = WithFailingDisable(failures: 1);
        var r = await portable.ImportAsync(Owner, CoB, pkg, default);
        Assert.True(r.IsOk, r.Code); Assert.True(r.Value.Header.Disabled); Assert.Equal(2, failing.Attempts);
        Assert.True((await _store.GetAsync(CoB, r.Value.Header.Id, default))!.Disabled);
    }

    [Fact] public async Task Compare_is_a_deterministic_read_of_two_versions_of_one_visible_design()
    {
        var h = await Saved(Body("v1")); var h2 = (await _svc.NewVersionAsync(Owner, CoA, h.Id, h.Revision, Body("v2", "number", "credit"), default)).Value.Header;
        var before = await _store.ListVersionsAsync(CoA, h.Id, default);
        var c1 = await _portable.CompareAsync(Owner, CoA, h.Id, 1, 2, default); var c2 = await _portable.CompareAsync(Owner, CoA, h.Id, 1, 2, default);
        Assert.True(c1.IsOk, c1.Code);
        Assert.Equal(c1.Value!.Diff.Changes, c2.Value!.Diff.Changes);
        Assert.Contains(c1.Value.Diff.Changes, c => c.Kind == DesignChangeKind.NameChanged && c.Subject == "en" && c.Before == "v1" && c.After == "v2");
        Assert.Contains(c1.Value.Diff.Changes, c => c.Kind == DesignChangeKind.ColumnAdded && c.Subject == "credit");
        Assert.Contains(c1.Value.Diff.Changes, c => c.Kind == DesignChangeKind.ColumnRemoved && c.Subject == "debit");
        Assert.True((await _portable.CompareAsync(Owner, CoA, h.Id, 2, 2, default)).Value!.Diff.IsEmpty);
        Assert.Equal(before, await _store.ListVersionsAsync(CoA, h.Id, default));   // sources untouched
        Assert.NotNull(h2);
    }

    [Fact] public async Task Hidden_unknown_and_cross_company_designs_are_indistinguishable_and_missing_versions_are_named_only_for_visible_designs()
    {
        var h = await Saved(Body());
        var hidden = await _portable.CompareAsync(Viewer, CoA, h.Id, 1, 1, default);   // private to Owner
        var unknown = await _portable.CompareAsync(Viewer, CoA, Guid.NewGuid(), 1, 1, default);
        var foreign = await _portable.CompareAsync(Owner, CoB, h.Id, 1, 1, default);
        Assert.Equal((hidden.Status, hidden.Code), (unknown.Status, unknown.Code)); Assert.Equal((foreign.Status, foreign.Code), (unknown.Status, unknown.Code));
        Assert.Equal("design_not_found", hidden.Code);
        Assert.Equal("design_version_not_found", (await _portable.CompareAsync(Owner, CoA, h.Id, 1, 9, default)).Code);
        Assert.Equal("design_not_found", (await _portable.ExportAsync(Viewer, CoA, h.Id, null, default)).Code);
        Assert.Equal("design_version_invalid", (await _portable.CompareAsync(Owner, CoA, h.Id, 0, 1, default)).Code);
        Assert.Equal(ConfigStatus.Forbidden, (await _portable.CompareAsync(Nobody, CoA, h.Id, 1, 1, default)).Status);
    }
}

internal static class PortableTestExt
{
    public static Task<ConfigResult<(ReportDesignHeader Header, ReportDesignVersion Version)>> ImportAsAsyncCheck(this MasterReportPortableService s, ReportDesignHeader h, string pkg) =>
        s.ImportAsNewVersionAsync(h.OwnerUserId, h.CompanyId, h.Id, h.Revision, pkg, default);
}
