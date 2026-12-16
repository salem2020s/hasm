using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Reporting;
using Hasm.Infrastructure.Reporting.Designer;

namespace Hasm.Infrastructure.Tests.Reporting;

/// <summary>
/// M-RPT-03: the run authorization semantics at the real <see cref="ReportDesignService.RunAsync"/>/GetAsync boundary. The service is the ONLY decision maker; every scenario is also compared with the B2 pure restatement
/// (<see cref="ReportDesignRunGuard"/>) so the two can never drift. The producer is a counting fake: refusals must happen before it is invoked (except the base-report permission, which the producer itself owns).
/// </summary>
public class MasterReportAuthorizationFlowTests
{
    private static readonly Guid CoA = Guid.NewGuid(), CoB = Guid.NewGuid(), Owner = Guid.NewGuid(), Peer = Guid.NewGuid(), Stranger = Guid.NewGuid();
    private const string Gl = ReportDefinitions.GeneralLedger;

    private sealed class Access : IDesignerAccess
    {
        public readonly HashSet<(Guid User, Guid Company, string Code)> Held = [];
        public Task<bool> HoldsAsync(Guid userId, Guid companyId, string code, CancellationToken ct) => Task.FromResult(Held.Contains((userId, companyId, code)));
    }

    private sealed class Audit : IReportDesignAudit { public Task AppendAsync(Guid c, Guid u, DesignAuditKind k, Guid d, int v, CancellationToken ct) => Task.CompletedTask; }

    private sealed class Producer : IReportProducer
    {
        public readonly HashSet<Guid> BasePermission = [];
        public int Calls;
        public string DefinitionId => Gl;
        public Task<ConfigResult<ReportDocument>> ProduceAsync(Guid userId, Guid companyId, DesignFilterValues f, CancellationToken ct)
        {
            Interlocked.Increment(ref Calls);
            if (!BasePermission.Contains(userId)) return Task.FromResult(ConfigResult<ReportDocument>.Fail(ConfigStatus.Forbidden, "forbidden"));
            return Task.FromResult(ConfigResult<ReportDocument>.Ok(new ReportDocument
            {
                ReportId = Gl, TitleAr = "أ", TitleEn = "Base", Columns = ReportDefinitions.GeneralLedgerColumns, RowCount = 0, FiltersSummary = "f",
                Rows = _ => Empty(), OnDispose = () => ValueTask.CompletedTask,
            }));
        }
        private static async IAsyncEnumerable<ReportRow> Empty() { await Task.CompletedTask; yield break; }
    }

    private readonly Access _access = new(); private readonly Producer _producer = new(); private readonly InMemoryReportDesignStore _store = new();
    private readonly ReportDesignService _svc;

    public MasterReportAuthorizationFlowTests()
    {
        _svc = new ReportDesignService(_store, _access, new ReportProducerRegistry([_producer]), new Audit(), TimeProvider.System);
        foreach (var co in new[] { CoA, CoB })
            foreach (var c in new[] { ReportDesignerPermissions.Design, ReportDesignerPermissions.Run, ReportDesignerPermissions.Share }) _access.Held.Add((Owner, co, c));
        foreach (var u in new[] { Peer, Stranger }) foreach (var co in new[] { CoA, CoB }) _access.Held.Add((u, co, ReportDesignerPermissions.Run));
        _producer.BasePermission.Add(Owner); _producer.BasePermission.Add(Peer);
    }

    private static string Body(bool withAccount = true) =>
        $"{{\"schemaVersion\":1,\"baseDefinitionId\":\"{Gl}\",\"nameAr\":\"تصميمي\",\"nameEn\":\"Mine\",\"filters\":{{{(withAccount ? $"\"accountId\":\"{Guid.NewGuid()}\"," : "")}\"from\":\"2026-01-01\",\"to\":\"2026-12-31\"}},\"columns\":[{{\"key\":\"number\"}},{{\"key\":\"debit\"}}]}}";

    private async Task<ReportDesignHeader> Saved() { var s = await _svc.SaveAsync(Owner, CoA, Body(), default); Assert.True(s.IsOk, s.Code); return s.Value.Header; }

    private static DesignRunGuardInput Facts(ReportDesignHeader? h, Guid company, Guid user, bool run, bool basePerm, bool filters = true) =>
        new(company, user, run, h is null ? null : CoA, h?.OwnerUserId ?? Guid.Empty, h?.Visibility ?? ReportDesignVisibility.Private, h?.Disabled ?? false, basePerm, filters ? [] : ["accountId"], []);

    [Fact] public async Task Private_design_of_another_user_is_not_found_exactly_like_an_unknown_id()
    {
        var h = await Saved();
        var hidden = await _svc.RunAsync(Peer, CoA, h.Id, null, null, default);
        var unknown = await _svc.RunAsync(Peer, CoA, Guid.NewGuid(), null, null, default);
        Assert.Equal((hidden.Status, hidden.Code), (unknown.Status, unknown.Code)); Assert.Equal("design_not_found", hidden.Code);
        Assert.Equal(ReportDesignRunGuard.NotFound, ReportDesignRunGuard.Decide(Facts(h, CoA, Peer, true, true)).Code);
        Assert.Equal(0, _producer.Calls);
        // the read path gives the same answer (no existence oracle through GetAsync either)
        var g1 = await _svc.GetAsync(Peer, CoA, h.Id, null, default); var g2 = await _svc.GetAsync(Peer, CoA, Guid.NewGuid(), null, default);
        Assert.Equal((g1.Status, g1.Code), (g2.Status, g2.Code));
    }

    [Fact] public async Task Cross_company_run_is_not_found_and_never_reaches_the_producer()
    {
        var h = await Saved();
        var r = await _svc.RunAsync(Owner, CoB, h.Id, null, null, default);   // owner holds run in B, but the design belongs to A
        Assert.Equal(("design_not_found", ConfigStatus.NotFound), (r.Code, r.Status));
        Assert.Equal(ReportDesignRunGuard.NotFound, ReportDesignRunGuard.Decide(Facts(h, CoB, Owner, true, true)).Code);
        Assert.Equal(0, _producer.Calls);
    }

    [Fact] public async Task Missing_run_permission_is_forbidden_before_any_lookup()
    {
        var h = await Saved();
        var r = await _svc.RunAsync(Guid.NewGuid(), CoA, h.Id, null, null, default);
        Assert.Equal(ConfigStatus.Forbidden, r.Status);
        Assert.Equal(ReportDesignRunGuard.Forbidden, ReportDesignRunGuard.Decide(Facts(h, CoA, Guid.NewGuid(), false, true)).Code);
        Assert.Equal(0, _producer.Calls);
    }

    [Fact] public async Task Disabled_design_is_refused_before_the_producer_even_for_the_owner()
    {
        var h = await Saved(); await _svc.SetDisabledAsync(Owner, CoA, h.Id, h.Revision, true, default);
        var r = await _svc.RunAsync(Owner, CoA, h.Id, null, null, default);
        Assert.Equal("design_disabled", r.Code);
        var disabled = (await _store.GetAsync(CoA, h.Id, default))!;
        Assert.Equal(ReportDesignRunGuard.Disabled, ReportDesignRunGuard.Decide(Facts(disabled, CoA, Owner, true, true)).Code);
        Assert.Equal(0, _producer.Calls);
    }

    [Fact] public async Task Shared_design_still_needs_the_base_report_permission_and_returns_no_rows_without_it()
    {
        var h = await Saved(); await _svc.SetSharedAsync(Owner, CoA, h.Id, h.Revision, true, default);
        var shared = (await _store.GetAsync(CoA, h.Id, default))!;
        var denied = await _svc.RunAsync(Stranger, CoA, h.Id, null, null, default);   // run permission yes, base permission no
        Assert.Equal(ConfigStatus.Forbidden, denied.Status); Assert.Null(denied.Value);
        Assert.Equal(ReportDesignRunGuard.Forbidden, ReportDesignRunGuard.Decide(Facts(shared, CoA, Stranger, true, false)).Code);
        var ok = await _svc.RunAsync(Peer, CoA, h.Id, null, null, default);
        Assert.True(ok.IsOk, ok.Code); await ok.Value!.Source.DisposeAsync();
        Assert.True(ReportDesignRunGuard.Decide(Facts(shared, CoA, Peer, true, true)).Allowed);
        Assert.Equal(2, _producer.Calls);   // the producer saw the RUNNING user each time (see ReportDesignExportTests for the user binding)
    }

    [Fact] public async Task Missing_required_filter_is_refused_before_the_producer_is_invoked()
    {
        var s = await _svc.SaveAsync(Owner, CoA, Body(withAccount: false), default);
        // a design may be saved without the filter (it is a run-time input); the run must refuse before the producer is reached
        Assert.True(s.IsOk, s.Code);
        var r = await _svc.RunAsync(Owner, CoA, s.Value.Header.Id, null, null, default);
        Assert.False(r.IsOk); Assert.Equal(ConfigStatus.Invalid, r.Status); Assert.Equal(0, _producer.Calls);
        Assert.Contains(r.Fields!, f => f.Field == "filters.accountId" && f.Code == "design_filter_required");
        Assert.Equal(ReportDesignRunGuard.FilterRequired, ReportDesignRunGuard.Decide(Facts(s.Value.Header, CoA, Owner, true, true, filters: false)).Code);
        // supplying it as a run override then reaches the producer
        var ok = await _svc.RunAsync(Owner, CoA, s.Value.Header.Id, null, new Dictionary<string, string> { ["accountId"] = Guid.NewGuid().ToString() }, default);
        Assert.True(ok.IsOk, ok.Code); await ok.Value!.Source.DisposeAsync(); Assert.Equal(1, _producer.Calls);
    }

    [Fact] public async Task Another_users_hidden_design_is_absent_from_the_list()
    {
        var h = await Saved();
        Assert.Empty((await _svc.ListAsync(Peer, CoA, default)).Value!);
        await _svc.SetSharedAsync(Owner, CoA, h.Id, h.Revision, true, default);
        Assert.Single((await _svc.ListAsync(Peer, CoA, default)).Value!);
        Assert.Empty((await _svc.ListAsync(Peer, CoB, default)).Value!);
    }
}
